# All settings

Use Settings to choose how Kora looks, listens, speaks and stores information.
Opening a page or editing a field does not itself approve a download, an action
or sending information to an AI service.

**Find a setting:** [appearance](#appearance), [speech and audio](#speech-and-audio),
[response mode](#responses), [calls](#calls), [AI services](#models),
[approvals](#approvals), [session retention](#per-session-retention-status-and-hold),
or [setup](#readiness). For named local folders, see [Knowledge sources](knowledge-sources.md).

**Source-specific capture limits:** in **Knowledge > Manage knowledge sources**, reload and select one source, get its desired/current-captured limits, then review lower file-count/per-file-byte/total-byte limits or reset and separately confirm/cancel. [Exact controls and commands](knowledge-sources.md#lower-the-next-capture-limits-for-one-source) affect only its next separately reviewed refresh, never a pending/pinned capture. They are not shared generic model settings.

**Production-qualified local AI answers remain unavailable.** Online models are
available after you sign in under [Accounts](#accounts).
A saved preference is not proof that its model or service can run.

In a marked **Development Preview**, choose **Set up development preview
capabilities** to opt in separately to local models, Claude, Kora-name wake or
fixed bundled workers. These are real experimental workflows, not passing
production evidence. Admission is memory-only for at most one hour and cannot
survive restart or privacy/authority retirement. Installed runtime/assets,
account setup, listening consent, physical-send review and exact action grants
remain necessary. Opening this setup performs none of those operations.

Open Settings by:

- right-clicking the tray icon and selecting **Settings**;
- saying **"Kora, open settings"**; or
- entering **open settings** as a typed command.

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

**Local voice destination advice**, under **Speech and audio**, is a separate
device-local opt-in, default **Off**. When Kora has no foreground chat, On permits
the unchanged voice request and one bounded permitted Active-chat metadata page
to reach a qualified LOCAL model without tools, history or memory. The last
selected chat is preferred when related; a more related Active chat may be
proposed. The model also says whether the request is a self-contained one-off
question. Without a clear match, **Voice destination timing** decides between
the last selected chat and New. Failures are shown, not reported as inference.
The destination review identifies inferred versus last-selected proposals;
acknowledgment and send are still required even for Approve all. Typed advice
keeps its per-request consent. Changes use the owning unlocked Settings view,
original-channel audit and atomic device preference storage; corrupt or
unconfirmed saved values leave advice unavailable. This preference grants no
microphone, hosted-provider, conversation-history or submission authority.
See [destination review](session-routing.md#choose-acknowledge-correct-submit).

**Voice destination timing**, under **Speech and audio**, balances continuing a
stale chat against creating many small chats. It applies only to voice requests
when no Kora chat is foreground:

- **Continue the last chat for** (default **30** minutes): within this time
  since the last selected chat's last activity, that chat is proposed.
- **Suggest a new chat after** (default **60** minutes): beyond this time, New is
  proposed unless local advice finds a clear match. Between the two times, New
  is proposed only when advice finds the request unrelated.
- **One-off questions go to** (default **A new chat**): when advice classifies
  the request as a one-off question that would otherwise start New, propose a
  new chat, your single Active chat named exactly **Quick questions** (created
  with that name when none exists), or the last selected chat.

Both times accept 1 minute to 7 days, and the first cannot exceed the second.
Unknown activity times or unreadable settings keep the last selected chat and
the review says why. Every proposal still needs acknowledgment. Saved values
use the same audited atomic storage; corrupt or unconfirmed values leave these
rules unavailable. See [untargeted requests](session-routing.md#untargeted-requests).
Their setting IDs, from the card's **Copy Setting ID**, are
`voice.destination.continue-last-chat`, `voice.destination.new-chat-after` and
`voice.destination.one-off`.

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

Chat shows the level applied to its current session. Change an existing session independently through the native level controls or exact typed/activated-voice commands; changing the default does not change existing sessions, resume an ended policy or replay work ([session controls](session-permission-levels.md#typed-and-activated-voice-changes)).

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

In **Settings > Sessions**, use **Refresh** in the **Ordinary turn check-in interval** cog menu, choose **1-60 whole minutes**, then **Save**. **Reset to 5 minutes** restores the default.
The status shows the confirmed saved/default value; editing the field alone changes nothing ([shared controls](../src/Kora.Application/ViewModels/MainViewModel.OrdinaryTurnDeadline.cs)).

Typed or activated voice can use `get work.active-deadline-minutes`, `status work.active-deadline-minutes`, `set work.active-deadline-minutes to 10`, or `reset work.active-deadline-minutes`.
These routes use the same host admission, preference readback and required audit ([configuration owner](../src/Kora.Application/Configuration/OrdinaryTurnDeadlineConfigurationService.cs)).

An original local user can also select an exact retained model answer containing
`set work.active-deadline-minutes to 10` (canonical whole minutes 1-60), or
`reset work.active-deadline-minutes`, using **Review setting suggestion...**.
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

## Start Kora at Windows logon

In **Settings > Appearance > Start Kora at Windows user logon**, choose **Inspect** to see last confirmed saved intent and the observed registration. Choose **Review enable**, **Review disable**, or **Reset setting** in the startup cog menu, read the complete review, then separately choose **Confirm startup change** ([native controls](../src/Kora/SettingsWindow.axaml)).
**Cancel startup review** changes nothing. Reset removes the owned registration and saved intent ([shared workflow](../src/Kora.Application/ViewModels/MainViewModel.LogonStartup.cs)).

Typed commands use `check start at logon`, `enable start at logon`, `disable start at logon`, or `reset start at logon`; then separately `confirm start at logon change` or `cancel start at logon review`.
For voice, use your current assistant name, for example **"Kora, enable start at logon"**, then **"Kora, confirm start at logon change"**. Reviews expire after 60 seconds; changed input, host state or installation requires a fresh review ([command grammar](../src/Kora.Application/Configuration/LogonStartupCommand.cs), [review owner](../src/Kora.Application/Configuration/LogonStartupConfigurationService.cs)).

This is opt-in and current-user installed Kora only. A developer checkout, older install without location metadata, machine-wide entry, foreign command or Windows-disabled startup remains **unavailable**. Use the owning installer or Windows Startup apps as indicated; Kora does not overwrite unknown entries.
A failed/unconfirmed result can mean a write persisted: inspect registration, saved intent and audit before manual recovery, not an automatic retry ([Windows boundary](../src/Kora.Windows/Startup/WindowsLogonStartupRegistration.cs)).

Nothing launches during confirmation. Next logon uses the ordinary tray/minimal-shell launch and fresh host, storage, consent, privacy and audio checks. Startup registration does not enable listening or grant model/network permission.
The separate manual presentation setting below does not affect logon ([startup contract](../Design/Distribution_And_Updates.md#running-and-logon-startup)).

## Normal manual startup presentation

In **Settings > Appearance > Normal manual startup presentation**, choose **Inspect**, then **Review tray/minimal** or **Review Main workspace**, read the review and separately choose **Confirm presentation change**. **Cancel presentation review** changes nothing. **Reset setting** in the cog menu also needs separate confirmation ([review and save](../src/Kora.Application/ViewModels/MainViewModel.StartupPresentation.cs)).

Typed commands also support `review manual startup tray`, `review manual startup workspace` or `review manual startup reset`, followed separately by `confirm manual startup change` or `cancel manual startup review`. Activated voice uses the current name and complete speech-policy readback; unavailable playback refuses the spoken route. Model text cannot confirm it. Reviews expire after 60 seconds and retire when the originating channel, view or host/call/privacy state changes. Only confirmed intent is saved. An unavailable or unconfirmed result may mean a write persisted: inspect saved intent and audit before manual recovery; there is no automatic retry or rollback ([review owner](../src/Kora.Application/ViewModels/MainViewModel.StartupPresentation.cs)).

The next launch through the supported installed Start Menu shortcut uses the choice. For a deliberate command-line manual launch, use `Kora.exe --manual-startup`. Argument-free direct launches, older shortcuts, Windows logon, setup completion, handoff and restart keep existing behavior. Older installations need the updated manual shortcut; Kora does not rewrite logon registration.

**Main workspace** opens the existing workspace without focus activation, loading a session list, selecting a conversation, reading retained content or restoring unsent text. Use the existing controls to select/read or start input. **Tray/minimal** adds no workspace. No saved choice/reset preserves current initialization, including existing readiness, error and consent views; it is not a promise of one fixed window default.

Locked/unknown privacy or ownership, an active/unknown call, pending decisions or changed intent hold presentation without deferred replay. This setting does not enable listening, AI services, network access or permissions. Saved intent is not startup readiness, and no installed logon or hardware qualification is claimed ([scope](../Design/User_Configuration.md#delivered-normal-manual-startup-presentation)).

## Conversational voice replies

In **Settings > Speech & audio**, the single **Automatic voice replies** card controls eligible clarification replies and spoken send/cancel after destination readback. It is **On** by default. Choose **Turn off** to disable automatic reply windows, or **Turn on** to restore them. Push-to-talk and explicit reply controls still work under their existing gates. This device-local preference does not grant listening permission or make an unavailable microphone or recognizer ready ([settings workflow](../src/Kora.Application/ViewModels/MainViewModel.ConversationalReplies.cs)).

This replaces the former **Enable conversational replies** and **Spoken send or cancel** opt-ins. If either has an explicit saved **Off**, the merged setting starts **Off**, even if the other was **On**. With no saved **Off**, including neither ever being set, it starts **On**. Existing choices are read without an unaudited startup write; the next confirmed change saves one atomic preference, which then takes precedence over the old choices. Malformed or unconfirmed migration input is rejected, not treated as a default.

For a new unique foreground host clarification, Kora speaks the exact question with the microphone closed. Only after that playback finishes can you answer without another click or activation name ([question voice owner](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).
You have **15 seconds to start**, then at most **60 seconds of speech**. The visible reply status distinguishes playback, awaiting reply and capture; **Cancel reply** closes capture while keeping the native question answerable.

Only one answer matching that question's schema is submitted. Approval and transmission-consent dialogs never open automatic capture ([reply admission](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).
Silence, cancellation, failure, changed settings, lost foreground or changed privacy/device/ownership retire the attempt without retry or rearm.
**Answer by voice**, **Hear question, then answer by voice** and native answer controls remain available under their existing gates. Merely displaying a card does not start transcription ([native question controls](../src/Kora/NativeQuestionViewModel.cs)).

Automatic replies remain unavailable if the saved preference or required audit is unconfirmed; inspect saved state and audit before recovery. Audio and raw transcripts are not saved or logged ([storage](../src/Kora.Application/Configuration/AutomaticVoiceReplyPreferences.cs)).
This feature does not enable ambient name listening, capture during speech playback, barge-in, a new speech provider or unqualified hardware/acoustic profiles ([scope and qualification](../Design/Interaction_And_Sessions.md#opt-in-exact-playback-conversational-replies)).

## Sending while an answer is running

When you send a message while the same conversation is still answering, Kora either **queues** it or **stops the running answer and sends** it. In **Settings > Speech & audio**, the **Sending while an answer is running** card sets two device-local defaults, both **Queue** until you change them:

- **Send button** - used by **Send** (and Ctrl+Enter) in the chat, Sessions and compact windows.
- **Voice** - used by push-to-talk dictation into a conversation and by spoken requests routed to a conversation.

**Queue** waits for the running answer and any earlier queued messages, in the order you sent them. **Stop and send** stops the running answer and sends your new message next; earlier queued messages keep their order behind it. Choosing Stop and send is your consent to stop that answer; there is no extra confirmation ([decision](../Design/Decision_Register.md#send-while-an-answer-is-running---2026-11-29)).

The small arrow beside **Send** offers both choices for one message without changing the default. To override the Voice default for one spoken request, start it with:

- "stop and …", "stop this and …" or "instead, …" to stop the running answer and send;
- "queue this …", "queue, …", "after this, …" or "when you're done, …" to queue.

Kora removes only that leading phrase; the rest of your request is sent unchanged. The routing review shows which choice applies before you send.

If stopping is not accepted (for example the answer is already finishing), your message stays queued behind it and the status says so; use **Stop this answer** if you still want to cancel it. A stopped answer that fails for another reason, and any manual or recovery hold, still holds queued messages until you choose **Resume**. If the saved defaults are unavailable, **Send** refuses and asks you to choose from the arrow or repair the setting; nothing is guessed ([preference owner](../src/Kora.Application/Configuration/PromptSubmissionConfigurationService.cs)).

## Independent ordinary conversations

In Settings, **Independent ordinary conversations** lets you select a desired future maximum of **1** or **2** (default **2**), choose **Review maximum**, inspect the current/proposed values and shared device-local scope, then **Confirm maximum** or **Cancel review**.
Refresh is in the card's top-right cog menu, named **Ordinary conversation execution maximum actions** for accessibility. Its **Refresh ordinary conversation execution maximum** action keeps the same private-host admission as Review; an unavailable preference leaves the controls disabled. Opening the menu changes no preference. Reviewing or saving starts no work and cancels no work ([shared preference workflow](../src/Kora.Application/Configuration/ConversationExecutionConfigurationService.cs)).

Equivalent original typed or activated commands are `get conversations.execution-maximum`, `review conversations.execution-maximum to 1` (or `2`), `confirm conversations.execution-maximum`, and `cancel conversations.execution-maximum`.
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

At the top of Settings, choose **Undo the last settings change**. Inspect the exact current and previous preference, saved/default source and shared device-local scope. Separately choose **Confirm settings undo**, or **Cancel settings undo** to write nothing. Review lasts 60 seconds ([shared undo workflow](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

**Confirm settings undo** and **Cancel settings undo** are disabled and skipped by Tab navigation until a current review can be confirmed ([native controls](../src/Kora/SettingsWindow.axaml), [keyboard regression](../tests/Kora.Windows.IntegrationTests/BoundedSurfaceAccessibilityTests.cs)).

There is only one candidate from this run: the last confirmed registered appearance/presence, summary-cap, Kora-volume or ordinary response-mode change. Restoring a default removes the saved override; summary limits restore the exact previous pair. Undo is unavailable after restart or privacy/lifecycle closure, and cannot overwrite externally changed or unconfirmed preferences. A successful undo is a new audited save, consumes that candidate and offers no redo ([registered settings](../src/Kora.Core/Configuration/RegisteredSettings/RegisteredSettingRegistry.cs), [undo validation](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

For registered appearance/presence preferences, summary caps, Kora volume, ordinary response mode and response timeout, type **undo the last settings change**, then separately **confirm settings undo** or **cancel settings undo**. Activated voice uses the current name, for example **"Kora, undo the last settings change"** ([command route](../src/Kora.Application/ViewModels/MainViewModel.RegisteredSettingUndo.cs)).

Review by voice and confirm in native Settings, or review in native Settings and confirm by voice, without starting over. Appearance/presence undo added under D9 requires complete spoken setting/current/prior saved-or-default readback through speech policy before voice confirmation; forbidden or failed readback refuses the spoken route. Voice-originated review keeps its consent, call restrictions and typed voice audit when confirmed natively. Changed state requires fresh review ([shared owner](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

Only future eligible output changes. Undo does not replay speech, call an AI, restore microphone consent, listening, permissions or grants, change providers/devices/retention/security, or reverse external actions. If a save is unconfirmed, inspect the saved preference and audit before explicit recovery; Kora does not guess whether to retry or roll back ([scope and recovery](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

Confirmation owns the write before audit or preference callbacks can run. Closing Kora waits for that write to finish; it does not promise rollback. If the original private host or native review closes during a failure, the late error does not replace the retired response or privacy-recovery panel. Inspect saved state and audit under fresh private admission ([operation lifetime](../src/Kora.Application/ViewModels/MainViewModel.RegisteredSettingUndo.cs)).

Settings uses plain-language labels and short status summaries. For example,
**Logging** describes diagnostic and security record storage without naming the
database, and **Providers** shows AI service and model choices rather than raw
configuration data. Saved values, defaults, unavailable settings and recovery
instructions remain distinct. Advanced typed commands retain their existing
option IDs and structured output.

### Review an assistant appearance suggestion

In a local UI conversation, ask for a theme, native reader text scale or presence
suggestion. An admitted model can answer with one exact `set appearance.theme
to dark` (also `system` or `light`) or `set appearance.reader-text-scale to 125`
suggestion, using the registered reader percentage range. For a less distracting
presence, the complete answer can be `set appearance.movement-speed to 50` or
`set appearance.presence-display to false`. The existing presence timeout,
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
device-local scope. Separately choose **Confirm exact setting change** to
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

Ask for the existing response-window hide delay in an Active conversation. One admitted answer is `set appearance.response-timeout to 15`: an exact canonical integer from 1 through 60 seconds, default 5. This is not a provider/request deadline ([preference](#independent-visibility-timeouts), [registered values](setting-proposals.md)).

Choose **Review setting suggestion...** on that exact answer in either conversation window, or type `review response timeout suggestion` for the host-pinned successful answer. Activated voice uses the current name, for example **"Kora, review response timeout suggestion"**. Review shows current/proposed seconds, saved/default provenance and shared device-local scope; it saves nothing ([shared review](../src/Kora.Application/Configuration/AppearanceSuggestionReview.cs)).

Separately choose **Confirm exact setting change**, or use `confirm response timeout change`. Use **Cancel setting review** or `cancel response timeout review` to write nothing. Reviews expire after 60 seconds and recheck source, preference, host/privacy and original-channel call admission. A UI click cannot relabel a voice request as native authority ([command route](../src/Kora.Application/ViewModels/MainViewModel.ResponseTimeoutSuggestions.cs)).

Always show, presence timeout, questions, approvals and response action links retain their existing visibility behavior. No response is regenerated or replayed, and no provider deadline, microphone consent or other setting changes. Unconfirmed saves require explicit Settings/audit inspection, not automatic retry or a rollback claim. A confirmed change supports the [shared one-change undo](#undo-the-last-registered-settings-change).

### Navigate without changing a preference

The [seven exact Settings-tab commands](commands.md#open-an-exact-settings-tab) select Appearance, Speech & audio, Responses, Sessions or Calls in this same singleton window.
`open microphone settings` and `open audio settings` only navigate to Speech & audio; Choose microphone, consent, listening, provider Refresh and all Save/Apply actions remain separate explicit native controls ([controller](../src/Kora/SettingsWindowController.cs), [named tabs](../src/Kora/SettingsWindow.axaml)).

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

In the already-open **Sessions** window, select an exact session and use **Quiet routine notices for this run**. This one choice suppresses first Work/Maintenance notices before fatigue accounting and hides their notice rows. **Turn routine quiet off** and **Reset routine quiet to Off** clear it. Default is Off on every Kora restart; there is no saved setting or scheduled duration.

Status reports On/Off, omitted routine rows and suppression/no-replay reasons separately. Failures, Attention, mandatory safety/recovery output, questions/approvals and authoritative work/queue/status/citations remain unchanged.
Clear admits future new notices only; old muted records can be passive `RoutineSuppressedNoReplay` status, never deferred backlog or speech. Unknown/private/closed/stale/audit/storage state refuses with explicit recovery.

This does not change speech/listening/captions, call/privacy policy, approval authority or work. Quiet-hour schedules, multi-session reminders, proactive speech and broad model/typed quiet settings remain unavailable. Existing [exact event commands](commands.md#trusted-local-events) remain separate; a suppressed routine event cannot be deferred into a replay.

## Per-session retention status and hold

### Read-only hypothetical policy preview

In **Settings > Sessions**, refresh the saved archive and deletion settings, choose separate proposed archive/deletion days, then select **Preview affected sessions**. Choosing days alone does nothing. The proposal must have archive before deletion, within the existing 1-365 day policy bounds ([proposal controls](../src/Kora/SettingsWindow.axaml)).

Complete separates hypothetical newly due archive/delete counts from already-due recorded deadlines and kept, work-held, unknown-hold and removed exclusions. Deletion takes precedence over archive.
Question status is not read from private payloads, so retained questions are conservatively excluded as unknown. These are not cleanup eligibility or storage-removal forecasts ([aggregation and metadata reader](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.RetentionPlanner.cs)).

Incomplete or Unavailable means **no aggregate**, not zero. The bounded metadata scan has finite candidate/encoded-byte/time limits.
It expires and retires on edits, source/policy/preference or private/owner/control changes, refresh, close, cancellation or timeout. Explicitly Preview again; there is no automatic replay ([planner lifecycle](../src/Kora.Application/Configuration/SessionRetentionPlannerService.cs)).

Preview never saves/resets policy, changes recorded deadlines, archives/deletes/holds sessions or revokes sources. Current policy remains future-only; implementation and deterministic validation do not enable broader capabilities or claim E/Q qualification ([implementation boundary](../Design/User_Configuration.md#read-only-hypothetical-session-retention-planner)).

### Exact existing session controls

These are **Sessions** controls, not global preferences:

| Control | Scope |
|---|---|
| Refresh retention / Read exact ID retention | Recorded activity/due/kept/purged/hold metadata only; never resumes, renews activity or cleans up |
| Keep this session / Use ordinary retention | Exact ID/generation/date review followed by native confirmation or policy-admitted spoken confirmation; ordinary retention retains original due dates |
| Preview confirmed policy for this conversation / Confirm apply-now and disclosed action | One ordinary idle conversation; old/new UTC deadlines and immediate action review, then separate native confirmation |
| Attach / inspect / replace / remove retained attachment | One immutable UTF-8 text/Markdown file per session, 256 KiB including BOM, sixteen retained profile files, no eviction |

Keep stops automatic archive/delete only, not execution or egress checks.
For voice, say `Kora, session retention review <session-id> keep` (or `ordinary`), then `Kora, session retention confirm <session-id> <review-id>` using the returned exact IDs within 60 seconds.
Kora opens the native review and reads back the session name, ID, hold choice and unchanged archive/delete UTC dates before committing on the original voice channel.
Forbidden or incomplete speech, protected calls, changed source/state or expiry refuse the spoken change; the native review remains available. Confirmation is one-shot, with no automatic retry or apply-now cleanup ([confirmation workflow](../src/Kora.Application/Hosting/SessionRetentionCommandService.cs)).
For apply-now, first refresh confirmed session preferences in Settings, then select one conversation (or read its exact ID retention metadata). Preview is read-only. Confirmation changes only that conversation's policy/deadlines from its original activity; any reviewed due archive or deletion executes now, not on an unreviewed later tick ([single-conversation workflow](../src/Kora/SessionsViewModel.RetentionApply.cs)).

Kept, removed, live/queued/question/Unknown/unavailable work, held unsent input or uncertain resource/copy state cannot be confirmed. Changed policy, source, inventory, selection, private ownership/call state, expiry or due-action cutoff requires a fresh native review. Cancel makes no changes. Unknown commit/copy completion needs durable inspection, not retry or rollback assumptions. Perpetual grants, audit/diagnostics and original/external files have independent lifetimes ([scope and recovery](../Design/User_Configuration.md#explicit-single-conversation-apply-now)).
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
[attachment commands](commands.md#attach-one-text-file-to-an-exact-session-native-only)
and [retained metadata](windows-and-tray.md#retained-session-attachments-metadata-only).
No typed/voice/model attachment capture, global keep, bulk apply-now or forced cleanup
is delivered; [single-conversation apply-now](#exact-existing-session-controls) is a separate native review.

## Local speech text

Speech text is **Off** by default. In response settings select **Inspect speech
text**, choose **CurrentUtterance**, then **Save speech text only**. Reset saves
**Off**. The native caption shows selectable exact approved text only during
matching actual response playback, not while synthesis is pending or speech is
suppressed. It does not steal focus when shown.

Exact typed or current-name activated commands are `list speech text settings`,
`get display.speech-text`, `status display.speech-text`,
`set display.speech-text to Off`, `set display.speech-text to CurrentUtterance`,
`set display.speech-text to CurrentSentence`,
and `reset display.speech-text`. These only inspect/save the device-local
preference; they never speak, replay or open the microphone.

The exact natural command `show the current sentence` saves **CurrentSentence**.
`keep speech text visible for ten seconds` saves a **10-second** dismissal delay
without changing caption mode. Delay commands accept canonical numerals 0-30 or
English number words zero through thirty. Use `one second` / `1 second`;
all other values use `seconds`. Compounds twenty-one through twenty-nine accept
one hyphen or one space (`twenty one`). Extra words, fractions, signs and
out-of-range values are rejected without clamping. Typed input may omit the
current name; activated voice retains the current-name and protected-channel
gates. These aliases use the same native save, audit and readback operation
([exact grammar](../src/Kora.Application/Configuration/SpeechTextCommand.cs)).

**Current sentence (unavailable in this build)** is also an explicit native
choice in Speech and audio settings. It requests the exact source sentence
reached by actual playback, not a timing estimate or rewritten text. This build
has no qualified Windows voice/rate/output profile for sentence alignment, so
sentence captions remain **unavailable**; ordinary speech and the complete visual
answer remain available. Missing or invalid alignment never becomes an utterance
caption. Saving this choice does not test your device or enable a provider
([native choice](../src/Kora.Application/Configuration/SpeechTextChoice.cs), [production alignment gate](../src/Kora.Windows/Audio/WindowsTextToSpeechService.SentenceAlignment.cs)).

Captions clear immediately on interruption, replacement, lock,
ownership/privacy/call change or unconfirmed configuration. Corrupt or pending
preferences keep captions off; inspect saved state and audit receipts before
explicit repair. Required approval/error panels remain visible independently.
After **normal successful completion**, already-observed text remains for
**5 seconds** by default and is labelled **PREVIOUS SPEECH**. The caption's
**Pin / Unpin** button keeps that one caption visible after completion. Unpin
uses the original deadline, not a new delay. Pinning never bypasses the immediate
retirement rules above, and is never saved across responses or restart.

In Settings choose **Placement** or **DismissalDelay**, inspect, choose an exact
value, then **Save caption option only**. **Reset selected caption option**
resets only that option. These device-local options do not enable captions:

| ID | Choices / bounds | Default and reset |
|---|---|---|
| `display.speech-text-placement` | `BottomRight`, `BottomLeft`, `TopRight`, `TopLeft` on the chosen working area, 24-DIP margin | `BottomRight`; primary display unless explicitly selected this run |
| `display.speech-text-dismissal-delay` | Canonical integer seconds, 0-30 | 5 |
| `display.speech-text-word-emphasis` | `true` / `false`; requires qualified source alignment | `false` |
| `display.speech-text-pin` | `true` / `false`, current observed caption only; run-only | `false` |

Each has exact `get/status <id>`, `set <id> to <value>` and `reset <id>`.
`list speech text settings` discovers the persisted options; exact pin status
shows its run-only scope. Invalid saved options are rejected, not defaulted.

For optional emphasis choose **Word emphasis (requires qualified alignment)**, inspect the offered value, choose `true` or `false`, then **Save**. The status shows the actual saved/effective preference. Typed or current-name activated input can use `set display.speech-text-word-emphasis to true`; reset saves `false` without changing caption mode, position or delay ([shared controls](../src/Kora.Application/ViewModels/MainViewModel.SpeechText.cs)).

**Word emphasis is unavailable in this build:** no exact Windows voice/rate/output profile is qualified. A saved `true` is a request, not a claim that highlighting is active. Unavailable word alignment leaves ordinary sentence/utterance text unchanged; it never estimates timings or starts new speech ([alignment gate](../src/Kora.Windows/Audio/WindowsTextToSpeechService.SentenceAlignment.cs)).

When qualified evidence is available, only the exact engine source range already reached by the output device is underlined. Emphasis never replaces your keyboard/pointer selection or the text you copy; retained **PREVIOUS SPEECH** has no active word ([native surface](../src/Kora/SpeechCaptionWindow.axaml.cs), [source consumer](../src/Kora.Application/Voice/SpeechCaption.cs)).

Sentence alignment has a [native callback implementation](../src/Kora.Windows/Audio/WindowsTextToSpeechService.SentenceAlignment.cs), but no qualified production Windows profile. Kokoro and legacy providers do not attest alignment; there is no timing, utterance or rewritten-text fallback.
Recover ordinary utterance captions by explicitly selecting **Show spoken words** for future playback; changing modes never replays retired text ([shared consumer](../src/Kora.Application/ViewModels/MainViewModel.SpeechText.cs)).
Broad natural caption commands and rich browser/HTML/
diagram rendering remain unimplemented.

**Caption screen — until Kora restarts** is available in **Settings > Responses** and the caption. Choose a connected screen and press **Use selected display**; the section's top-right cog offers **Use main screen** to reset to the current main screen.
Labels show ordinal, primary designation and safe working-area geometry; they are not durable display identities. No monitor choice is saved; restart returns to primary.

Choosing while speech text is Off applies only to the next eligible caption; it does not enable captions or speak/capture. Choosing while eligible text is visible moves only that observed caption, keeping its original completion deadline and pin. The saved corner remains relative to the chosen display's current working area/DPI; tiny areas clip rather than spill.

Display changes expire old choices. If the explicit display disappears or is unknown, the caption immediately hides and retires, even when pinned; it does not move private text to another monitor.
Inspect the display status, then explicitly select a current display or **Use main screen** when the owning unlocked/private/call gates allow it. Retired text never returns. This recovery does not repair caption preferences, clear privacy/ownership/call holds, or replace required response/question/recovery panels.

## Windows-native speech rate

**Settings > Speech & audio** provides a bounded draft, **Refresh Windows rate
preference only**, **Save Windows-native rate only** and **Reset Windows rate to
normal (0)**. The independent `speech.windows-rate` accepts canonical integer
**-10 through 10**, default/reset **0**. These are native Windows engine units,
not percent, a multiplier or universal words per minute. See the
[Microsoft API](https://learn.microsoft.com/en-us/dotnet/api/system.speech.synthesis.speechsynthesizer.rate?view=net-10.0-pp).

Discovery/status explicitly qualifies provider support. Save/reset requires
the installed available **Windows** provider and qualified Kora-owned adapter.
**Kokoro is unsupported and unchanged**; a saved Windows rate is retained but
never reported as a Kokoro speed effect. Unknown state stays unavailable.
[Exact typed/current-name ACTIVATED commands](commands.md#inspect-or-change-windows-native-speech-rate)
use the same admitted host workflow, not model settings tools.

Exact typed/current-name activated **speak faster** and **speak slower** adjust the freshly admitted desired Windows rate by **1 provider-native unit** ([domain step](../src/Kora.Core/Configuration/WindowsSpeechRate.cs#L21)).
At -10/10 the result explicitly reports unchanged without a write or success audit; reaching a bound is reported explicitly. Kokoro remains unsupported; aliases never select Windows for you ([rate action](../src/Kora.Application/Configuration/WindowsSpeechRateConfigurationService.cs#L118)).

Saving/resetting retires active and queued speech. Only future eligible Windows
synthesis consumes the owned engine rate, after the previous synthesis lifetime
quiesces; changing it never starts or replays speech. Full interrupted responses
and mandatory previews stay visual. No capture/consent, provider/voice/output
selection, asset install/download, global SAPI/mixer/default-device, zero-volume/
protected-call policy or retention/grant/history setting changes.

Original input, host-owned audio session/generation, current name/provider/source/
policy/privacy/topology and visible native-lifetime identity must remain current.
Required requested/terminal audit, atomic save/exact readback and committed intent
precede activation. Corrupt or unconfirmed files cannot silently default on restart.
Inspect saved state and audit/intent receipts before explicit repair and refresh;
refresh does not clear an unconfirmed marker. Reset removes only the rate override.
Deterministic source/native-seam tests do not establish acoustic or installed
acceptance.

## SQLite diagnostic retention

**Settings > Logging** provides **Refresh diagnostic settings** and **Save
diagnostic storage limit**; the card's top-right cog offers **Reset diagnostic
storage to 30 days**. The single `logging.sqlite-diagnostic-retention-days` option accepts
an exact integer **1–365**, default/reset **30**. Discovery/status shows saved or
default provenance, desired/effective days, fresh revisions and explicit recovery.
The [exact typed/current-name activated commands](commands.md#sqlite-diagnostic-retention)
call the same host workflow; configuration is not a model tool or effect grant.

Only newly committed **ordinary SQLite** logs, completed spans and their owned
links use the confirmed policy. Existing deadlines never change, including
across restart. **Apply-now and immediate deletion are unavailable.** Saving
or resetting does not run pruning or change cleanup scheduling.

Independently configured audit retention, daily files **30 days/30 files**,
session/chat/history, every approval and every grant are unchanged by this option.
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
**Reset security record storage to 90 days**. `logging.audit-retention-days` admits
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
Session/chat/history, approvals/tasks/questions, ordinary SQLite
**1–365/default-reset 30**, daily files **30 days/30 files**, resource/call/audio
behavior and cleanup schedules are unchanged. No full retention-cleanup,
forensic/encryption or installed/native/acoustic qualification is claimed.
See the [canonical bounded contract](../Design/User_Configuration.md#delivered-bounded-future-only-audit-retention-r10r04).

## Release maintenance (notify-only)

Open **Settings > Maintenance > Review update options**.
This is metadata review/browser navigation, not an installer or updater.

| Choice/control | Behavior |
|---|---|
| Production / Preview | Stable only / explicit published-beta opt-in; no drafts |
| Public metadata checks for this run | Off by default, unsaved; separate network permission |
| Check canonical releases | Initial check, then six hours plus jitter and failure/rate-limit backoff; respects the current deadline |
| Review this exact verified release | Displays version/source/architecture/digest/canonical page and unsigned disclosure |
| Open reviewed canonical release page | Requires fresh exact review; browser navigation is not download/install approval |
| Snooze this version (24h) | Current run and exact fresh Available notice only, never safety/approval prompts |

Failed/expired/changed/private/call-held results retire review and cannot open.
Unavailable/Unknown/RateLimited are not verified current; a prior success stays
historical and becomes stale after six hours. Recovery does not replay checks.
Only bounded metadata/manifest bytes are fetched, not application/source/setup.
Hashes are not publisher signatures; x86 has no installer qualification.
See [cached command/status reference](commands.md#exact-cached-release-maintenance).
Cached status/review/snooze cannot grant network permission or perform Check/Open.
Activated voice can separately review **maintenance open**, **maintenance refresh**, **maintenance checks on/off**, **maintenance channel production/preview** and **maintenance interval 1-168 hours**, then say **maintenance confirm** in another utterance within 60 seconds.
Complete readback includes the exact external version/URL for Open, or the network host for checks; forbidden speech or changed privacy, ownership, call policy or target refuses the action. Settings remain run-only until saved natively ([voice review owner](../src/Kora.Application/Maintenance/MaintenanceCommands.cs), [readback and actions](../src/Kora.Application/Maintenance/MaintenanceViewModel.cs)).

## Models

The model-location controls set where Kora is allowed to use AI:

- **Allow local models** is on by default. It is a location permission, not runtime/model qualification.
  The release must also approve a particular model and you must review access
  to its running instance. This build approves no local model profile.
  Turning it off cancels an in-flight local request and prevents later
  requests from reaching Ollama.
- **Allow hosted models** is off by default. Copilot has a separate explicit
  [live-evaluation runtime/account setup](copilot-requests.md); Claude's
  account-use approval remains unavailable.
  Enabling this permission neither signs in nor sends data,
  and there is no automatic cloud fallback.

These device-local choices are applied immediately and retained across
restarts. Exact built-in commands remain available when both choices are off.
Use **which models are enabled**, **enable/disable local models**, or
**enable/disable hosted models** as typed or activated voice commands to read
or change the same settings. Model-setting writes are security audited.

The separate **Settings > Providers** controls save your preferred service and
model. They do not install a runtime, enable answers or approve transmission.
Reviews for a provider switch, memory use or file-based answers retain their
own availability and consent requirements.
Enabling a model location is not permission to upload clipboard/file
previews, persist memory or bypass action approval. There is no automatic
provider fallback or confidence-based handoff.

### Accounts

**Settings > Providers > Accounts** lists each online AI service with its sign-in status and one button.

- **Claude**: **Sign in to Claude** opens a private window where you paste a Claude API key. Kora checks it with Anthropic, then saves it in Windows Credential Manager for your Windows account. When signed in, the button becomes **Sign out of Claude**, which deletes the saved key. See [Claude sign-in](claude-requests.md#sign-in-to-claude).
- **GitHub Copilot**: **Sign in with GitHub** opens a private window that shows a code to enter at github.com/login/device. Kora needs the GitHub Copilot app installed (`winget install GitHub.Copilot`); it finds and verifies it automatically. When signed in, the button becomes **Sign out of GitHub Copilot**. See [Sign in with GitHub](copilot-requests.md#sign-in-with-github).

Sign-in and sign-out are native-only. The exact `sign in providers.app.service` command can open the window for the desired service, but every step still needs your clicks, and a saved credential is never shown again. When a session uses an online service, Submit sends its requests automatically and records each send in the audit log.

### App default service and desired profiles

**Settings > Providers > Default service and model** is configuration only. Initially the desired service is **On-device (Ollama)** if a supported Ollama installation is observed; otherwise **Not selected**. Unknown installation is not selected. A detected executable is not a running runtime, an available model, consent to generate, or account/egress authorization.

1. Open the **Default service and model** actions cog and choose **Refresh** (**Refresh services and models** for accessibility). This checks the selected service, including an unsaved choice, without changing saved settings.
2. Choose **Not selected**, **On-device (Ollama)**, **GitHub Copilot**, **Claude** or **Codex**. Picking a service changes the draft without changing saved settings or erasing other services.
3. **Save default service**, or pick a model from the model list, choose its thinking level and conversation size, and **Save service and model settings**. The list is the same picker the chat window uses, showing pinned models first; search filters it and the pin button pins or unpins a model. Picking a model only fills the unsaved choices: it keeps the saved thinking level and conversation size when the new model offers them, and selects an option when it is the only one. If the saved pins can't be read, the list says so and the actions cog offers **Reset pinned models**. These correspond to the exact model/reasoning/context choices supplied by the service. Refresh again from the same cog after a completed save; reselect current advertised choices before a new change.
4. With a current saved complete profile, use **Review model change**, **Review thinking level change** or **Review conversation size change**. Compare the current and proposed settings, then **Confirm model settings change** or **Cancel change**.

Individual edits retain the saved other fields, app default service and other service tuples. A model edit never replaces incompatible reasoning/context IDs: use the complete draft/save above to choose all dependents explicitly. Missing/stale complete bases and changed selection/ownership/privacy/call/session/generation/app/account/catalogue state reject confirmation. No individual app field reset exists; selected-service tuple reset remains unresolved, not a substitute.

Copilot and Claude models appear after you sign in under [Accounts](#accounts); see the [complete Copilot guide](copilot-requests.md). Sign-in never reuses ambient machine credentials and does not qualify the runtime for production. The separate [Ollama live evaluation](#optional-ollama-live-evaluation) can admit only the supported running local runtime and pinned model. Local release qualification and Codex authentication remain unavailable ([composition](../src/Kora/ProviderProfileComposition.cs), [release authority](../src/Kora.Definitions/Qualifications/BundledLocalModelQualificationAuthority.cs)).

Status separates saved choices from models that are ready to use. Unknown, expired, retired, cross-service, changed-account or changed-catalogue values do not select replacements. **Reset default service** re-observes Local-if-installed/otherwise-Unset and retains all service tuples. **Clear model settings for this service** removes only that tuple and leaves it unresolved.

This is independent of the unchanged **LocalOnly** `providers.default-mode` safety default and existing bootstrap local-model switches. Only subsequent eligible provider-neutral policy turns consume profiles; app edits never reroute/cancel/retry an admitted turn or change the buffered local bootstrap reasoner.

Durable session inheritance/overrides use the separate Sessions controls below. Generic unscoped “Use Claude” and one-turn directives remain deferred; existing [app-scoped commands](commands.md#inspect-or-change-app-provider-profiles) never alias session changes. Larger context choices cannot override Kora's limits. Failed/unconfirmed writes require inspecting saved state and audit/control receipts before explicit repair and refresh, not automatic retry.

Saving a Claude profile is not streaming approval. Settings-routed Claude answers are buffered; the implemented stream runtime requires separate exact-profile stream evidence, which signing in never supplies. See [Claude streaming runtime](claude-requests.md#native-text-streaming-runtime).

### Review local runtime admission

In **Providers**, **Review local runtime** checks for one independently release-qualified profile before inspecting a runtime. This build has no accepted qualification, so it reports Unavailable without running Ollama. Installation or your consent alone cannot qualify a model ([release authority](../src/Kora.Definitions/Qualifications/BundledLocalModelQualificationAuthority.cs), [review workflow](../src/Kora.Application/Dependencies/OllamaAdmissionWorkflow.cs)).

If a future release includes accepted evidence, review shows the exact runtime, model and bounded options. **Allow reviewed runtime** separately admits only that current instance/account/session for this Kora lifetime; select its available profile separately. The review expires, and changed evidence, ownership or runtime identity requires a new review ([review contract](../src/Kora.Application/Dependencies/OllamaAdmissionReview.cs), [receipt broker](../src/Kora.Windows/Dependencies/WindowsOllamaAdmissionBroker.cs)).

**Revoke local runtime access** closes Kora's live receipt and removes the saved review choice; it does not stop, install or download a process/model. Restart never restores live process authority. If state is malformed or unconfirmed, inspect diagnostics and security records, revoke the saved choice explicitly, then review again. A failed write/audit is not successful admission and there is no automatic retry or hosted fallback ([workflow](../src/Kora.Application/Dependencies/OllamaAdmissionWorkflow.cs), [preference storage](../src/Kora.Application/Configuration/LocalModelAdmissionPreferences.cs)).

### Optional Ollama live evaluation

This is separate from production qualification and **Review local runtime** above.
Quality, latency, offline-egress and integrated-host release qualification are incomplete.
Kora does not sandbox the external runtime's own network or storage.

1. Install and start the supported Ollama **0.35.1** runtime with **qwen3:1.7b**
   using the existing reviewed setup or separately from a trusted source.
   The installed model must match the exact digest displayed in review
   ([supported setup constants](../src/Kora.Windows/Dependencies/WindowsOllamaSetupService.cs)).
   Other versions, models or endpoints are unavailable; there is no substitute.
2. In **Settings > Providers > Optional Ollama live evaluation**, choose
   **Inspect running runtime for evaluation**. Kora reads only bounded metadata at
   `127.0.0.1:11434`, checks the exact executable/account/session/process and shows
   the runtime/model and their hashes. It does not start Ollama, download a model or
   run inference during inspection. Inspection does not enable execution.
3. Review the displayed subject and limitations, check the explicit evaluation
   consent, then choose **Enable reviewed runtime for live evaluation**.
   Confirmation rechecks the exact subject. The review expires after five minutes;
   changed or unavailable identity requires inspecting again.
4. Refresh services/models from the **Default service and model** actions cog.
   Select **On-device (Ollama)** and the model labelled **live evaluation; not
   production-qualified**, **Off** reasoning and **Host-bounded** context, then
   **Save service and model settings**. Session overrides remain separate.
5. Use the existing conversation or owned-agent authoring workflow. All existing
   permissions, tool approvals, current-source checks, bounded output validation,
   proposal review, explicit adoption and separately confirmed **Save** still apply.
   An agent proposal uses schema-constrained output; the schema does not approve it.

Evaluation lasts one hour in memory only and ends on privacy/ownership loss,
runtime/model drift, expiry or **Revoke live evaluation**. Restart does not restore
it, even if the profile is saved. Revocation does not stop the external process.
Closing the controls discards an unconfirmed review and cancels/joins setup work.
Failed audit or metadata checks leave evaluation unavailable, without automatic
retry or hosted fallback ([evaluation owner](../src/Kora.Windows/Dependencies/WindowsOllamaEvaluationSource.cs),
[native controls](../src/Kora/SettingsView.OllamaEvaluation.cs)).

### Exact session provider overrides

In **Sessions**, select an existing exact session, expand **Selected-session provider overrides**, then **Refresh exact session provider status**. Status separately shows saved sparse values, inherited flags/app values, effective resolved/unavailable tuple and current catalogue/account provenance.

Service/model/reasoning/context each start as **Inherit app**. Review one exact desired field, then use **Confirm exact selected-session proposal** separately. **Inherit app service/model/reasoning/context** resets just one field; **Use app defaults for this session** reviews clearing all four. Cancel/close saves nothing. Session overrides never write app preferences.

Choose only one model, reasoning or context option in the independent field pickers; the other two choices come from the current effective tuple, not the separate full-profile draft. Review shows old/new whole effective tuples and sparse changes. Only the selected field becomes explicit. Missing/incompatible state requires complete-profile recovery; retained nulls inherit later app edits. Changing a picker invalidates confirmation.

Service can remain desired/unresolved. Model-dependent saves require the current exact advertised catalogue, available for Copilot and Claude only after signing in under Accounts. Production qualification remains separate. A service override inherits that service's app tuple, not another service's IDs. Stale session/selection/generation/policy/app revision or catalogue/account changes refuse confirmation without substitution.

Later edits affect future admitted provider-neutral turns only. Existing LocalOnly/handoff/envelope boundaries and the buffered local bootstrap reasoner are unchanged; no authentication, network/model call or egress is enabled. [Exact commands and recovery](commands.md#inspect-or-change-an-exact-session-provider-profile) share the same private durable session-policy workflow.

**Review pending exact provider handoff** opens local volatile original-user review of actual audited host-issued offers, never sample/model-supplied envelopes. Production has no qualified offers and reports unavailable. Choose an offer, then **Read complete exact envelope** before explicitly approving context only, declining, cancelling or removing evidence.

Removal requires fresh review; close/expiry/privacy/ownership changes never approve. Complete context, evidence lineage/classification, identities/revisions, reason and destination are inert and bounded. No copy/export, content persistence/logging, speech, grant, provider enablement, network send or execution is added.

## Approvals

**Approvals** provides **Permission grants...** for the exact-operation manager.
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

Open **Settings > Approvals > Permission grants...**, or **Settings > Network > Permission grants...**. Both open the same native management window for exact operation grants and device-local URI permission rules, distinct from legacy model-action preferences or Markdown named-action lists. Opening it does not import or promote those preferences.

Settings shows active **Always** grants and device-wide URI rules. Choose **Permission grants...** in a selected session to additionally see that exact session's active grants, never another session's grants. **Show retained history** explicitly includes revoked/consumed records; Once records are available only in the selected-session history view. Changing this option clears the old results and requires Refresh.

Exact page retrieval and HTTPS MCP reviews offer **Once**, **This session** and **Always**. A matching saved grant is reused without another approval question. Always is not tied to the original request or session; This session is. Changed destination, delegated account, schema, arguments or implementation needs matching authority again. Revocation, ownership/privacy, authentication, current source and dispatch checks still apply; a saved grant does not make an unavailable operation available.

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

## Exact operation grants

Within **Permission grants**, exact operation records retain their existing bounded inspection, history and explicit revocation controls ([native window](../src/Kora/ExactGrantsWindow.axaml)).

Optional native **Stored scope** defaults to **Any** within the current Settings/session view. **Stored status** is fixed to Active until **Show retained history** is selected, then defaults to Any. Empty **Canonical ActionId** and **Original session GUID** mean any recorded value within that view. **Clear filters** explicitly restores these defaults; Refresh is still required. All specified predicates must match; they search successive bounded storage pages, not merely the displayed page, and cannot widen the session boundary.

ActionId is exact ordinal/case-sensitive lowercase ASCII (letters/digits/dots/hyphens, 1–128 characters). Origin is an exact nonempty canonical lowercase D GUID. Do not add spaces, uppercase, shortened GUIDs or names: invalid values are explicitly refused, not normalized or replaced with an unfiltered read. Source and skill labels are not authority or inferred ActionIds.

The inventory summary shows matches, validated candidates, advanced predicate omissions, advanced-through ID and Next/end. Each request advances at most **50 stored rows**, validates at most **51 candidates including deferred lookahead**, and returns **50 matches / 64 KiB serialized record metadata** at most. Byte-deferred matches are not skipped; empty pages can have Next.

Next is signed for the exact filter digest, current private store lifetime, original committed audit sequence/hash and predecessor. Any audit-head change or invalid/foreign cursor requires explicit Refresh, never a silent reset. Restart needs a fresh query. Malformed/oversized/duplicate rows and invalid provenance fail even when excluded by your filters.

Changing any filter retires current results/selection/history and single/batch previews/confirmations immediately, cancelling and suppressing late old queries. Fresh inspection and separate explicit confirmation remain mandatory. Original-session filtering is correlation only; independent Perpetual records remain searchable after origin removal. Stored Active does not mean allowed or executed.

1. **Refresh inventory** reads a bounded page (at most **50 records / 64 KiB**) from the current private store. **Next bounded page** continues only that unchanged store snapshot; if it changes, refresh instead.
2. Select the exact approval ID and choose **Inspect selected exact ID**. Review the current ID/revision, capability/source/skill, scope/original session/generation, creator/time/status, use count/last use/reason and SHA-256 binding identities. No raw parameters, scripts, credentials or provider bodies are shown.
3. For an Active record only, tick **I reviewed the exact displayed ID and revision** and press **Confirm: revoke this exact inspected ID/revision**. Only that unchanged exact record is revoked, audited and read back. Selection/close/privacy/ownership/control changes retire the confirmation; stale or already terminal records require fresh inspection.

For an explicit batch, select exact IDs from the current page with Ctrl/Shift, then choose **Preview exact selected batch**. Review EVERY enumerated ID/revision/scope/action/status and its safe binding/provenance. The complete serialized preview, including its identity, must fit **50 records / 64 KiB**; excess is refused, not truncated.

After inspecting one actual retained record, **Read history for this exact grant ID** opens a separate read-only list. **Next bounded history page** scans the same finite committed snapshot, including zero-match pages. Limits are **50 envelopes / 64 KiB complete output**, **4096 scanned prefix rows / 5 seconds per request**, and **15 minutes** for the signed exact-ID/viewer/store continuation. Source, record, cursor or predecessor failures are explicit; refresh and inspect, never assume empty success.

History has its own **Committed event outcome** filter: **Any**, Requested, Succeeded, Failed, Denied, Cancelled or Unknown. **Committed event initiator** offers **Any**, System, LocalUser, TypedCommand, VoiceCommand or ModelSuggestion. Empty **Exact ReasonCode** means any; otherwise it must be an exact case-sensitive canonical lowercase ASCII audit identifier (letters/digits/dots/hyphens, 1-128 characters). Unknown enums/labels, numeric enum input, whitespace/case repairs and overlong reasons are refused, never normalized or treated as Any. All three predicates are AND and match only the authoritative committed `SecurityAuditEvent`; they do not search formatted rows, request origin or separately retained Requested review details. A Requested review paired with a Denied terminal event matches Denied, not Requested. Every loaded entry and its provenance/prefix are validated before exclusion.

Editing or clearing history filters performs no read. It immediately cancels old work and retires rows, Next, actionable inventory selection and single/batch review. Only the previously explicitly inspected inert exact target is retained; choose **Read history for this exact grant ID** again. **Clear history filters** restores Any/empty without reading. The summary distinguishes scanned prefix rows and nonmatching scanned rows; zero matches can still have Next. Continuation authenticates the outcome/reason/initiator digest, exact inspected grant digest/store identity, complete native viewer, read-admission identity/control revision, finite ceiling/digest and predecessor. Filter values stay volatile, never entering logs, preferences, database rows, activity tags, audit payloads, model/tool/speech context, clipboard or export. No review, approval or activity lifetime is renewed.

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
Clear restores all three to empty/Any; choose explicit **Read history for this exact grant ID** to validate and read again. Errors use the operation status, without echoing entered IDs.
These are passive historical correlation, never session selection or approve/grant/revoke/renew/retarget/replay/execute authority ([history lifecycle](../src/Kora.Application/Interaction/ExactGrantsViewModel.HistoryFilters.cs)).

**Other committed changes Min/Max** and **Other requested grant references Min/Max** are independent inclusive count ranges. Empty means Any; all four bounds AND-compose with every existing history predicate and bind the versioned authenticated full-query digest ([query](../src/Kora.Core/Authorization/ExactGrantHistoryQuery.cs)).
Enter ASCII nonnegative integers from 0 through 2147483647, with Min <= Max per range. Negative/sign/whitespace/decimal/separator/undefined/overflow input fails explicitly without repair; the Int32 entry domain, not a new arbitrary cap, owns the upper limit ([entry](../src/Kora.Core/Authorization/ExactGrantHistoryEntry.cs), [shared parser](../src/Kora.Core/Storage/OptionalUnsignedDecimal.cs)).
These are counts of collateral change/review references on the complete validated committed envelope, not their identities/details/disclosure, execution, completeness, authority or grant/revoke/approve/replay permission ([disclosure](../src/Kora.Core/Authorization/ExactGrantHistoryPage.cs)).

Typing, **Clear history filters** or **Escape** retires rows/detail/selection/Next and review readiness without reading. Clear/Escape restore empty/Any, retaining only the inert inspected target; explicit Read is required.
Complete envelope/audit-prefix/provenance/count validation runs before exclusion, including beyond a full result budget within the same bounded prefix. Deferred matching rows are not skipped by continuation ([reader](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ExactGrantHistory.cs)).
Existing cancellation/privacy/owner/control/source/stale fences remain; no persisted setting, new schema/source reads/logging or audit mutation is added ([filter lifecycle](../src/Kora.Application/Interaction/ExactGrantsViewModel.HistoryFilters.cs)).

Reading/selecting history does not execute, replay, export, copy, speak, approve or cancel anything, or renew session activity. It clears single/batch revocation review; **Inspect selected exact ID** again before a new explicit confirmation. Closing/privacy/ownership/control/selection changes clear held rows and suppress late output.

Tick the separate **I reviewed EVERY displayed exact batch ID** confirmation and press **Confirm: revoke entire reviewed exact batch**. All unchanged Active targets and requested/terminal audit commit atomically, or NONE are revoked by the batch. A stale, missing, foreign, terminal or changed target requires fresh inventory/review. Reordering selection, changing pages or current control, privacy/ownership loss and closing the window invalidate the batch and late output.

Stored Active is **not** proof that an operation is currently allowed. Current applicability and already-running work are **unknown** in this window. Revocation denies subsequent exact-grant consumes; it does **not** stop or roll back an already-running effect. Missing/inapplicable data is not guessed. Failure or lost receipt certainty requires closing/reopening and fresh current inspection before any retry; no rollback is promised.

Perpetual records have no expiry/retention/eviction and remain inspectable/revocable independently after origin-session retirement, using a fresh CURRENT native control session. Removed scoped records are unavailable. No global **revoke all** scan, creation/edit/broadening, revival, export, current allow-decision explanation, tool/model invocation or generic voice/typed management is available. Direct lock/power and named-action gates are unchanged.

Filters are read-only native controls, not new tool execution descriptors or model/voice/typed commands. Resource/identity/destination/source/skill-name and current-applicability filters remain unavailable. Reads cannot mutate use counts or raw rows, change history membership, select/revive approvals, copy/export/speak/send content, renew session activity or trigger retention cleanup.

## Readiness and required tools

The setup queue checks local storage, setup record storage (SQLite internally), PowerShell 7 (`pwsh.exe`), and
Ollama/model inference on startup and refresh even when local model execution
is disabled, so readiness remains visible before it is re-enabled. A missing or unhealthy PowerShell
runtime shows a PowerShell setup task. The Readiness page displays the detected
PowerShell and Ollama/model status without requiring an approval prompt; review
buttons are shown only when the corresponding dependency needs action.
**Review PowerShell 7 setup** explains
the per-user winget installation and asks for explicit consent; installation
and a no-profile health check run only after approval. **Review local model
setup** separately asks permission to install Ollama and download the pinned
qwen3:1.7b model; Kora checks its digest and actual inference before using
it. Setup shows an indeterminate progress bar while Winget and the runtime are
starting, then a percentage bar with readable MB/GB transfer totals while the
model downloads. After transfer, the same area explicitly reports local
finalization, digest verification, inference testing and readiness refresh.
A newly installed package gets a bounded grace period to start its own runtime;
transient startup timeouts are retried before Kora starts a fallback owned
server. Terminal success or failure replaces the current phase in the same
status area. Missing local
inference opens this tab on startup. PowerShell readiness
does not gate local reasoning or the current C# built-ins. Neither setup button
grants permission to run an arbitrary script.
The optional Kokoro speech provider is offered separately and is not a
required queued setup task.

## Appearance

The tab groups **Appearance** controls first (theme, reader text scale, reduced motion and response-window behavior), followed by **Presence** controls (visibility, timeout and animation). Each field has a cog actions button at the top right of its card, inside the card padding. Clicking it opens **Reset setting**, affecting only that field ([settings layout](../src/Kora/SettingsWindow.axaml)).

The existing controls and exact typed/activated-voice commands share one
host-owned, typed appearance service. No model or network is needed. Enter
**list appearance settings** to inspect the fourteen admitted options, units,
defaults, bounds, scope and application timing ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs)).

| ID | Default | Values / units |
|---|---|---|
| `appearance.theme` | `system` | `system`, `light`, `dark` |
| `appearance.presence-display` | `true` | `true`, `false` |
| `appearance.presence-timeout` | `10` | 1-60 seconds |
| `appearance.response-timeout` | `5` | 1-60 seconds |
| `appearance.presence-size` | `360` | 240-600 pixels |
| `appearance.dot-size` | `100` | 50-200 percent |
| `appearance.dot-density` | `100` | 25-200 percent |
| `appearance.movement-speed` | `100` | 25-200 percent |
| `appearance.speech-scaling` | `true` | `true`, `false` (visual sizing only) |
| `appearance.speech-scale-amount` | `100` | 0-200 percent |
| `appearance.reader-text-scale` | `100` | 75-200 integer percent; native source/detail and complete serialized Evidence bodies only ([domain](../src/Kora.Core/Configuration/ReaderTextScaleSettings.cs)) |
| `appearance.native-presence-renderer` | `false` | `false` = Avalonia; `true` = Native (experimental); an environment startup default applies only without a saved choice |
| `appearance.reduced-motion` | `false` | `true` freezes presence particles; `false` follows Windows, never overrides Windows reduced motion ([precedence](../src/Kora.Core/Configuration/ReducedMotionSettings.cs)) |
| `appearance.conversation-on-right` | `false` | `false` = conversation left of reviews and contents in the expanded window; `true` = conversation on the right (**Conversation side** in Settings) |

Use **get appearance.theme**, **set appearance.theme to dark**, or
**reset appearance.theme**; substitute another listed ID and its typed value.
Voice input uses the currently configured assistant name, for example
**"Kora, set appearance.presence-timeout to 15"**.
The listed spoken names replace dots and hyphens with spaces:
**"Kora, set appearance theme to dark"** or
**"Kora, set appearance presence timeout to 15"**.
Integer values are numeric
and use the listed units; relative changes, number words and appended units
are not interpreted. Ambiguous, unknown and out-of-range appearance commands
show clarification instead of reaching a model or silently clamping.

The **Show presence** control and `appearance.presence-display` setting make
the animated presence optional. It is displayed by default. Turning it off
keeps the presence hidden across restarts while response, settings, approval
and other interactive surfaces remain available.

**Response-window visibility and topmost**

The native **Response visibility** and **Keep responses on top** lists share their audited setters with the [exact typed/current-name activated commands](commands.md#inspect-or-change-koras-response-window-visibility-preferences).
Choose **Always show** or **Hide when idle** (default); the seconds field sits below this list and is disabled for **Always show** ([controls](../src/Kora/SettingsView.axaml)).
They remain separate from the appearance registry, output response mode, speech captions and content retention ([native setters](../src/Kora.Application/ViewModels/MainViewModel.cs), [command workflow](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs)).

| Device-local option | Default | Exact natural on / off |
| --- | --- | --- |
| `response-window.always-show` | `false` | `keep responses visible` / `allow responses to hide` |
| `response-window.topmost` | `CompactOnly` | `keep response window on top` / `stop keeping response window on top` |

**Keep responses on top** offers **Never**, **Compact window only** (default), **Expanded window only** and **Always** ([policy](../src/Kora.Core/Configuration/ResponseWindowSettings.cs)).
Existing saved on/off preferences retain **Always**/**Never** respectively; changing window mode immediately reapplies the chosen policy ([persistence](../src/Kora.Application/Configuration/LocalAppearancePreferences.cs), [window mode](../src/Kora/ResponseWindow.Sessions.cs)).

Use `get/status <exact ID>` or `reset <exact ID>`. Visibility accepts `set response-window.always-show to true/false`; topmost accepts `set response-window.topmost to never/compact/expanded/always`, retaining true/false as Always/Never aliases.
Spoken targets `response window always show` and `response window topmost` also work. Each change preserves its companion, position and timeout ([grammar](../src/Kora.Application/Configuration/ResponseWindowCommand.cs)).
Inspection distinguishes saved evidence from unsaved defaults, while malformed or changed/uncertain evidence requires explicit inspection/repair before restart, not saving assumed defaults
([parser](../src/Kora.Application/Configuration/ResponseWindowCommand.cs), [confirmation](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs)).

Command results stay in the transcript without immediate speech or replacing question/security panels. Saving AlwaysShow does not reopen a dismissed window or resurrect old/private/revoked content; native source, privacy, call and presentation admission remain authoritative.
Topmost applies only to Kora's response window, not arbitrary OS windows, geometry, activation or foreground rights ([window controller](../src/Kora/ResponseWindowController.cs), [native response](../src/Kora/ResponseWindow.axaml.cs)).
Failure details do not auto-hide after the response timeout. They remain visible
until dismissed or replaced, unless privacy or presentation eligibility hides
them. This includes background application failures, even without a command.

Under **Appearance > Presence**, **Animation mode** switches
between **Standard** (Avalonia) and **Experimental** (native) without restarting Kora's
host services. Both use the same particle cloud. The old presence fades out
before its window and rendering resources are replaced, then the new one fades in. Switching waits for
startup, mouse gestures and presence-owned dialogs/file pickers to finish.
Position, hidden/minimized state and the remaining inactivity timeout are
retained; privacy and display eligibility are rechecked before showing it.
The status below the selector distinguishes a saved/pending choice from an
active or unavailable renderer. Failures are explicit and do not silently select
the other backend. Uncertain retirement requires normal exit, not a storage or
ownership reset. Native remains experimental; this does not qualify laptop
rendering performance or full physical interaction.
Both modes keep every visible state gently moving, including coral failures.
The **Reduced motion** checkbox, **use reduced motion** command or **set appearance.reduced-motion to true** freezes particle movement immediately after confirmed save in both modes. **Follow system motion**, false or reset returns to Windows behavior; Windows reduced motion still wins. Speech sizing and brief colour/visibility transitions remain independent, and hidden or ineligible surfaces do not keep animating ([binding](../src/Kora/Controls/PresenceMotionBinding.cs), [particle consumer](../src/Kora/Controls/PresenceControl.cs)).

The preference reloads on restart. A model's exact reduced-motion suggestion still needs separate native review and confirmation. **Undo the last settings change** supports native, typed and current-name voice review/confirmation with the [exact readback safeguards](#undo-the-last-registered-settings-change). Failed writes remain unconfirmed, without rollback promises ([undo](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

The saved renderer choice overrides `KORA_PRESENCE_RENDERER` on later startups.
With no saved choice, unset/`avalonia` uses Avalonia and `native` opts into the
native startup default. Invalid environment values are errors.
`set appearance.native-presence-renderer to true/false` uses the same audited
setting and runtime switch as the selector. Saving is not evidence that a
deferred replacement has completed; inspect the renderer status.

Use the field's top-right cog actions button and choose **Reset setting** to restore its default; opening the menu does not change the value. The button retains its setting-specific accessible name and tooltip and also opens with Space or Enter ([actions menu](../src/Kora/Controls/SettingActionsButton.cs)).
Reset affects only that field, not a whole group, profile or undo history. Updates revalidate the
typed value and current host revision before one atomic preference-file write.
A stale proposal requires a fresh inspection/proposal. A save failure retains
the previous saved/effective value and revision and shows the error.
Get distinguishes a saved preference from an unsaved domain default.
Successful changes update all open visual surfaces without reopening them.
Speech scaling changes only animation, not audio output or call policy.

**Reading text size** applies an absolute integer percentage immediately; its **Reset setting** action restores 100 ([editor](../src/Kora/SettingsWindow.axaml)).
Exact commands include `get/status appearance.reader-text-scale`, `set appearance.reader-text-scale to 75` (or 100/200), and `reset appearance.reader-text-scale` ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs), [ID parser](../src/Kora.Application/Configuration/AppearanceCommand.cs)).

Natural exact aliases add `use dark mode`, `use light mode`, `use system theme`, `get/status reader text scale`, `reset reader text scale`, and `set reader text scale to <integer> percent`.
Voice requires the current configured assistant-name prefix ([grammar](../src/Kora.Application/Configuration/NaturalAppearanceCommand.cs), [command reference](commands.md#natural-exact-app-theme-and-native-reader-text-scale)).

`increase/decrease reader text scale by <positive integer> percentage points` resolves fresh confirmed state at execution, with checked arithmetic and the same 75–200 registry bounds.
It submits the existing revision-bound proposal; stale concurrent changes refuse, not overwrite or silently clamp.
Number words and vague/selected-window requests are not inferred ([proposal workflow](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs)).

It scales only shared native DetailWindow Rendered/Source/continuous text, file/folder/retained attachment source bodies and exact cited/literal-match spans, the native clipboard snapshot source body, admitted complete serialized Evidence page bodies and their inert focused literal-Find spans, and the currently observed native speech-caption content text. New windows and live confirmed changes use original typography, never cumulative scaling. Trusted chrome, search inputs/result navigation, identity/location labels, consent/approval/question/error controls and caption labels, Pin/Unpin and display selector/status retain their own typography. Strings, bytes, digests and offsets are unchanged; the preference grants no content access/copy/export or persistence consent ([detail](../src/Kora/DetailWindow.axaml.cs), [file](../src/Kora/LocalFilePreviewView.cs), [span](../src/Kora/LocalFilePreviewView.Citations.cs), [clipboard](../src/Kora/ClipboardPreviewView.cs), [Evidence](../src/Kora/EvidenceWindow.axaml.cs), [caption](../src/Kora/SpeechCaptionWindow.axaml.cs)).

Unlike the older appearance options, reader-scale writes retain an unconfirmed marker until exact readback and the success audit complete. Invalid or unconfirmed state blocks new scaled readers with an explicit error; inspect saved evidence and audit receipts before repair, never blindly retry. The prior confirmed UI value is not evidence of successful persistence ([workflow](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs), [store](../src/Kora.Application/Configuration/LocalReaderTextScalePreferences.cs)).

Open Evidence readers and captions retire explicitly on unavailable preference evidence; source/private/call/window closure, replacement, interruption and failure/cancellation clear stale scaled content without reading or replaying again. Caption scaling changes neither caption enablement nor speech, exact playback identity, pin lifetime, native geometry/display choice or accessible labels. This is not global text scaling: inline guide/grant previews, compact responses/conversations, Evidence filters/query fields/navigation/provenance/status and incomplete pages, search/catalogues, caption chrome and browser/HTML/diagram/image/PDF readers are excluded. Full accessibility, hardware and Windows DPI acceptance remain open; see the [bounded contract](../Design/Information_Display.md#bounded-native-reader-text-scale).

Response pinning, topmost behavior and window placement retain their existing
direct controls but are not registered: their shared-file writes are outside
this bounded registry. Voice/audio/call, model, grants, retention, setup and
startup settings are not admitted here. Full verbal preferences and
model-facing settings tools remain future work.

### Application theme

- **System** - default; follows live Windows light or dark appearance.
- **Light** - always use Kora's light palette, with darker secondary text for
  descriptions and inactive navigation labels.
- **Dark** - always use Kora's dark palette.

The theme applies immediately to Settings, the presence, response surface,
documentation, and other Kora-owned visual surfaces.

### Independent visibility timeouts

- **Presence timeout** - default **10 seconds**; range **1 to 60 seconds**,
  in the **Presence** group under **Settings > Appearance** ([settings layout](../src/Kora/SettingsWindow.axaml)).
- **Response timeout** - default **5 seconds**; range **1 to 60 seconds**,
  beneath **Response visibility** under **Settings > Appearance > Response window** ([settings layout](../src/Kora/SettingsView.axaml)).

Presence hides automatically and without asking when it is idle or listening
and no prompt needs attention. New Kora interaction restarts its timer.
Active work, speech, approval/question prompts, recovery actions, grant editing,
and unacknowledged failures prevent presence auto-hide. Once these finish,
a fresh inactivity period starts. Listening/capture is not required for the
timer to run, and hiding presence does not stop listening or work.

The response window uses its own timer. **Always show** disables only response
auto-hide; it does not pin presence. Question/approval prompts and response
action links keep the response visible until resolved or dismissed.
Changing one timeout does not change the other. Previously saved response
timeout values are retained when upgrading.

### Presence appearance

In the **Presence** group under **Settings > Appearance** ([settings layout](../src/Kora/SettingsWindow.axaml)):

| Setting | Range | Default |
|---|---|---|
| Presence size | 240-600 px | 360 px |
| Dot size | 50-200% | 100% |
| Dot density | 25-200% (38-300 dots) | 100% (150 dots) |
| Movement speed | 25-200% | 100% |
| Speech sizing | On/Off | On |
| Speech scale amount | 0-200%; retained while sizing is off | 100% |

Speech scale 100% spans 90-112% of normal size; 200% spans 80-124%; zero
holds normal size. It follows actual output, not microphone input, and does
not change state, volume or playback policy. For movement, Ctrl-drag,
click-through and saved-position behavior, see [Presence](windows-and-tray.md#koras-presence).

### Response window

In the **Appearance** group under **Settings > Appearance** ([settings layout](../src/Kora/SettingsWindow.axaml)):

| Control | Default / behavior |
|---|---|
| Response visibility | Hide when idle; Always show retains the response until dismissed |
| Keep responses on top | Compact window only; also offers Never, Expanded window only and Always |
| Response timeout | 1-60 seconds, default 5; below visibility and disabled for Always show; independent of Presence timeout |

Position is saved on this device. Enter runs a typed command; Esc/Cancel task
stops eligible active work, while Dismiss hides only.
See [response window behavior](responses-and-calls.md#visual-response-window).

## Speech and audio

### Assistant display / PTT command-prefix name

- Default: **Kora**
- Length: 1 to 3 words and no more than 32 UTF-16 characters after whitespace
  trimming/collapse (the existing name rules, not session-name NFC rules)
- Allowed: letters, numbers, spaces, apostrophes, and hyphens

**Apply name** and **Reset name to Kora** use the same typed, audited atomic
workflow as [exact assistant settings commands](commands.md#assistant-display--ptt-command-prefix-setting).
The [same name parser](../src/Kora.Application/Configuration/AssistantNameCommand.cs) accepts **what is your name** (optional **?**), **call yourself &lt;name&gt;**, **change your name to &lt;name&gt;**, and **reset your name**.
Typed and current-name activated voice requests share Apply/reset; proposed spelling/case/content reach the existing validator unchanged. These change only the display/PTT command-prefix preference, not a production wake name or generic agent identity.
Discovery/get show schema 1, `assistant.name` (spoken: **assistant name**),
string type, bounds/default, device-local scope, effect/timing, process-local
revision and saved-versus-unsaved-default provenance. Reset affects this option
only; a missing file remains an unsaved domain default until a changed choice
is explicitly saved.

The name updates window titles, tray labels, command/help prefixes, visual
responses, spoken identity and voice preview. The next explicitly activated
PTT uses the new grammar, which also accepts Kora; any other previous prefix is
not an alias, including session
and artifact commands. A mutation retires capture and queued transcript/
completion generations and leaves listening held. Use **Enable listening**
explicitly before a new PTT; rename/reset never opens the microphone or clears
an existing run hold. Failed capture shutdown or persistence retains the prior
name and reports failure. A later grammar-start failure keeps the saved name
but capture unavailable; there is no old-grammar fallback.

Invalid/corrupt/unknown saved state is visible and disables prefix routing and
capture instead of silently using Kora. Native recovery and exact unprefixed
get/set/reset remain available. Repair storage access, explicitly set/reset or
refresh; an audit-completion failure after replacement requires inspection and
explicit recovery, not a reported successful mutation.
Protected/unknown call state rejects original voice-channel set/reset even
when later delivered through a button; initiate a new eligible local request.

This is presentation/routing, **not an authority identity or a qualified
production wake name**. Reset does not change session/task/grant/approval/
instance IDs or stored session names. The executable remains `Kora.exe`;
namespaces and application data paths remain fixed. No wake detector, custom
profile, learning/enrollment, assets, download or OS/global setting is added.

### Speech input profile

**Speech capture timing** supports `voice.maximum-capture` from **10-60 exact decimal seconds**, default **60**. Select that option and enter **40**, then **Review capture timing**; inspect old/new/default values and future-capture-only effect before **Confirm capture timing** or **Cancel capture timing**. **Review reset capture timing** proposes 60 while preserving speech-start and trailing-silence fields. Typed/already-activated `get voice.timing`, `set voice.maximum-capture to 40`, `reset voice.maximum-capture`, `confirm voice.timing` and `cancel voice.timing` share the audited writer/readback. The next eligible capture snapshots confirmed timing; in-flight captures and independent review/permission deadlines are unchanged. Legacy three-field preferences keep 60; malformed or unconfirmed storage refuses capture. This does not enable a profile or increase the hard 60-second envelope ([complete operation](voice-and-audio.md#speech-capture-timing)).

**Review speech input switch** displays the current saved/desired/effective tuple, proposed compatible Windows activated tuple and required local capabilities. **Confirm speech input switch** completes the joined switch; **Cancel speech input switch** leaves intent unchanged. No additional qualified local wake/ASR/resource profile is offered ([complete interaction](voice-and-audio.md#speech-input-profile-preference)).

**Local speech setup comparison** is separate from profile switching and the no-transcription microphone test. Review an inert phrase and microphone use, explicitly test exact offered installed profiles, inspect bounded memory-only results, or cancel and join cleanup. It leaves settings and listening unchanged. No production comparison profiles are offered yet; review reports unavailable without capture or downloads ([complete interaction and current limits](voice-and-audio.md#local-speech-setup-comparison)).

### Microphone

| Choice/control | Behavior |
|---|---|
| System | Follow the live Windows multimedia default |
| Exact endpoint | Pinned device-local override; a missing pin is not replaced by name |
| Choose microphone / Refresh | Bounded metadata only, including unavailable saved pins and Allowed/Blocked/Unknown Windows access |
| Save preference only | Save the exact highlighted endpoint; no capture |
| Enable listening (PTT readiness only) | Separate fresh-gated action over the saved endpoint, not the highlight |

The exact option is `speech.input-device`; reset selects System without
granting consent/permission or clearing a run hold.
See [input commands](commands.md#exact-input-device-preference) and
[microphone recovery](voice-and-audio.md#microphone-selection).
Windows access needs both Microphone access and desktop-app access; open
Windows microphone settings separately, then refresh.

### Voice consent and activation

| Control/state | Behavior |
|---|---|
| Allow listening on this device | Required before voice enablement; saved consent can arm PTT at ordinary startup without capture |
| Push to talk | Available in the response window when ready, not in Settings |
| Disable / Enable listening | Current-run release / explicit fresh-gated re-arm; disablement is not saved |
| Remove listening permission | Persist closed consent across restart |
| Normal authoritative unlock | Restore only prior enabled readiness after confirmed closure/fresh gates; never resume recording |
| Resume/reconnect, restored permission/device or intervening failure | Explicit Enable required; selection/refresh does not release the hold |

Settings configures consent and readiness only; it has no push-to-talk command
button. Status explains privacy, permission, call or manual holds.
See [consent and PTT workflow](voice-and-audio.md#voice-consent-and-explicit-push-to-talk)
for the full lifecycle and recovery rules.

### Speech provider

| Provider ID | Preparation |
|---|---|
| `windows-sapi` | Built-in Windows provider; installed SAPI voices, no download |
| `kokoro` | Optional local assets, about 219 MiB; separate reviewed download and exact size/SHA-256 validation |

**Speech voice** has one selector containing ready installed voices from all
providers. Each entry identifies its provider; choosing a voice selects that
provider automatically, without a separate provider selector.
**Speech downloads** never changes selection; completing
Download makes choices available immediately but does not select one.
**Remove downloaded model** removes Kokoro assets only.
See [provider workflow](voice-and-audio.md#speech-providers).

### Speech voice

Provider and voice are one atomic device-local choice:
the paired option IDs are `speech.provider` and `speech.voice`.

| Control | Behavior |
|---|---|
| Select `provider / ID` | Exact installed voice; explicitly selects that provider |
| No explicit voice | That provider's advertised compatible default; otherwise choose an exact voice |
| Reset speech voice | Selected provider's advertised default only |
| Preview / Stop | Explicit local identity phrase / cancel active speech |

Provider selection/reset remains available through the exact `speech.provider`
commands; the redundant provider selector and provider-reset button are not
shown in this card.
Reset never downloads or substitutes an unrelated voice. Invalid saved state
or missing assets disables speech with recovery, not a silent provider fallback.
Status reports desired/effective/default/saved/revision; stale/failed saves
need fresh inspection. See [exact speech commands](commands.md#inspect-or-change-an-installed-speech-choice)
and [voice workflow](voice-and-audio.md#speech-voice-selection).
Rate and volume are independent options.

### Kora playback volume

Under **Speech & audio**, select **Kora playback volume (0-100%)** then **Save
Kora volume only**. Highlighting is an unsaved draft. **Reset volume to 100%**
removes only the volume override; **Refresh volume preference only** reads
saved state without testing audio. Default **100** preserves original unscaled
output. **0** prevents synthesis/automatic playback and retains the complete
visual response, warnings and required prompts. Raising/resetting never replays
stopped or queued output.

Exact typed/ACTIVATED commands share these controls: `list volume settings`,
`get/status speech.playback-volume`, `set speech.playback-volume to 30`,
`reset speech.playback-volume`. Use canonical integers 0-100, without signs,
padding, fractions, `%` or leading zeros. The current assistant-name prefix
works. Results show saved/default/unavailable source, desired/effective percent,
bounds/default, revisions and recovery. Protected/unknown calls deny original
voice mutations; use a new eligible typed/Settings request.

Exact typed/current-name activated **speak louder** and **speak quieter** adjust the freshly admitted desired Kora volume by **up to 10 percentage points** ([domain step](../src/Kora.Core/Configuration/PlaybackVolume.cs#L21)).
A shorter final step explicitly reports the reached 0/100 boundary and old/new values (`adjustment.previousPercent` / `adjustment.currentPercent`, e.g. 95 to 100 or 5 to 0); already there reports unchanged with no write or success audit. Settings controls and aliases use the same [audited apply path](../src/Kora.Application/Configuration/PlaybackVolumeConfigurationService.cs#L86).

Only Kora-owned Windows speech instance gain and Kokoro PCM attenuation change.
No Windows/system/call volume, mute, microphone, consent, provider, output
endpoint, summary, name, approval or retention setting changes. Unknown adapter
capability, invalid saved data, failed atomic save/readback/audit or stale
admission is explicit visual unavailability, never a silent default. A write
may precede failed terminal evidence: inspect/repair saved state and explicitly
refresh. An atomic unconfirmed-write marker keeps ambiguous writes unavailable
across restart until explicit evidence inspection/repair; refresh cannot silently
clear it. No automatic retry, test playback or acoustic audibility claim.

#### Review an assistant Kora volume suggestion

An admitted local model can return exactly `set speech.playback-volume to 30`
(one canonical integer 0-100). The complete retained successful ASSISTANT answer
is inert data, never permission. Choose **Review setting suggestion...** on
that exact answer in expanded or compact Sessions. Review displays current
desired/effective percent, saved/default provenance, proposed percent, shared
device-local scope and zero-synthesis implications. Review writes nothing and
never synthesizes or replays the answer.

Choose **Confirm exact setting change** separately within 60 seconds, or
**Cancel setting review**. Typed/current-name activated routes are
**review volume suggestion**, **confirm volume change**, **cancel volume review**;
they use only the exact successful session-submission receipt, never a guessed
latest answer. Confirmation revalidates source, session, ownership, privacy,
original channel, call and settings before the existing audited volume writer.
Voice origin at any stage remains voice-restricted, even when confirmed in UI;
use genuinely new eligible input rather than laundering a protected-call review.

Cancellation, expiry, source/session/page/settings changes or closing invalidate
the review. Malformed, mixed, relative, reset, prefixed and commented answers
are not suggestions for this operation. Unavailable adapters remain unavailable.
Unconfirmed writes require explicit Settings/audit inspection, never automatic
retry or a rollback claim. No system/device/call volume or other preference is
changed. Zero blocks future synthesis; full visual output remains available.

### Spoken summary limits

Under **Speech & audio**, choose **Maximum sentences (1-3)** and **Maximum
words (1-80)**. Defaults are **3 sentences / 80 words**; either cap can be
lowered independently. **Reset sentence cap** restores 3 while preserving
words; **Reset word cap** restores 80 while preserving sentences.

The registry IDs are `speech.summary-sentences` and `speech.summary-words`;
spoken names are **speech summary sentences** and **speech summary words**.
Discovery/get/set/per-option reset use the same native/typed/activated-voice
workflow. For example, **set speech.summary-words to 40**.
Exact natural aliases also accept **show spoken summary limits**, **set spoken summary sentence limit to 2**, **set spoken summary word limit to 40**, **reset spoken summary sentence limit** and **reset spoken summary word limit**, optionally with the current assistant-name prefix ([parser](../src/Kora.Application/Configuration/SpeechCommand.cs)).

Activated voice requires the current assistant-name prefix; typed input may omit it. Natural values use canonical decimal digits, not signs, leading zeroes, fractions or word numerals ([dispatch](../src/Kora.Application/ViewModels/MainViewModel.cs), [parser](../src/Kora.Application/Configuration/SpeechCommand.cs)).

These are future admission budgets, not a request to speak, shorten or regenerate an answer. Pending questions/approvals remain unchanged and must be finished or cancelled first ([shared command path](../src/Kora.Application/ViewModels/MainViewModel.SpeechConfiguration.cs)).

Status distinguishes unsaved defaults from saved limits and reports revision
and recovery. The host checks original channel, live privacy/ownership and call
revision adjacent to audited atomic persistence. Protected calls reject
voice-originated changes, including reset. No provider, voice, output routing,
voice consent or call protection is changed.

Ordinary finalized speech is admitted only if the complete spoken text
(title, answer and retained warnings) fits **both** configured caps. The host
does not infer safe omissions from model prose: over-cap results get a truthful
**Speech withheld** status and forced full visual recovery, even in Audible
only mode. No truncation, success paraphrase, extra model call or queued retry
occurs. Full visual text/details remain unchanged. Exact proposal/approval
readback, required questions/options and voice previews are not ordinary
summaries; their existing exact/bounded/privacy rules still apply.
No arbitrary full-content reading command is added.

#### Review an assistant speech limit suggestion

In an exact Active conversation, ask for a limit for future ordinary speech,
for example, "Suggest a word limit of forty for future ordinary spoken responses."
An admitted local model may return exactly `set speech.summary-words to 40`
or `set speech.summary-sentences to 2`. This is inert answer data, not a write,
approval, tool invocation or a request to speak.

Choose **Review setting suggestion...** on that exact retained answer in
Sessions or the compact conversation. Review the complete **current** and
**proposed** sentence/word pair, saved/default provenance, unchanged companion,
shared device-local scope and next-ordinary-speech timing. Then separately choose
**Confirm exact setting change**, or **Cancel setting review**.
Only the two existing caps are admitted; provider, installed voice and other
settings are not suggestions for this operation.

An exact completed typed/activated-voice `session request` receipt can also be
reviewed with **review speech limit suggestion**, then separately confirmed with
**confirm speech limit change**, or discarded with **cancel speech limit review**.
Voice requires the current assistant-name prefix. No receipt means no guessed
latest answer. The review is displayed visually even when ordinary speech is
unavailable. A generic "yes", the original ask and model text cannot confirm it.

Reviews expire after 60 seconds and are invalidated by source, configuration,
selection, privacy, ownership or call changes. Voice provenance survives later
typed/native confirmation; protected calls cannot launder it into a native
write. Saved/effective readback uses the existing audited preference service.
An uncertain save is not rollback or success: inspect Settings/audit receipts
before a fresh review, with no automatic retry. Nothing truncates, regenerates,
speaks or replays the current answer. Unqualified model execution remains
unavailable; this workflow does not enable or install a provider.

Counting is deterministic Unicode text counting, not acoustic duration or
linguistic segmentation:

- A word is a run of Unicode letters/digits. Combining marks and ASCII
  apostrophe, right apostrophe, ASCII hyphen, U+2010 and U+2011 may join a run
  (including repeated joiners). Other punctuation/whitespace splits runs.
  Decimal dots, acronym dots, underscores, slashes and `@` split word runs.
  Emoji/symbols alone are not words; unspaced CJK text is one word run.
- A sentence is a segment containing a word, ended by `.`, `!`, `?`, `。`,
  `！`, `？` or `．`. Repeated terminators/closing quotes do not add empty
  sentences. A trailing word-bearing fragment counts as a sentence.
  Line breaks alone do not end sentences.
- ASCII dots between digits, single ASCII-letter initials and these case-insensitive
  abbreviations do not end sentences: `Mr.`, `Mrs.`, `Ms.`, `Dr.`, `Prof.`,
  `Sr.`, `Jr.`, `e.g.`, `i.e.`, `etc.`, `U.S.`, `U.K.`. Abbreviations must
  end at a non-letter/digit boundary. Other abbreviations and punctuation use
  the rules above; no dictionary/model guess is made.

Limits are a versioned atomic device-local preference independent of the
existing provider/voice file. Upgrades with no limit file use unsaved defaults
without rewriting legacy speech choices. Corrupt/unreadable/unknown formats
disable ordinary speech with visible recovery; they are not defaults.
Repair the local preference file and refresh. A per-option mutation cannot
silently default an unknown companion cap. Mandatory readback and visual output
remain governed by their existing rules. Changes retire pending speech before
UI dispatch; reset or call clearance never replays retired output.

Push-to-talk stops current speech before opening command capture.
Use the existing native speech controls or the [exact stop command](commands.md#stop-speech-playback); Stop speaking is not a tray entry.

### Audio output

**Refresh output metadata only**, select an exact endpoint, then **Save output
preference only**. **Reset output to System** removes only Kora's override.
System follows the live Windows multimedia default; a saved pin remains pinned.
Draft/highlight changes nothing.

Status shows desired/saved/default/effective/unavailable route, mute and recovery.
Discovery has a five-second deadline; stale/foreign choices require fresh reads.
Changing/resetting retires speech but never plays a trial, replays output,
changes global defaults/volume/mute, opens capture or grants consent.
Missing/muted/failed output retains full visual recovery.
See [output workflow](voice-and-audio.md#audio-output-selection) and
[exact output commands](commands.md#inspect-or-change-an-exact-output-choice).

### Refresh devices and readiness

Re-enumerates microphones, voices, speakers, Windows defaults, mute state, and
dependency readiness. Refresh does not enable listening.

## Optional speech-input data

**Speech & audio → Optional speech-input components** manages only exact
host-catalogued optional model data. The existing **Hands-free CPU assets**
offer supports preparation and removal, not qualified listening. Preparing it
does not make it a selectable speech-input profile
([catalogue](../src/Kora.Windows/Audio/HandsFreeSetupCatalogue.cs),
[Settings panel](../src/Kora/SettingsView.SpeechComponents.cs)).

**Inspect** reports installed bytes, integrity,
compatibility, qualification and ownership separately. **Prepare / retry**,
**Verify** and **Remove** require a fresh complete review of the exact model,
sources, licence, download/storage/resource costs and operation before approval.
Verification of already-present data is local-only. Cancellation, stale review,
integrity failure or an uncertain write requires inspection and a new explicit
review; existing foreign/shared assets are never overwritten or removed
([shared service](../src/Kora.Application/Dependencies/SpeechComponentSetupService.cs),
[atomic storage](../src/Kora.Windows/Dependencies/WindowsSpeechComponentStore.cs)).

Unreadable data is **Unknown**, not missing or unverified false. Runtime
compatibility and existing functional evidence have separate explicit states
and reasons; **Inspect** does not run inference, audio, downloads or functional
probes. A busy component, unknown ownership, unavailable runtime and
shared/user-owned assets produce distinct mutation denials, not successful
no-op preparation ([observation](../src/Kora.Core/Dependencies/SpeechComponentReadiness.cs),
[mutation admission](../src/Kora.Core/Dependencies/SpeechComponentMutationAdmission.cs)).

Preparation does not select a runtime, open the microphone, enroll a verifier,
enable learning or change reasoning/output settings. Removal affects only the
exact managed model data after exclusive quiescence; saved selections, personal
profiles, calibration and secrets are outside this operation. Burn uses the
same lifecycle with individually unchecked choices; skipping optional work
keeps a valid Kora-only installation ([installer](../installer/README.md#optional-local-speech-component-lifecycle)).

For **Remove**, choose that one exact offer and read the complete native review,
including actual remaining file names/bytes/digests, managed ownership, model/source
identity, current asset consumers, saved/desired/effective input and resource impact.
Read the independent privacy/consent exclusions, then select **Confirm exact model-data
removal** or **Decline**. Inspection/preparation alone never confirms deletion.
Unknown/foreign inventory cannot be confirmed
([review](../src/Kora.Application/Dependencies/SpeechComponentSetupPlan.cs)).

Kora excludes new asset consumers, retires only its owned work using these bytes
and waits for actual joins before deleting the exact inventoried files.
Changes to consumers, native identity, selection, private/owner/call state or the
reviewed files invalidate confirmation. Typed or spoken profile switching is not
destructive removal consent; this operation requires the live native Settings host
([admission](../src/Kora.Application/ViewModels/MainViewModel.SpeechComponents.cs),
[runtime](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs)).

Failure/cancellation leaves affected assets **Unavailable** and, while disclosure
remains permitted, shows the exact observed remainder. Inspect again and explicitly
review a new removal; Kora does not claim rollback, discarded bytes or physical disk
release, automatically retry/download, or silently select Windows/another model.
Enablement/acquisition stay separate. This does not delete biometric/learning data,
history or user originals, or uninstall Kora/native code, Windows, .NET, VC++ or shared
runtimes ([bounded storage](../src/Kora.Windows/Dependencies/WindowsSpeechComponentStore.cs)).

## Responses

### Detailed result offers

**Responses > Detailed result offers** reviews one device-local choice: **Offer** keeps existing passive cues; **Link only** suppresses those cues; **Open automatically** opts into future nonactivating foreground expansion. All modes retain manual Details ([controls](../src/Kora/SettingsWindow.axaml), [shared owner](../src/Kora.Application/Configuration/DetailPresentationConfigurationService.cs)).

Choose **Review Offer**, **Review Link only**, or **Review Open automatically**, read the exact review, then separately **Confirm detail presentation change** or **Cancel detail presentation change**. **Inspect** and **Review reset to Offer** remain available; reset also requires confirmation. Closing/reopening Settings retires its review ([interaction](../src/Kora.Application/ViewModels/MainViewModel.DetailPresentation.cs)).

Automatic expansion requires a newly finalized detailed result from an originally admitted foreground request, with the same active, visible primary conversation, preference revision, selection, reader and input epochs. Its single-use intent expires after two minutes. It never activates a window, focuses a reader, replaces retained reading or overwrites unsent input ([intent](../src/Kora.Application/Presentation/AutomaticDetailIntent.cs), [native consumer](../src/Kora/ResponseWindowController.AutomaticDetails.cs)).

Only the existing admitted native-text-v1 CommonMark subset opens automatically. Unqualified richer profiles, unsupported sources, queued/background completions, changed input, explicit reading, privacy loss and unknown native state leave manual access. No provider/renderer is enabled and no model turn, listening, question, clipboard disclosure or activity renewal is added ([publication](../src/Kora/DetailWindowController.cs), [session producer](../src/Kora/SessionsViewModel.AutomaticDetails.cs)).

The controls are unavailable while readiness work or an input decision owns
the host. When that work completes under unchanged admission, an already-open
Settings window refreshes their availability; reopening is not required.

Exact typed commands are listed in [the command reference](commands.md#detail-presentation-preference); voice requires the current assistant name and existing microphone/privacy/call eligibility. Protected calls reject voice-originated setting changes. One-off **Not now** or opening Details changes no preference. Restoring Offer never replays old offers or speech; already published response text is not rewritten ([workflow](../src/Kora.Application/Configuration/DetailPresentationConfigurationService.cs), [consumer](../src/Kora.Application/ViewModels/MainViewModel.CurrentResponse.cs)).

Malformed or unconfirmed saved state holds proactive presentation with explicit recovery status; it does not hide manual access or reinterpret corrupt data as Offer. Spoken Offer questions remain unavailable. This preference does not qualify a model, microphone or provider ([persistence](../src/Kora.Application/Configuration/LocalDetailPresentationPreferences.cs), [scope](../Design/Information_Display.md#implemented-opt-in-nonactivating-foreground-expansion)).

### Future final-answer Markdown Details

In **Responses > Future final-answer Markdown Details**, choose **Review Source** or **Review Rendered**, read the saved/default-to-proposed review, then separately **Save Markdown display change** or **Cancel Markdown display change**. The cog menu offers **Inspect** and **Review reset to Rendered**; reset also requires Save. Reviews expire after 60 seconds; original channel, call, privacy and owner checks still apply. Closing Settings retires its native review ([shared controls](../src/Kora.Application/ViewModels/MainViewModel.MarkdownDisplay.cs)).

**Rendered** is the default when the legacy preference file is missing. A saved choice is device-local and applies only to NEW already-admitted final-answer and retained-assistant Markdown Details in either the separate window or primary conversation reader. Saving does not open any result, change an active viewer, or reset Find. Reopening the same already-open exact viewer preserves its explicit Source/Rendered and continuous-reading choices ([native admission](../src/Kora/DetailWindowController.cs)).

The atomic store retains an unconfirmed-write hold until required audit and exact readback complete. Malformed, pending, externally changed or unavailable saved evidence blocks applying the default to a new eligible viewer with a distinct error; it never becomes implicit Rendered. A preference failure preserves an older admitted reader, retained page and unsent input only while their original source/privacy admission remains valid; actual withdrawal still retires them. Inspect state and audit before explicit recovery; no automatic retry or rewrite is claimed ([persistence](../src/Kora.Application/Configuration/LocalMarkdownDisplayPreferences.cs)).

This bounded preference does **not** affect embedded help, original USER/history/context readers, raw file previews, plain text, HTML, Mermaid or browser renderers. It confers no source disclosure, consent, export/clipboard/link authority or renderer/provider qualification. Existing truthful renderer source fallback and source/privacy gates remain authoritative. [Exact typed and activated commands](commands.md#future-final-answer-markdown-display-default) use the same reviewed writer, not model-generated setting instructions.

### Device default

Persistent `Hybrid` (**Text and speech**), `VoiceOnly` (**Speech only**)
or `VisualOnly` (**Text only**), default `Hybrid`. Choose **Refresh response
mode**, select a presented mode and **Save default response mode**.
**Reset to text and speech** saves only this default; it does not clear
queue/task overrides or change call/mute fallback, speech, microphone or consent.
Settings shows saved/default/unavailable status and the current response mode.
The [exact commands](commands.md#inspect-or-change-the-device-default-response-mode)
also report revisions and desired/effective values and
use the same admitted audited atomic save/readback workflow.
The exact phrases **use visual responses**, **use spoken responses** and **use spoken and visual responses** save VisualOnly, VoiceOnly and Hybrid respectively through that same service.
**check response mode** inspects the same status without writing ([parser](../src/Kora.Application/Configuration/ResponseModeCommand.cs), [native/typed/activated parity tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.NaturalResponseMode.cs)).
These are future-response preferences, not immediate speech, replay, capture, speaker identification or output-device/provider/global-volume controls. VoiceOnly cannot override call/privacy suppression or speech caps. Ambiguous **be quiet** remains stop speech, not a saved mode change.
Stale choices and failed storage/evidence require a fresh inspection; corrupt
saved state is unavailable, never silently Hybrid. Save/reset never plays or
replays speech or opens capture. Required full visual response/preview remains
available in VoiceOnly, including interrupted output, warnings and approvals.
Unconfirmed write evidence survives restart; inspect saved state/audit receipts
and explicitly repair it before refreshing. Inspection never silently clears
an unconfirmed marker or reports success after failed apply evidence.

### Current queue

Process-local presentation override, not durable queue authority.
Choose **Use default** to remove it. See [output precedence](responses-and-calls.md#output-precedence).

### Current task

Process-local presentation override, not task execution/configuration authority.
Choose **Use default** to remove it. See [output precedence](responses-and-calls.md#output-precedence).

### Muted speaker fallback

Default: **on**. This independently stored legacy preference is retained for
compatibility; it cannot suppress mandatory complete visual recovery when the
effective output is missing, software-muted, zero-volume, unavailable or failed.
The configured response mode is unchanged. A fresh eligible route can restore
normal voice-only presentation; no recovery or setting change replays speech.
Pending questions and approvals retain their exact visual preview.

### Effective output

Read-only explanation of the currently resolved mode and any forced visual
fallback.

## Calls

### Optional communications audio observations

**Inspect observations** shows the selected source, support, automatic policy evidence, observed UTC time, health and the five-second freshness limit.
The [bounded Windows profile](../Design/Call_Aware_Speech.md#bounded-windows-communications-activity-observations---2026-10-26) is implemented but **not qualified or enabled** in production.
**Use Windows communications audio** is disabled, and an exact typed enable request is denied without saving or opening a native subscription.

The device-local `calls.activity-source` defaults to **None**.
A saved enabled source that becomes unavailable remains **Unknown** and suppresses speech; it is not silently disabled.
Explicit **Disable automatic observations** resets this source only and waits for owned observation release.
Manual call mode, grants, listening consent and spoken-approval settings remain unchanged ([shared host control](../src/Kora.Application/Configuration/CommunicationActivityConfigurationService.cs)).

Communications audio is at most **Suspected**, not proof of Teams or an actual call.
Startup, ambiguous/multiple streams, stale health and device/session loss remain Unknown.
Clear requires the witnessed single-stream transition described by the profile; no audio, transcript, account or network access is requested.
Protected original voice requests cannot change the source, even through a later Settings click; initiate a fresh native/typed request ([origin rules](../Design/Call_Aware_Speech.md#in-call-settings-origin-gate)).

### Call detection

Read-only status keeps manual state and automatic evidence separate. Automatic
detection remains unavailable in this build; no Teams/account/network detector
is implemented.

### Manual call mode

**I'm in a call** enables protection for this run.
**Clear manual call mode** / **Reset call mode** clear only this layer,
never enabled automatic Active/Suspected/Unknown evidence.
**Refresh call status** shows the last known status. Manual state is not saved.

Original channel, current host/session/call revisions and required audited
intent remain mandatory. Stale/failed changes retain conservative protection.
Off/reset never replays speech or opens capture.
See [manual call workflow](responses-and-calls.md#manual-call-mode-and-call-settings)
and [exact commands](commands.md#exact-current-run-manual-call-control).

### In-call feedback override

**Refresh call feedback**, choose **Speech only / Text only / Text and speech /
Use normal response settings**, then **Save call response mode**.
**Reset to on-screen responses** removes this
override; UI is the confirmed missing/default choice. Highlighting is a draft.

Applied only to manual/observed Active or enabled Suspected, ahead of ordinary
output preferences. Inherit restores ordinary selection; Unknown/invalid
evidence still withholds speech. Voice/Both never bypass call suppression,
privacy/lock/capture, mute/zero or mandatory visual previews.

Status shows saved/default/unavailable, desired/effective/applied mode,
revisions and recovery. Protected original-voice writes refuse even after
a later UI click; start a fresh UI request. Changes retire output without replay.
Corrupt/unconfirmed state remains held across restart until explicit repair/
inspection; Refresh cannot clear the marker.
See [output precedence](responses-and-calls.md#output-precedence) and
[exact feedback commands](commands.md#in-call-feedback-override).

### Call speech suppression (independent of feedback)

Default: on. Manual Active and enabled Active/Suspected suppress all automatic
speech, including previews/readbacks, with complete visual output. Unknown/invalid
enabled evidence always withholds speech. Existing saved
choices are retained. New disabling is unavailable pending complete exact
trusted review; enabling protection is supported.
The separate UI feedback default still selects visual output if an existing
saved suppression preference is Off. Choose feedback explicitly; it never
silently edits this suppression preference.

### Voice activation during calls

Default: on. Turning it off closes capture when a call is detected and blocks
re-enabling until protection clears. Clearance never automatically reopens
capture. Re-enabling uses the [exact native review](responses-and-calls.md#restore-call-time-voice-activation) or separately confirmed [voice route](responses-and-calls.md#reviewed-call-settings-voice-commands), retaining native enable preconditions.

During protection, ordinary voice/in-call preference mutations remain rejected,
including manual clear/reset and output options masked by the override. The D9
reviewed voice route cannot bootstrap its own disabled call permission, bypass
speech policy or relabel voice as native input ([call-settings admission](../src/Kora.Application/ViewModels/MainViewModel.InCallFeedback.cs)). Stop speech, disable listening, cancel and read-only status
remain usable. Protected calls preserve applicable grants and session action
levels. **Allow spoken approvals during calls** defaults Off and requires
fresh exact review and explicit downgrade confirmation before enabling; voice
uses complete spoken readback and always requires separate confirmation ([voice route](responses-and-calls.md#reviewed-call-settings-voice-commands)).
The adjacent **Allow spoken Always approvals during calls** option is separately
Off by default and has its own native review/confirm/cancel controls. Both options
must be On for a spoken Always on an eligible card. Saving this flag changes
neither listening nor the ordinary spoken-approvals flag; closing/reopening
Settings requires a fresh review
([setting owner](../src/Kora.Application/Interaction/SessionPermission/MainViewModel.SpokenAlwaysApprovals.cs),
[scope policy](../src/Kora.Core/Authorization/HostAuthorizationPolicy.cs)).
The same flags gate governed Submit metadata consent and MCP tool-result
continuation. Metadata readback names the subject session; selected-provider MCP
readback names the destination provider and complete result. Continuation stays
Once-only even when spoken Always is enabled
([voice consent](session-permission-levels.md#spoken-approvals-during-calls)).
Call-wide temporary overrides remain unavailable. A separate [exact current-response speak-once review](responses-and-calls.md#speak-one-current-response-during-call-protection) changes no preference or general protection. This is bounded behavior, not
full call/provider/native/audio acceptance.

Use [session permission controls](session-permission-levels.md) to review and
confirm Review all / Model review / Approve all for one exact Active session.
An unqualified Model reviewer requires your approval; it selects no fallback.

## Readiness

Shows each dependency as Ready, Unavailable, or needing attention, with an
explanation. Status labels use readable text such as **Needs configuration**.
**Refresh readiness** repeats device and dependency discovery without opening
the microphone.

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
