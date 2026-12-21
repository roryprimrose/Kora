# Appearance, speech and call settings

These settings are part of [All settings](settings.md). Opening a page or editing a field does not itself approve a download, an action or sending information to an AI service.

## Speech-to-text provider

In **Speech & audio > Input**, **Speech-to-text provider** chooses what turns
your speech into text. **Windows speech recognition** is the default and the
only available choice. This does not change **Listen for "Kora"** or grant
microphone permission.

**On-device transcription (unavailable)** cannot be selected in this build
because it has no supported engine or model. Choose Windows speech recognition
or type instead. There is nothing to install from this setting. Kora never
switches providers automatically or sends failed audio through another provider.

## Local speech text

Speech text is **Off** by default. In response settings select **Inspect speech
text**, choose **CurrentUtterance**, then **Save speech text only**. Reset saves
**Off**. The native caption shows selectable exact approved text only during
matching actual response playback, not while synthesis is pending or speech is
suppressed. It does not steal focus when shown.

Exact typed or current-name activated commands are `list speech text settings`,
`get settings.responses.presentation.speech-text`, `status settings.responses.presentation.speech-text`,
`set settings.responses.presentation.speech-text to Off`, `set settings.responses.presentation.speech-text to CurrentUtterance`,
`set settings.responses.presentation.speech-text to CurrentSentence`,
and `reset settings.responses.presentation.speech-text`. These only inspect/save the device-local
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

In Settings, **Caption position**, **Keep captions after speech** and
**Caption word emphasis** are separate rows. Change each value inline; its cog
resets only that row. **Keep captions after speech** is a slider from **0-30
seconds**; release the pointer or arrow key to save. **Caption screen** has its
own row and returns to the main screen until restart. These choices do not
enable captions:

- `settings.responses.presentation.speech-text-placement` - Choices / bounds: `BottomRight`, `BottomLeft`, `TopRight`, `TopLeft` on the chosen working area, 24-DIP margin. Default and reset: `BottomRight`; primary display unless explicitly selected this run
- `settings.responses.presentation.speech-text-dismissal-delay` - Choices / bounds: Canonical integer seconds, 0-30. Default and reset: 5
- `settings.responses.presentation.speech-text-word-emphasis` - Choices / bounds: `true` / `false`; requires qualified source alignment. Default and reset: `false`
- `settings.responses.presentation.speech-text-pin` - Choices / bounds: `true` / `false`, current observed caption only; run-only. Default and reset: `false`

Each has exact `get/status <id>`, `set <id> to <value>` and `reset <id>`.
`list speech text settings` discovers the persisted options; exact pin status
shows its run-only scope. Invalid saved options are rejected, not defaulted.

For optional emphasis change **Caption word emphasis**. The status shows the actual saved/effective preference. Typed or current-name activated input can use `set settings.responses.presentation.speech-text-word-emphasis to true`; reset saves `false` without changing caption mode, position or delay ([shared controls](../src/Kora.Application/ViewModels/MainViewModel.SpeechText.cs)). Pin is a run-only caption command, not a Settings row ID.

**Word emphasis is unavailable in this build:** no exact Windows voice/rate/output profile is qualified. A saved `true` is a request, not a claim that highlighting is active. Unavailable word alignment leaves ordinary sentence/utterance text unchanged; it never estimates timings or starts new speech ([alignment gate](../src/Kora.Windows/Audio/WindowsTextToSpeechService.SentenceAlignment.cs)).

When qualified evidence is available, only the exact engine source range already reached by the output device is underlined. Emphasis never replaces your keyboard/pointer selection or the text you copy; retained **PREVIOUS SPEECH** has no active word ([native surface](../src/Kora/SpeechCaptionWindow.axaml.cs), [source consumer](../src/Kora.Application/Voice/SpeechCaption.cs)).

Sentence alignment has a [native callback implementation](../src/Kora.Windows/Audio/WindowsTextToSpeechService.SentenceAlignment.cs), but no qualified production Windows profile. Kokoro and legacy providers do not attest alignment; there is no timing, utterance or rewritten-text fallback.
Recover ordinary utterance captions by explicitly selecting **Show spoken words** for future playback; changing modes never replays retired text ([shared consumer](../src/Kora.Application/ViewModels/MainViewModel.SpeechText.cs)).
Broad natural caption commands and rich browser/HTML/
diagram rendering remain unimplemented.

**Caption screen — until Kora restarts** is available in **Settings > Responses** and the caption. Choose a connected screen and it applies straight away; the section's top-right cog offers **Use main screen** to reset to the current main screen.
Labels show ordinal, primary designation and safe working-area geometry; they are not durable display identities. No monitor choice is saved; restart returns to primary.

Choosing while speech text is Off applies only to the next eligible caption; it does not enable captions or speak/capture. Choosing while eligible text is visible moves only that observed caption, keeping its original completion deadline and pin. The saved corner remains relative to the chosen display's current working area/DPI; tiny areas clip rather than spill.

Display changes expire old choices. If the explicit display disappears or is unknown, the caption immediately hides and retires, even when pinned; it does not move private text to another monitor.
Inspect the display status, then explicitly select a current display or **Use main screen** when the owning unlocked/private/call gates allow it. Retired text never returns. This recovery does not repair caption preferences, clear privacy/ownership/call holds, or replace required response/question/recovery panels.

## Windows-native speech rate

In **Settings > Speech & audio**, drag the **Windows voice speed** slider or use
the arrow keys; the speed is saved when you let go, and only if it changed. The
cog offers **Refresh** and **Reset voice speed to normal (0)**. The independent `settings.speech-audio.output.windows-rate` accepts canonical integer
**-10 through 10**, default/reset **0**. These are native Windows engine units,
not percent, a multiplier or universal words per minute. See the
[Microsoft API](https://learn.microsoft.com/en-us/dotnet/api/system.speech.synthesis.speechsynthesizer.rate?view=net-10.0-pp).

Discovery/status explicitly qualifies provider support. Save/reset requires
the installed available **Windows** provider and qualified Kora-owned adapter.
**Kokoro is unsupported and unchanged**; a saved Windows rate is retained but
never reported as a Kokoro speed effect. Unknown state stays unavailable.
[Exact typed/current-name ACTIVATED commands](commands-settings-tasks.md#inspect-or-change-windows-native-speech-rate)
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

## Appearance

The tab groups **Appearance** controls first (theme, reader text scale, reduced motion and response-window behavior), followed by **Presence** controls (visibility, timeout and animation). Each field has a cog actions button at the top right of its card, inside the card padding. Clicking it opens **Reset setting**, affecting only that field ([settings layout](../src/Kora/SettingsWindow.axaml)).

The existing controls and exact typed/activated-voice commands share one
host-owned, typed appearance service. No model or network is needed. Enter
**list appearance settings** to inspect the fourteen admitted options, units,
defaults, bounds, scope and application timing ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs)).

- `settings.appearance.theme-and-reading.theme` - Default: `system`. Values / units: `system`, `light`, `dark`
- `settings.appearance.presence.show` - Default: `true`. Values / units: `true`, `false`
- `settings.appearance.presence.presence-timeout` - Default: `10`. Values / units: 1-60 seconds
- `settings.appearance.response-window.response-timeout` - Default: `5`. Values / units: 1-60 seconds
- `settings.appearance.presence.presence-size` - Default: `360`. Values / units: 240-600 pixels
- `settings.appearance.presence.dot-size` - Default: `100`. Values / units: 50-200 percent
- `settings.appearance.presence.dot-density` - Default: `100`. Values / units: 25-200 percent
- `settings.appearance.presence.movement-speed` - Default: `100`. Values / units: 25-200 percent
- `settings.appearance.presence.speech-scaling` - Default: `true`. Values / units: `true`, `false` (visual sizing only)
- `settings.appearance.presence.speech-scale-amount` - Default: `100`. Values / units: 0-200 percent
- `settings.appearance.theme-and-reading.reader-text-scale` - Default: `100`. Values / units: 75-200 integer percent; native source/detail and complete serialized Evidence bodies only ([domain](../src/Kora.Core/Configuration/ReaderTextScaleSettings.cs))
- `settings.appearance.presence.native-presence-renderer` - Default: `false`. Values / units: `false` = Avalonia; `true` = Native (experimental); an environment startup default applies only without a saved choice
- `settings.appearance.theme-and-reading.reduced-motion` - Default: `false`. Values / units: `true` freezes presence particles; `false` follows Windows, never overrides Windows reduced motion ([precedence](../src/Kora.Core/Configuration/ReducedMotionSettings.cs))
- `settings.appearance.response-window.conversation-on-right` - Default: `false`. Values / units: `false` = conversation left of reviews and contents in the Workbench; `true` = conversation on the right (**Conversation side** in Settings)

Use **get settings.appearance.theme-and-reading.theme**, **set settings.appearance.theme-and-reading.theme to dark**, or
**reset settings.appearance.theme-and-reading.theme**; substitute another listed ID and its typed value.
Voice input uses the currently configured assistant name, for example
**"Kora, set settings.appearance.presence.presence-timeout to 15"**.
The listed spoken names replace dots and hyphens with spaces:
**"Kora, set appearance theme to dark"** or
**"Kora, set appearance presence timeout to 15"**.
Integer values are numeric
and use the listed units; relative changes, number words and appended units
are not interpreted. Ambiguous, unknown and out-of-range appearance commands
show clarification instead of reaching a model or silently clamping.

The **Show presence** control and `settings.appearance.presence.show` setting make
the animated presence optional. It is displayed by default. Turning it off
keeps the presence hidden across restarts while response, settings, approval
and other interactive surfaces remain available.

**Response-window visibility and topmost**

The native **Response visibility** and **Keep responses on top** lists share their audited setters with the [exact typed/current-name activated commands](commands-settings-tasks.md#inspect-or-change-koras-response-window-visibility-preferences).
Choose **Always show** or **Hide when idle** (default); the seconds field sits below this list and is disabled for **Always show** ([controls](../src/Kora/SettingsView.axaml)).
They remain separate from the appearance registry, output response mode, speech captions and content retention ([native setters](../src/Kora.Application/ViewModels/MainViewModel.cs), [command workflow](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs)).

- `settings.appearance.response-window.always-show` - Default: `false`. Exact natural on / off: `keep responses visible` / `allow responses to hide`
- `settings.appearance.response-window.topmost` - Default: `CompactOnly`. Exact natural on / off: `keep response window on top` / `stop keeping response window on top`
- `settings.appearance.response-window.escape-hides` - Default: `Never`. Values: `Never`, `ChatWindow`, `Workbench`, `Both`.

**Keep responses on top** offers **Never**, **Chat window only** (default), **Workbench only** and **Always** ([policy](../src/Kora.Core/Configuration/ResponseWindowSettings.cs)).

**Escape hides Kora** offers **Never** (default), **Chat window**, **Workbench**
and **Both**. It only hides Kora when no control handles Escape; an open
dropdown or menu closes first. Hiding preserves work and unsent session text.
Use `set settings.appearance.response-window.escape-hides to never/chat-window/workbench/both`,
or the spoken target `escape hides kora`, with `get`, `status`, `set` or `reset`.
The inline dropdown has the same **Reset setting** and **Copy Setting ID** cog
as the other response-window preferences.
Existing saved on/off preferences retain **Always**/**Never** respectively; changing window mode immediately reapplies the chosen policy ([persistence](../src/Kora.Application/Configuration/LocalAppearancePreferences.cs), [window mode](../src/Kora/ResponseWindow.Sessions.cs)).

Use `get/status <exact ID>` or `reset <exact ID>`. Visibility accepts `set settings.appearance.response-window.always-show to true/false`; topmost accepts `set settings.appearance.response-window.topmost to never/compact/expanded/always`, retaining true/false as Always/Never aliases.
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
The **Reduced motion** checkbox, **use reduced motion** command or **set settings.appearance.theme-and-reading.reduced-motion to true** freezes particle movement immediately after confirmed save in both modes. **Follow system motion**, false or reset returns to Windows behavior; Windows reduced motion still wins. Speech sizing and brief colour/visibility transitions remain independent, and hidden or ineligible surfaces do not keep animating ([binding](../src/Kora/Controls/PresenceMotionBinding.cs), [particle consumer](../src/Kora/Controls/PresenceControl.cs)).

The preference reloads on restart. A model's exact reduced-motion suggestion still needs separate native review and confirmation. **Undo the last settings change** supports typed and current-name voice review/confirmation; Settings has no undo buttons with the [exact readback safeguards](settings.md#undo-the-last-registered-settings-change). Failed writes remain unconfirmed, without rollback promises ([undo](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

The saved renderer choice overrides `KORA_PRESENCE_RENDERER` on later startups.
With no saved choice, unset/`avalonia` uses Avalonia and `native` opts into the
native startup default. Invalid environment values are errors.
`set settings.appearance.presence.native-presence-renderer to true/false` uses the same audited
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

**Reading text size** shows a slider and its percentage, from **75% to 200%**. Release the pointer or arrow key to apply the whole-number percentage; its **Reset setting** action restores 100 ([editor](../src/Kora/SettingsView.axaml)).

Sliders with large ranges show fewer graduation marks to keep them readable.
You can still choose every whole-number value between those marks.
Exact commands include `get/status settings.appearance.theme-and-reading.reader-text-scale`, `set settings.appearance.theme-and-reading.reader-text-scale to 75` (or 100/200), and `reset settings.appearance.theme-and-reading.reader-text-scale` ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs), [ID parser](../src/Kora.Application/Configuration/AppearanceCommand.cs)).

Natural exact aliases add `use dark mode`, `use light mode`, `use system theme`, `get/status reader text scale`, `reset reader text scale`, and `set reader text scale to <integer> percent`.
Voice requires the current configured assistant-name prefix ([grammar](../src/Kora.Application/Configuration/NaturalAppearanceCommand.cs), [command reference](commands-settings-tasks.md#natural-exact-app-theme-and-native-reader-text-scale)).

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

Both use sliders with the number of seconds beside them. Drag or use the arrow
keys in one-second steps; release the pointer or key to save. **Always show**
disables the response timeout slider without changing its saved value.

Presence hides automatically and without asking when it is idle or listening
and no prompt needs attention. New Kora interaction restarts its timer.
Active work, speech, approval/question prompts, recovery actions, grant editing,
and unacknowledged failures prevent presence auto-hide. Once these finish,
a fresh inactivity period starts. Listening/capture is not required for the
timer to run, and hiding presence does not stop listening or work.

The response window uses its own timer. **Always show** prevents response
auto-hide; it does not pin presence. In Debug builds it also shows Chat at
normal startup unless another startup view is selected or privacy, calls or
output settings prevent it. You can still hide Chat. Question/approval prompts and response
action links keep the response visible until resolved or dismissed.
Changing one timeout does not change the other. Previously saved response
timeout values are retained when upgrading.

### Presence appearance

In the **Presence** group under **Settings > Appearance** ([settings layout](../src/Kora/SettingsWindow.axaml)):

- Presence size - Range: 240-600 px. Default: 360 px
- Dot size - Range: 50-200%. Default: 100%
- Dot density - Range: 25-200% (38-300 dots). Default: 100% (150 dots)
- Movement speed - Range: 25-200%. Default: 100%
- Speech sizing - Range: On/Off. Default: On
- Speech scale amount - Range: 0-200%; retained while sizing is off. Default: 100%

Speech scale 100% spans 90-112% of normal size; 200% spans 80-124%; zero
holds normal size. It follows actual output, not microphone input, and does
not change state, volume or playback policy. For movement, Ctrl-drag,
click-through and saved-position behavior, see [Presence](windows-and-tray.md#koras-presence).

### Response window

In the **Appearance** group under **Settings > Appearance** ([settings layout](../src/Kora/SettingsWindow.axaml)):

- Response visibility - Hide when idle; Always show retains the response until dismissed
- Keep responses on top - Chat window only; also offers Never, Workbench only and Always
- Escape hides Kora - Never; also offers Chat window, Workbench and Both
- Response timeout - 1-60 seconds, default 5; below visibility and disabled for Always show; independent of Presence timeout

Position is saved on this device. Enter runs a typed command; Esc/Cancel task
stops eligible active work, while Dismiss hides only.
See [response window behavior](responses-and-calls.md#visual-response-window).

## Speech and audio

### Assistant display / PTT command-prefix name

- Default: **Kora**
- Length: 1 to 3 words and no more than 32 UTF-16 characters after whitespace
  trimming/collapse (the existing name rules, not session-name NFC rules)
- Allowed: letters, numbers, spaces, apostrophes, and hyphens

Entering a name (it applies when you press Enter or leave the box) and **Reset name to Kora** use the same typed, audited atomic
workflow as [exact assistant settings commands](commands-records-and-devices.md#assistant-display--ptt-command-prefix-setting).
The [same name parser](../src/Kora.Application/Configuration/AssistantNameCommand.cs) accepts **what is your name** (optional **?**), **call yourself `<name>`**, **change your name to `<name>`**, and **reset your name**.
Typed and current-name activated voice requests share Apply/reset; proposed spelling/case/content reach the existing validator unchanged. These change only the display/PTT command-prefix preference, not a production wake name or generic agent identity.
Discovery/get show schema 1, `settings.speech-audio.input.name` (spoken: **assistant name**),
string type, bounds/default, device-local scope, effect/timing, process-local
revision and saved-versus-unsaved-default provenance. Reset affects this option
only; a missing file remains an unsaved domain default until a changed choice
is explicitly saved.

The name updates window titles, tray labels, command/help prefixes, visual
responses, spoken identity and voice preview. The next explicitly activated
PTT uses the new grammar, which also accepts Kora; any other previous prefix is
not an alias, including session
and artifact commands. A mutation retires capture and queued transcript/
completion generations. Review the displayed voice recovery before resuming
automatic listening; explicit push-to-talk uses the freshly checked grammar
and does not turn wake mode on or clear an existing run hold.
Failed capture shutdown or persistence retains the prior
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

**Speech capture timing** supports `settings.speech-audio.input.maximum-capture` from **10-60 exact decimal seconds**, default **60**. Enter **40** in **Longest speech**; it applies when you press Enter or leave the field and affects future captures only. Each timing row's **Reset setting** action restores only that row's default and preserves the other timings. Typed/already-activated `get voice.timing`, `set settings.speech-audio.input.maximum-capture to 40`, `reset settings.speech-audio.input.maximum-capture`, `confirm voice.timing` and `cancel voice.timing` share the audited writer/readback. The next eligible capture snapshots confirmed timing; in-flight captures and independent review/permission deadlines are unchanged. Legacy three-field preferences keep 60; malformed or unconfirmed storage refuses capture. This does not enable a profile or increase the hard 60-second envelope ([complete operation](voice-and-audio.md#speech-capture-timing)).

**Listen for "Kora"**, beside **Microphone** and **Allow listening on this
device**, is the single automatic-listening control. Turning it on uses the
existing speech-data disclosure/consent and audited speech-input route. It
checks downloaded data and may download about 12 MB if files are missing or
damaged. With listening permission, automatic capture starts only after the
current setup and host checks pass. The checked choice is saved intent; its
status separately reports checking, starting, actual listening, paused or a
specific setup/recovery problem. Unsupported configured names are explained,
not silently replaced by Kora. **Remove downloaded speech data** stays in the
control's actions menu and is available only while the saved choice is off
([complete interaction](voice-and-audio.md#wake-word)).

**Compare speech recognition setups** is separate from profile switching and the no-transcription microphone test. Review an inert phrase and microphone use, explicitly test exact offered installed profiles, inspect bounded memory-only results, or cancel and join cleanup. It leaves settings and listening unchanged. No production comparison profiles are offered yet; review reports unavailable without capture or downloads ([complete interaction and current limits](voice-and-audio.md#local-speech-setup-comparison)).

### Microphone

- System default - Follow the live Windows multimedia default; the dropdown shows the device it currently uses
- Exact endpoint - Pinned device-local override, shown with its type and connection; a missing pin stays selected with a red error badge and is not replaced by name
- Choosing an entry - Saves that exact current choice; no capture. A refused choice returns to the saved microphone
- Actions > Refresh - Bounded metadata only, including unavailable saved pins and Allowed/Blocked/Unknown Windows access
- Actions > Open Windows microphone settings - Opens Windows microphone privacy settings
- Listen for "Kora" - Adjacent automatic-listening control; selecting a microphone alone does not turn it on

The exact option is `settings.speech-audio.input.device`; reset selects System without
granting consent/permission or clearing a run hold.
See [input commands](commands-records-and-devices.md#exact-input-device-preference) and
[microphone recovery](voice-and-audio.md#microphone-selection).
Windows access needs both Microphone access and desktop-app access; open
Windows microphone settings separately, then refresh.

### Voice consent and activation

- Allow listening on this device (checkbox) - Separate mandatory permission; permission alone does not mean the microphone is listening
- Push to talk - Available in the response window when ready, not in Settings
- Listen for "Kora" - One adjacent automatic-listening control, not a second readiness-only Listening checkbox
- Disable listening in the tray - Pause automatic listening for this run without rewriting the saved wake choice; the setting reports paused
- Clearing Allow listening on this device - Persist closed consent across restart
- Normal authoritative unlock - Restore the previously enabled, selected name-listening mode only after verified data, joined closure and fresh gates; never resume the old recording
- Resume/reconnect, restored permission/device or intervening failure - Follow the visible recovery and explicitly turn Listen for "Kora" off and on when required; selection/refresh alone does not release a hold

Settings has no push-to-talk command button. Its automatic control requests a
checked name-listening start, while status explains privacy, permission, call,
setup and manual holds. Use each row's **Copy Setting ID** action for its current
canonical UI ID. Retired UI IDs are not navigation aliases; typed command IDs
keep their separate contracts.
See [consent and PTT workflow](voice-and-audio.md#voice-consent-and-explicit-push-to-talk)
for the full lifecycle and recovery rules.

### Speech provider

- `windows-sapi` - Built-in Windows provider; installed SAPI voices, no download
- `kokoro` - Optional local assets, about 219 MiB; separate reviewed download and exact size/SHA-256 validation

**Speech voice** has one selector containing ready installed voices from all
providers. Each entry identifies its provider; choosing a voice selects that
provider automatically, without a separate provider selector.
**Speech downloads** never changes selection; completing
Download makes choices available immediately but does not select one.
**Remove downloaded model** in the card's cog menu removes Kokoro assets only.
See [provider workflow](voice-and-audio.md#speech-providers).

### Speech voice

Provider and voice are one atomic device-local choice:
the paired option IDs are `settings.speech-audio.setup.provider` and `settings.speech-audio.output.voice`.

- Select `provider / ID` - Exact installed voice; explicitly selects that provider
- No explicit voice - That provider's advertised compatible default; otherwise choose an exact voice
- Reset speech voice - Selected provider's advertised default only
- Preview / Stop - Explicit local identity phrase / cancel active speech

Provider selection/reset remains available through the exact `settings.speech-audio.setup.provider`
commands; the redundant provider selector and provider-reset button are not
shown in this card.
Reset never downloads or substitutes an unrelated voice. Invalid saved state
or missing assets disables speech with recovery, not a silent provider fallback.
Status reports desired/effective/default/saved/revision; stale/failed saves
need fresh inspection. See [exact speech commands](commands-settings-tasks.md#inspect-or-change-an-installed-speech-choice)
and [voice workflow](voice-and-audio.md#speech-voice-selection).
Rate and volume are independent options.

### Kora playback volume

Under **Speech & audio**, move the **Kora playback volume (0-100%)** slider or use
the arrow keys in one-percent steps. Its percentage is shown beside it; release
the pointer or key to save. **Reset volume to 100%**
removes only the volume override; **Refresh** in its cog menu reads
saved state without testing audio. Default **100** preserves original unscaled
output. **0** prevents synthesis/automatic playback and retains the complete
visual response, warnings and required prompts. Raising/resetting never replays
stopped or queued output.

Exact typed/ACTIVATED commands share these controls: `list volume settings`,
`get/status settings.speech-audio.output.playback-volume`, `set settings.speech-audio.output.playback-volume to 30`,
`reset settings.speech-audio.output.playback-volume`. Use canonical integers 0-100, without signs,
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

An admitted local model can return exactly `set settings.speech-audio.output.playback-volume to 30`
(one canonical integer 0-100). The complete retained successful ASSISTANT answer
is inert data, never permission. Choose **Review setting suggestion...** on
that exact answer in expanded or compact Sessions. Review displays current
desired/effective percent, saved/default provenance, proposed percent, shared
device-local scope and zero-synthesis implications. Review writes nothing and
never synthesizes or replays the answer.

Choose **Apply setting change** separately within 60 seconds, or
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

Under **Speech & audio**, choose **Maximum sentences (1-3)** from its dropdown.
Move the **Maximum words (1-80)** slider or use the arrow keys in one-word steps;
the word count is shown beside it and saves when you release the pointer or key.
Defaults are **3 sentences / 80 words**; either cap can be lowered independently.
**Reset sentence limit** restores 3 while preserving words; **Reset word limit**
restores 80 while preserving sentences.

The registry IDs are `settings.speech-audio.output.summary-sentences` and `settings.speech-audio.output.summary-words`;
spoken names are **speech summary sentences** and **speech summary words**.
Discovery/get/set/per-option reset use the same native/typed/activated-voice
workflow. For example, **set settings.speech-audio.output.summary-words to 40**.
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
An admitted local model may return exactly `set settings.speech-audio.output.summary-words to 40`
or `set settings.speech-audio.output.summary-sentences to 2`. This is inert answer data, not a write,
approval, tool invocation or a request to speak.

Choose **Review setting suggestion...** on that exact retained answer in
Sessions or the compact conversation. Review the complete **current** and
**proposed** sentence/word pair, saved/default provenance, unchanged companion,
shared device-local scope and next-ordinary-speech timing. Then separately choose
**Apply setting change**, or **Cancel setting review**.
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
Use the existing native speech controls or the [exact stop command](commands-tasks.md#stop-speech-playback); Stop speaking is not a tray entry.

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
[exact output commands](commands-settings-tasks.md#inspect-or-change-an-exact-output-choice).

### Refresh devices and readiness

Re-enumerates microphones, voices, speakers, Windows defaults, mute state, and
dependency readiness. Refresh does not enable listening.

## Wake word speech data

The wake word's speech data is managed through **Speech & audio > Listen
for "Kora"**, beside Microphone and its permission control. There is no separate
speech-data panel. Turning it on checks the exact host-catalogued data and
discloses any required download before consent; turning it off keeps the data.
Downloaded files must be verified again by each running Kora. Startup joins
that check before automatic capture, even when the saved wake choice is not
yet effective. A failed check retains saved intent, opens no microphone and
shows the specific recovery rather than claiming listening started.
**Remove downloaded speech data** in the setting's actions menu deletes only
Kora's own copy, and only while the setting is off
([catalogue](../src/Kora.Windows/Audio/HandsFreeSetupCatalogue.cs),
[setting](../src/Kora.Application/ViewModels/MainViewModel.WakeWord.cs),
[shared service](../src/Kora.Application/Dependencies/SpeechComponentSetupService.cs),
[atomic storage](../src/Kora.Windows/Dependencies/WindowsSpeechComponentStore.cs)).

Downloading the data does not open the microphone, enroll a verifier, enable
learning or change reasoning or output settings. Unreadable, foreign or shared
data is never overwritten or removed. The installer offers the same download,
unchecked; skipping it keeps a valid Kora-only installation
([installer](../installer/README.md#optional-local-speech-component-lifecycle)).

The equivalent typed/activated commands are **get settings.speech-audio.input.components components**,
**review settings.speech-audio.input.components install hands-free-cpu-data**,
**review settings.speech-audio.input.components remove hands-free-cpu-data**, then separately
**confirm settings.speech-audio.input.components component** or **cancel settings.speech-audio.input.components component**.
Voice requires complete permitted readback and preserves its original channel
at confirmation
([grammar](../src/Kora.Application/Configuration/SpeechInputCommand.cs)).

The review warns that removing the active recognizer stops voice input after
removal. Turning on **Listen for "Kora"** in **Settings > Speech & audio** downloads it again.
The command rechecks exact inventory, bytes and consumers; unknown/shared/absent
data cannot be removed, and saved speech choices and microphone consent remain
unchanged
([command owner](../src/Kora.Application/ViewModels/MainViewModel.SpeechComponents.cs)).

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

Choose **Offer to open them**, **Show a link only** or **Open them automatically**; the choice applies when changed. The cog menu offers **Refresh** and **Reset to Offer to open them** ([interaction](../src/Kora.Application/ViewModels/MainViewModel.DetailPresentation.cs)).

Automatic expansion requires a newly finalized detailed result from an originally admitted foreground request, with the same active, visible primary conversation, preference revision, selection, reader and input epochs. Its single-use intent expires after two minutes. It never activates a window, focuses a reader, replaces retained reading or overwrites unsent input ([intent](../src/Kora.Application/Presentation/AutomaticDetailIntent.cs), [native consumer](../src/Kora/ResponseWindowController.AutomaticDetails.cs)).

Only the existing admitted native-text-v1 CommonMark subset opens automatically. Unqualified richer profiles, unsupported sources, queued/background completions, changed input, explicit reading, privacy loss and unknown native state leave manual access. No provider/renderer is enabled and no model turn, listening, question, clipboard disclosure or activity renewal is added ([publication](../src/Kora/DetailWindowController.cs), [session producer](../src/Kora/SessionsViewModel.AutomaticDetails.cs)).

The controls are unavailable while readiness work or an input decision owns
the host. When that work completes under unchanged admission, an already-open
Settings window refreshes their availability; reopening is not required.

Exact typed commands are listed in [the command reference](commands-settings-tasks.md#detail-presentation-preference); voice requires the current assistant name and existing microphone/privacy/call eligibility. Protected calls reject voice-originated setting changes. One-off **Not now** or opening Details changes no preference. Restoring Offer never replays old offers or speech; already published response text is not rewritten ([workflow](../src/Kora.Application/Configuration/DetailPresentationConfigurationService.cs), [consumer](../src/Kora.Application/ViewModels/MainViewModel.CurrentResponse.cs)).

Malformed or unconfirmed saved state holds proactive presentation with explicit recovery status; it does not hide manual access or reinterpret corrupt data as Offer. Spoken Offer questions remain unavailable. This preference does not qualify a model, microphone or provider ([persistence](../src/Kora.Application/Configuration/LocalDetailPresentationPreferences.cs), [scope](../Design/Information_Display.md#implemented-opt-in-nonactivating-foreground-expansion)).

### Future final-answer Markdown Details

In **Responses > Markdown in detailed answers**, choose **Formatted** or **Markdown source**; the choice applies when changed. The cog menu offers **Refresh** and **Reset to Formatted**. Original channel, call, privacy and owner checks still apply ([shared controls](../src/Kora.Application/ViewModels/MainViewModel.MarkdownDisplay.cs)).

**Rendered** is the default when the legacy preference file is missing. A saved choice is device-local and applies only to NEW already-admitted final-answer and retained-assistant Markdown Details in either the separate window or primary conversation reader. Saving does not open any result, change an active viewer, or reset Find. Reopening the same already-open exact viewer preserves its explicit Source/Rendered and continuous-reading choices ([native admission](../src/Kora/DetailWindowController.cs)).

The atomic store retains an unconfirmed-write hold until required audit and exact readback complete. Malformed, pending, externally changed or unavailable saved evidence blocks applying the default to a new eligible viewer with a distinct error; it never becomes implicit Rendered. A preference failure preserves an older admitted reader, retained page and unsent input only while their original source/privacy admission remains valid; actual withdrawal still retires them. Inspect state and audit before explicit recovery; no automatic retry or rewrite is claimed ([persistence](../src/Kora.Application/Configuration/LocalMarkdownDisplayPreferences.cs)).

This bounded preference does **not** affect embedded help, original USER/history/context readers, raw file previews, plain text, HTML, Mermaid or browser renderers. It confers no source disclosure, consent, export/clipboard/link authority or renderer/provider qualification. Existing truthful renderer source fallback and source/privacy gates remain authoritative. [Exact typed and activated commands](commands-settings-tasks.md#future-final-answer-markdown-display-default) use the same reviewed writer, not model-generated setting instructions.

### Device default

Persistent `Hybrid` (**Text and speech**), `VoiceOnly` (**Speech only**)
or `VisualOnly` (**Text only**), default `Hybrid`. Choose **Refresh response
mode**, select a presented mode and **Save default response mode**.
**Reset to text and speech** saves only this default; it does not clear
queue/task overrides or change call/mute fallback, speech, microphone or consent.
Settings shows saved/default/unavailable status.
The [exact commands](commands-settings-tasks.md#inspect-or-change-the-device-default-response-mode)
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

**Refresh** in the Call detection cog shows whether call detection is available, the current call status and when it was last checked.
The [bounded Windows profile](../Design/Call_Aware_Speech.md#bounded-windows-communications-activity-observations---2026-10-26) is implemented but **not qualified or enabled** in production.
**Detect calls from Windows communications audio** is disabled, and an exact typed enable request is denied without saving or opening a native subscription.

The device-local `settings.calls.detection.activity-source` defaults to **None**.
A saved enabled source that becomes unavailable remains **Unknown** and suppresses speech; it is not silently disabled.
Clearing that checkbox resets this source only and waits for owned observation release.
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

Checking **I'm in a call** enables protection for this run.
Clearing it or **Reset call mode** clears only this layer,
never enabled automatic Active/Suspected/Unknown evidence.
**Refresh call status** shows the last known status. Manual state is not saved.

Original channel, current host/session/call revisions and required audited
intent remain mandatory. Stale/failed changes retain conservative protection.
Off/reset never replays speech or opens capture.
See [manual call workflow](responses-and-calls.md#manual-call-mode-and-call-settings)
and [exact commands](commands-records-and-devices.md#exact-current-run-manual-call-control).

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
[exact feedback commands](commands-records-and-devices.md#in-call-feedback-override).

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
