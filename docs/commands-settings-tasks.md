# Settings and guidance task commands

These commands follow the rules in [Voice and typed commands](commands.md): type them without the assistant name, or hold **Push to talk** and say them after your configured name. Phrases are exact; a similar sentence may not match.

## Settings and guidance tasks

### Inspect or change an admitted appearance option

- **list appearance settings**
- **get settings.appearance.theme-and-reading.theme**
- **status settings.appearance.theme-and-reading.reader-text-scale**
- **set settings.appearance.theme-and-reading.reader-text-scale to 200**
- **set settings.appearance.theme-and-reading.theme to dark**
- **reset settings.appearance.theme-and-reading.theme**

Substitute one of the twelve exact IDs in [Appearance settings](settings-appearance-and-voice.md#appearance).
The configured assistant-name prefix is supported for typed input and activated
voice. Exact spoken names also work: replace dots/hyphens in the ID with
spaces, for example **"Kora, set appearance theme to dark"**.
Capitalization is ignored, but this typed value grammar deliberately
preserves signs and decimal punctuation: `-10` and `1.5` are rejected, never
normalized into valid integers. Use numeric whole numbers without appended
units, `system`/`light`/`dark`, or `true`/`false`. Extra words, invented IDs,
relative changes in this ID grammar and invalid ranges produce local clarification, without
model/network interpretation. Changes and per-option reset share the direct
UI service, domain validation, revision check, atomic persistence, audit and
live notifications. There is no whole-profile reset or undo, model tool
exposure, arbitrary JSON patch or configuration-file editing authority.

### Natural exact app theme and native reader text scale

Original typed input also accepts these whole-utterance commands; voice requires the **current configured assistant-name prefix**, for example **"Kora, use dark mode"** ([parser](../src/Kora.Application/Configuration/NaturalAppearanceCommand.cs)):

- **use dark mode**
- **use light mode**
- **use system theme**
- **use reduced motion**
- **follow system motion**
- **get reader text scale**
- **status reader text scale**
- **reset reader text scale**
- **set reader text scale to `<integer>` percent**
- **increase reader text scale by `<positive integer>` percentage points**
- **decrease reader text scale by `<positive integer>` percentage points**

Reader scale is inclusive 75–200 percent; reset restores 100. An increase from 150 by 25 percentage points requests 175, not 187.5.
Relative resolution reads fresh confirmed state at execution, uses checked arithmetic and the registry's validation, then submits the existing revision-bound proposal.
A concurrent revision refuses instead of overwriting or recalculating ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs), [proposal](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs)).

Capitalization and outer whitespace are ignored. Number words, signs, decimals, vague pronouns, selected-window inference, extra clauses and substring commands are not accepted as changes.
Invalid results clarify without clamping. Missing/corrupt/unconfirmed evidence is never guessed; an absent preference uses only the service-confirmed declared default
([parser](../src/Kora.Application/Configuration/NaturalAppearanceCommand.cs), [confirmed state](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs)).

These aliases use the same admitted service, atomic preference/audit path and live notifications as exact IDs and native controls.
They change only Kora's app theme, bounded native reader content typography or presence particle-motion preference: no OS/global UI scale, new content access, permission, speech/caption enablement or model-derived authority
([executor](../src/Kora.Application/ViewModels/MainViewModel.Appearance.cs), [reader scope](../Design/Information_Display.md#bounded-native-reader-text-scale)).

**Use reduced motion** sets `settings.appearance.theme-and-reading.reduced-motion` to true; **follow system motion** sets it to false. False/reset follows Windows and cannot enable motion against a Windows reduced-motion request. Both use the same validated, audited preference as the native checkbox. Exact **get/status/set/reset settings.appearance.theme-and-reading.reduced-motion** and its spoken target **appearance reduced motion** also work ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs), [precedence](../src/Kora.Core/Configuration/ReducedMotionSettings.cs)).

### Inspect or change an exact output choice

Audio **output endpoint** preference changes are separate:

- **list output settings**
- **get settings.speech-audio.output.device**
- **status settings.speech-audio.output.device**
- **set settings.speech-audio.output.device to `<exact presented endpoint ID>`**
- **reset settings.speech-audio.output.device**

Discover first, then use one exact ID; no name/index/fuzzy alias is accepted.
Native Settings uses the same admitted choice/save/reset workflow. System is
`system-default`; reset removes only Kora's output override. These commands never
play audio, change Windows defaults/volume, grant consent or answer an approval.
Protected/unknown calls block original voice-channel mutations. Stale choices,
ownership/privacy changes and failed evidence require explicit refresh/recovery.

### Inspect or change Kora playback volume

- **list volume settings**
- **get settings.speech-audio.output.playback-volume**
- **status settings.speech-audio.output.playback-volume**
- **set settings.speech-audio.output.playback-volume to 30**
- **reset settings.speech-audio.output.playback-volume**
- **speak louder**
- **speak quieter**

Canonical integer 0-100 (no signs, padding, fractions, percent suffix or leading zeros); default/reset 100. Zero prevents synthesis and retains full visual output. Changes never alter global/call volume, test audio, reopen capture or replay output.
The exact aliases move the freshly admitted desired volume by **up to 10 percentage points** ([domain step](../src/Kora.Core/Configuration/PlaybackVolume.cs#L21)).
A final shorter step explicitly reports `saved-upper-boundary` (100) or `saved-lower-boundary` (0); already at that bound reports `unchanged-upper-boundary` or `unchanged-lower-boundary` without writing or auditing a successful change ([shared action](../src/Kora.Application/Configuration/PlaybackVolumeConfigurationService.cs#L86)).
The complete result includes `adjustment.previousPercent` and `adjustment.currentPercent` alongside exact desired/effective percent and saved source: for example, 95 becomes 100, not 105; 5 becomes 0, not -5. [Boundary-result tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.RelativeAudio.cs) check both old/new values and the unchanged follow-up.
Current-name activated input is supported; protected/Unknown original-voice
writes refuse. Input is at most 1,024 UTF-8 bytes including the prefix and
rejects controls; complete result at most 64 KiB.
See [controls and option-specific recovery](settings-appearance-and-voice.md#kora-playback-volume) and
[shared preference admission](settings.md#preference-changes-and-recovery).

### Review one retained assistant Kora volume suggestion

- **review volume suggestion**
- **confirm volume change**
- **cancel volume review**

Typed and current-name ACTIVATED routes use the pinned exact successful
Active-session answer, not latest-message guessing. The entire answer must be
`set settings.speech-audio.output.playback-volume to <canonical integer 0-100>`. Review is inert;
confirmation is separate, fresh and expires after 60 seconds. Expanded/compact
Sessions offer the same exact-answer review and confirmation. Original voice
at any stage remains voice-restricted under protected/unknown call policy.
Source/session/privacy/ownership/channel/call/settings changes retire authority;
no replay, audio test, other-setting or system/device/call volume mutation.
See [complete review and recovery](settings-appearance-and-voice.md#review-an-assistant-kora-volume-suggestion).

### Inspect or change Windows-native speech rate

- **list rate settings**
- **get settings.speech-audio.output.windows-rate**
- **status settings.speech-audio.output.windows-rate**
- **set settings.speech-audio.output.windows-rate to -10**
- **set settings.speech-audio.output.windows-rate to 0**
- **set settings.speech-audio.output.windows-rate to 10**
- **reset settings.speech-audio.output.windows-rate**
- **speak faster**
- **speak slower**

Canonical integer **-10..10**, normal/default/reset **0**. Negative nonzero
signs only; no plus, negative zero, padding, fractions or suffix. Windows
provider-native rate, not percentage or words/minute.
**Kokoro is unsupported and unchanged**; no provider switch, trial or replay.
The exact aliases move the freshly admitted desired Windows rate by **1 native unit** ([domain step](../src/Kora.Core/Configuration/WindowsSpeechRate.cs#L21)).
The complete relative result includes `adjustment.previousNativeRate` and `adjustment.currentNativeRate`; no-op and denied results disclose the actual unchanged value, not an uncommitted target ([result](../src/Kora.Application/Configuration/WindowsSpeechRateState.cs)).
Reaching -10/10 explicitly reports `saved-lower-boundary`/`saved-upper-boundary`; already at that bound reports `unchanged-lower-boundary`/`unchanged-upper-boundary`, with no write or successful-change audit ([shared action](../src/Kora.Application/Configuration/WindowsSpeechRateConfigurationService.cs#L118)).
Current-name activated input is supported; protected/Unknown original-voice
writes refuse. Input is at most 1,024 UTF-8 bytes including the prefix and
rejects controls; complete result at most 64 KiB.
See [controls and option-specific recovery](settings-appearance-and-voice.md#windows-native-speech-rate) and
[shared preference admission](settings.md#preference-changes-and-recovery).

### Inspect or change Kora's response-window visibility preferences

- **list response window settings**
- **get settings.appearance.response-window.always-show** / **status response window always show**
- **get settings.appearance.response-window.topmost** / **status response window topmost**
- **set settings.appearance.response-window.always-show to true** / **set settings.appearance.response-window.always-show to false**
- **set settings.appearance.response-window.topmost to true** / **set settings.appearance.response-window.topmost to false**
- **set settings.appearance.response-window.topmost to never** / **set settings.appearance.response-window.topmost to compact**
- **set settings.appearance.response-window.topmost to expanded** / **set settings.appearance.response-window.topmost to always**
- **reset settings.appearance.response-window.always-show** / **reset settings.appearance.response-window.topmost**
- **get settings.appearance.response-window.escape-hides** / **status escape hides kora**
- **set settings.appearance.response-window.escape-hides to never** / **set settings.appearance.response-window.escape-hides to chat-window**
- **set settings.appearance.response-window.escape-hides to workbench** / **set settings.appearance.response-window.escape-hides to both**
- **reset settings.appearance.response-window.escape-hides**
- **keep responses visible** / **allow responses to hide**
- **keep response window on top** / **stop keeping response window on top**

These are complete exact utterances, optionally prefixed with the current assistant name: **"Kora, keep responses visible"**. Canonical targets also accept the exact spoken names **response window always show** and **response window topmost**.
Visibility accepts **true** or **false**. Topmost accepts **never**, **compact**, **expanded** or **always**, with **true**/**false** retained as **always**/**never** aliases. Escape hiding accepts **never** (default), **chat-window**, **workbench**, or **both**, with the spoken target **escape hides kora**. It only controls otherwise unhandled Escape; a dropdown's local Escape still closes only the dropdown. Relative/fuzzy targets, implicit selected windows and compound instructions are rejected ([grammar](../src/Kora.Application/Configuration/ResponseWindowCommand.cs)).

Results appear in the transcript without speech, reopening a response, replacing a pending question/approval or sending text to a model. Malformed reserved commands clarify before question/approval/model routing.
Changes require the owning unlocked host and no pending question/approval or competing preference write ([dispatcher](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs)).

Only Kora's addressed device-local preference changes. Reset restores **AlwaysShow=false** or **Topmost=CompactOnly**, preserving the companion, saved position and response timeout. AlwaysShow prevents inactivity hiding of an already admitted response; it cannot reveal dismissed, private, revoked or retired content ([workflow](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs)).
Topmost is not a Windows-wide setting or foreground/activation authority ([native window](../src/Kora/ResponseWindow.axaml.cs), [defaults](../src/Kora.Core/Configuration/ResponseWindowSettings.cs)).

Missing preference files use declared defaults without claiming a save. Malformed, externally changed or uncertain saved evidence is explicitly unavailable: inspect the saved state and audit receipts before repair/restart and initiate a fresh request.
No automatic rewrite, default-save, rollback or retry is claimed ([confirmation and commands](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs), [audited writer](../src/Kora.Application/ViewModels/MainViewModel.Preferences.cs)).

### Review one retained response-timeout suggestion

Use `review response timeout suggestion` to review the exact host-pinned successful answer, then separately `confirm response timeout change` or `cancel response timeout review`. Activated voice requires the current assistant-name prefix. Both conversation windows also offer **Review setting suggestion...** on the exact retained answer ([shared route](../src/Kora.Application/ViewModels/MainViewModel.ResponseTimeoutSuggestions.cs)).

The answer must be one exact `set settings.appearance.response-window.response-timeout to <integer>` using canonical digits, 1-60 seconds. It changes only the existing response-window inactivity hide delay, not provider deadlines or Always show. Review saves nothing; original-channel call policy, source, preference, privacy and host checks remain required through commit ([review and recovery](settings.md#review-a-response-timeout-suggestion)).

**Exact per-setting suggestion review**

Use `review setting suggestion <exact registered ID>`, then separately `confirm setting change <exact registered ID>` or `cancel setting review <exact registered ID>` for appearance, detail presentation, quiet hours, capture timings and the ordinary-turn check-in interval. These commands select one member of the fully validated host-pinned successful answer, never all members. Voice uses the current name, complete policy readback and fresh source/host/call/setting admission ([supported IDs and restrictions](setting-proposals.md#exact-per-setting-commands)).

**Check-in interval suggestions**

An original local user can choose **Review setting suggestion...** on an exact
successful retained answer containing `set settings.sessions.execution.active-deadline-minutes to 10`
(canonical whole minutes 1-60), or `reset settings.sessions.execution.active-deadline-minutes`.
Review shows actual saved/default, effective and proposed values and future-only
device-local scope; separately confirm or cancel in the same current native
surface within 60 seconds. The model never executes the suggestion.
Confirmed audited atomic write/readback is required before future dispatch
consumes it. Running turns keep the interval they started with. Stale sources,
returned surfaces, changed authority or uncertain saves require inspection,
not retry, rollback, interval undo or default success.
The exact per-setting route above also provides typed/voice review and separate confirmation
([complete review](setting-proposals.md), [direct controls](settings.md#ordinary-turn-check-in-interval)).

### Detail presentation preference

These exact commands share the native reviewed preference workflow. Prefix activated voice with the current assistant name. Set/reset stage a review only; confirmation is separate ([parser](../src/Kora.Application/Configuration/DetailPresentationCommand.cs), [interaction](../src/Kora.Application/ViewModels/MainViewModel.DetailPresentation.cs)).

```text
get settings.responses.presentation.detail-presentation
status settings.responses.presentation.detail-presentation
set settings.responses.presentation.detail-presentation to Offer
set settings.responses.presentation.detail-presentation to LinkOnly
set settings.responses.presentation.detail-presentation to OpenAutomatically
stop asking about details
offer detailed results
always open detailed results
reset settings.responses.presentation.detail-presentation
confirm detail presentation change
cancel detail presentation change
```

Offer remains the default; reset saves Offer. LinkOnly suppresses cues on future publications. OpenAutomatically opts into nonactivating foreground automatic opening, with no new question or background/history replay ([shared policy](../src/Kora.Application/Configuration/DetailPresentationConfigurationService.cs), [bounded native admission](../src/Kora/ResponseWindowController.AutomaticDetails.cs)).

**Open details**, `open current response details` and selected-session detail commands retain their existing source/privacy admission. One-off acceptance or decline never saves a preference; protected-call voice writes remain denied ([manual route](../src/Kora.Application/ViewModels/MainViewModel.CurrentResponse.cs), [detailed boundaries](settings-appearance-and-voice.md#detailed-result-offers)).

#### Future final-answer Markdown display default

These exact original typed commands share **Settings > Responses > Future final-answer Markdown Details**. Activated voice requires the current assistant-name prefix. Set and reset prepare an exact review; Save is separate ([parser](../src/Kora.Application/Configuration/MarkdownDisplayCommand.cs), [reviewed writer](../src/Kora.Application/Configuration/MarkdownDisplayConfigurationService.cs)).

```text
get settings.responses.presentation.markdown-display
status settings.responses.presentation.markdown-display
set settings.responses.presentation.markdown-display to Source
set settings.responses.presentation.markdown-display to Rendered
reset settings.responses.presentation.markdown-display
review markdown display change
confirm markdown display change
cancel markdown display change
```

**Rendered** is the legacy missing-file default; reset reviews Rendered. The device-local choice applies only to NEW already-admitted final-answer/retained-assistant Markdown Details, in either native reader. Existing exact viewers preserve their mode and Find position. Saving neither opens a result nor changes active viewers. A malformed, unconfirmed or externally changed preference is explicitly unavailable, never implicitly Rendered ([scope and recovery](settings-appearance-and-voice.md#future-final-answer-markdown-details)).

Embedded help, original USER/history/context readers, raw file previews, plain text, HTML, Mermaid and browser renderers remain unchanged. This preference grants no source access, consent, export, clipboard, link or model authority.

### Inspect or change the device-default response mode

- **list response settings**
- **get settings.responses.output.default-mode**
- **status settings.responses.output.default-mode**
- **set settings.responses.output.default-mode to Hybrid**
- **set settings.responses.output.default-mode to VoiceOnly**
- **set settings.responses.output.default-mode to VisualOnly**
- **reset settings.responses.output.default-mode**

Natural exact aliases use the same SET operation, not a toggle or playback command:

- **use visual responses** - `set settings.responses.output.default-mode to VisualOnly`
- **use spoken responses** - `set settings.responses.output.default-mode to VoiceOnly`
- **use spoken and visual responses** - `set settings.responses.output.default-mode to Hybrid`
- **check response mode** - `get settings.responses.output.default-mode` (desired/effective mode, availability and live output policy)

Aliases are case-insensitive with an optional current assistant-name prefix, but no extra words, punctuation or internal whitespace repair. Reserved malformed variants clarify locally; they never answer a pending decision or reach the model. **be quiet** and **stop speaking** remain stop-playback commands; **mute** is not a response-mode alias.
These aliases do not claim the separate `speak louder`, `speak quieter`, `speak faster` or `speak slower` controls.
See the [exact parser and conflict tests](../tests/Kora.Application.UnitTests/Configuration/ResponseModeCommandTests.cs).

Exact case-insensitive Hybrid / VoiceOnly / VisualOnly; default/reset Hybrid. Save changes only the device default, not queue/task overrides or mandatory call/privacy/full-visual recovery. No autoplay, replay or capture.
Mode changes affect future eligible responses only: no sample speech, provider/output-device change or global/call volume change. VoiceOnly never overrides call/privacy suppression, speech caps or required visual recovery, and does not establish speaker identity.
Native selection, enum syntax and aliases retain the same fresh choice/revision, original-origin admission, audit and atomic save/readback. Results disclose desired/effective/outcome; stale or unconfirmed state refuses rather than reporting success ([route and refusal tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.NaturalResponseMode.cs)).
Current-name activated input is supported; protected/Unknown original-voice
writes refuse. Input is at most 1,024 UTF-8 bytes including the prefix and
rejects controls; complete result at most 64 KiB.
See [controls and option-specific recovery](settings-appearance-and-voice.md#device-default) and
[shared preference admission](settings.md#preference-changes-and-recovery).

### Inspect or change an installed speech choice

- **list speech settings**
- **get settings.speech-audio.setup.provider**
- **get settings.speech-audio.output.voice**
- **set settings.speech-audio.setup.provider to windows-sapi**
- **set settings.speech-audio.output.voice to kokoro / af_heart**
- **reset settings.speech-audio.setup.provider**
- **reset settings.speech-audio.output.voice**

Use the installed IDs actually listed on your device. Exact spoken option
names, such as **speech provider**, and the configured assistant-name prefix
also work. Voice choices use `provider / ID`, or an unambiguous exact voice ID;
selecting a voice explicitly selects that provider too. IDs are not guessed,
translated or case-normalized, and unknown or unavailable choices do not
trigger a model, download or substitute. The command bound is 320 characters
after the optional name prefix; voice IDs are at most 256 characters.

Provider set/reset also restores that provider's advertised default voice;
provider reset chooses Windows. Voice reset restores only the current
provider's advertised default. An unavailable default requires an explicit
installed voice choice. Status reports saved/desired/effective values,
revision and recovery. Protected calls reject original voice-channel set/reset,
including a later UI confirmation; a new eligible Settings/typed request is
required. Rate and model settings tools are not added; volume uses the
independent exact commands above.
See [the shared native controls](settings-appearance-and-voice.md#speech-provider).

### Inspect or lower spoken summary caps

- **show spoken summary limits**
- **set spoken summary sentence limit to 2**
- **set spoken summary word limit to 40**
- **reset spoken summary sentence limit**
- **reset spoken summary word limit**
- **list speech settings**
- **get settings.speech-audio.output.summary-sentences**
- **get settings.speech-audio.output.summary-words**
- **set settings.speech-audio.output.summary-sentences to 2**
- **set settings.speech-audio.output.summary-words to 40**
- **reset settings.speech-audio.output.summary-sentences**
- **reset settings.speech-audio.output.summary-words**

Natural aliases are exact whole utterances. Typed input accepts an optional current-name prefix; activated voice requires it ([dispatch](../src/Kora.Application/ViewModels/MainViewModel.cs)).

Use canonical decimal integers, without signs, leading zeroes, fractions or word numerals; no relative "be brief" interpretation is added. Malformed reserved aliases clarify locally ([parser](../src/Kora.Application/Configuration/SpeechCommand.cs)).

These commands change future ordinary-speech admission budgets, not the current answer or an instruction to speak now. Pending questions/approvals remain untouched; finish or cancel them first. Discovery and acknowledgements remain visual, with no new speech, regeneration or replay ([shared dispatch](../src/Kora.Application/ViewModels/MainViewModel.SpeechConfiguration.cs)).

The exact spoken names **speech summary sentences** and **speech summary words**
also work, with the configured-name prefix for activated voice.
Values are exact positive integers: sentences **1-3**, words **1-80**.
Defaults are **3 sentences / 80 words**. Reset changes only that cap.
These device-local settings share the installed-speech workflow, original-channel
call/privacy/ownership gate, revisions, audit and live Settings notifications.
Neither command permits a model interpretation, extra model call or asset change.
Ordinary speech includes the title and retained warnings and must fit both caps.
Over-cap results remain fully visual with an explicit refusal status, never
truncated. Exact approval/question readback retains its own mandatory bounds.
See [counting and recovery semantics](settings-appearance-and-voice.md#spoken-summary-limits).

### Review one retained assistant speech limit suggestion

- **review speech limit suggestion**
- **confirm speech limit change**
- **cancel speech limit review**

These exact commands bind only the host-pinned successful answer from your
explicit completed Active-session `session request`, never the newest message,
current selection or model-claimed identity. Activated voice requires the current
assistant-name prefix. Review shows both complete current/proposed caps,
saved/default provenance, unchanged companion, shared device-local scope and
next-ordinary-speech timing; confirmation must be a separate fresh input.
No review, expired/changed source, pending question/approval or denied original
channel means no write. The host retains original voice classification even
after typed/native confirmation. A generic "yes" does not confirm.

Alternatively use **Review setting suggestion...** on an exact answer in
Workbench/Chat window and its separate **Confirm exact setting change** or
**Cancel setting review** buttons. This changes only one existing cap through
the shared audited settings service; it never speaks/replays the current answer,
reruns a model, installs a provider or grants model write authority.
See [the full review and recovery rules](settings-appearance-and-voice.md#review-an-assistant-speech-limit-suggestion).

**One retained Reset suggestion**

The complete model answer may be exactly `reset <exact registered ID>`, for example `reset settings.speech-audio.output.playback-volume`.
It remains inert: choose **Review setting suggestion...**, inspect the host-resolved current/default outcome and scope, then separately **Confirm exact setting change** or **Cancel setting review** ([Reset contract](setting-proposals.md#propose-one-reset)).

Existing speech-limit, volume, Windows-rate and response-mode review/confirm/cancel commands also handle Reset from their exact retained source. The exact per-setting commands above additionally handle supported appearance, detail, quiet-hours, capture and check-in Reset suggestions ([review owner](../src/Kora.Application/ViewModels/MainViewModel.VoiceCaptureTimingSuggestions.cs)).
No model-supplied default, generic setting write, batch, channel override or model undo authority is admitted ([channel and recovery rules](setting-proposals.md#activated-voice-and-mandatory-exceptions)).

#### Reviewed manual startup and microphone commands

Use `review manual startup tray`, `review manual startup workspace` or `review manual startup reset`, then separately `confirm manual startup change` or `cancel manual startup review`. Voice requires the current name and complete policy readback; only future supported manual-launch presentation changes, not a launch, focus, conversation read or listening permission ([startup owner](../src/Kora.Application/ViewModels/MainViewModel.StartupPresentation.cs)).

With existing microphone consent and permitted capture, use `microphone status`, `review microphone selection <exact listed device ID>`, `review microphone consent` or `review listening recovery`. State changes need a separate `confirm microphone change`; `cancel microphone review` changes nothing. First or withdrawn consent still requires the native click. Voice cannot grant missing consent or start capture after withdrawal; changing the device saves only its preference and keeps capture held. A listening-stop hold has no acoustic command channel: use the typed recovery review while capture is closed ([microphone owner](../src/Kora.Application/ViewModels/MainViewModel.MicrophoneVoice.cs), [consent boundary](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).

### Open settings
- **open settings**
- **show Kora settings**
- **show settings**
- **open preferences**
- **change settings**
- **settings**

### Open the user guide
- **open documentation**
- **show documentation**
- **show the user guide**
- **open the user guide**
- **open the manual**
- **show me the instructions**

### Open setup and readiness
- **open setup**
- **configure Kora**
- **show what you need**
- **set up local models**
- **check setup**
- **show readiness**
- **check dependencies**
- **review local model setup**

Opening setup shows readiness; it does not install a model without approval.

### Show supported commands
- **what can you do**
- **help**
- **show supported commands**
- **list commands**
- **what commands do you know**
- **what can I say**
- **show me what you can do**
