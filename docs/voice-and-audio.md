# Voice, microphone, and speakers

To try voice: choose a [microphone](#microphone-selection), review
[voice consent](#voice-consent-and-explicit-push-to-talk), then hold **Push to talk**,
say **Kora, help** (using your configured name) and release. In the Response
window, you can instead tap to start, speak, then pause or press again to finish
([gesture owner](../src/Kora/PushToTalkButtonBinding.cs)).
Typing remains available without voice consent.

For output, choose a [speech provider](#speech-providers), a
[voice](#speech-voice-selection) and a [speaker](#audio-output-selection).
Use Preview to test speech; it does not open the microphone.

## Hands-free availability

Kora-name hands-free activation is available in ordinary builds after prepared,
verified assets, exact wake-profile selection and explicit listening consent.
Acoustic accuracy remains unqualified; playback capture is unavailable.
Saying the assistant name alone does not enable listening
([wake admission](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs)).
Push-to-talk, typed input and on-screen controls remain available.
The [Automatic voice replies setting](settings.md#conversational-voice-replies)
is a different feature, **On** by default: eligible clarification questions and
voice-originated send reviews and eligible approval cards can open one bounded
reply after exact readback ([reply owner](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).
Exact voice command reviews also open one confirm/cancel window after their
completed readback: session disposition, grant revocation, session retention,
external browser, maintenance, call settings, clipboard questions and settings
undo ([command reply owner](../src/Kora.Application/ViewModels/MainViewModel.ConfirmationReplies.cs)).
An explicit saved **Off** from either former reply setting stays **Off**;
never-set choices become **On**. Turning it Off leaves push-to-talk and explicit
reply controls available. It grants no microphone consent and never approves work;
privacy, speech-output policy, ownership and protected-call gates still apply.

On an eligible approval card, wait for Kora to finish reading the exact operation,
then say **approve once**, **approve for session**, **approve always** (only when
offered), or **deny**. No name prefix or key press is required in this one reply
window. Silence ends capture; expiry, a changed card or any other utterance closes
it without answering or running a command. Native controls remain available
([exact approval target](../src/Kora/NativeQuestionViewModel.cs)).

For a command review, say its exact confirm or cancel phrase without the assistant
name or another key press. The window offers only those two phrases; another
command, another review's answer, silence, expiry or changed admission closes it
without dispatching speech to a command or model. Capture uses the existing reply
start, trailing-silence and maximum-duration settings, and joins before the
review's own confirmation runs. Explicit confirmation and native controls remain
available when automatic replies are Off or unavailable
([capture and confirmation](../src/Kora.Application/ViewModels/MainViewModel.ConfirmationReplies.cs)).

Prepare the assets below, then explicitly **Verify** their native/data binding.
Select the native wake profile and configured name **Kora**, then consent to
listening through the existing voice controls. This does not qualify acoustic
quality or grant model submission or action permission. Opening setup never
opens the microphone
([prepared wake profile](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs)).

A detected name is not permission to submit to a model. Destination review,
model availability, original voice-channel restrictions, permissions and privacy
still apply; the [source-only routing increment](../Design/Speech_Input.md#admitted-wake-utterance-routing-source-only)
does not bypass wake admission.

In that source-only path, typing before a wake does not cancel idle readiness.
The original utterance remains bound to the input observed at activation:
later edits or source/session replacement cancel it. Voice-originated advice
and destination reviews appear without taking focus; unrelated app or focus
switches do not cancel them or their wake evidence. Clicking a review activates
its window normally. Privacy, lock, ownership, call/name/profile changes,
expiry and cancellation still retire the operation. Deterministic implementation
tests do not qualify acoustic accuracy or playback discrimination.

## Answer or cancel the current question

Say **Kora, answer question** or **Kora, hear then answer** (using your configured name) to hear the single current visible ordinary question and open its existing one-question voice reply. Say **Kora, cancel question** to hear and cancel that exact question. Missing, competing, hidden or changed targets refuse without choosing another question ([command route](../src/Kora.Application/ViewModels/MainViewModel.QuestionVoiceCommands.cs)).

Listening consent and readiness, privacy, speech-output policy and protected-call restrictions still apply. If exact readback is forbidden or cannot complete, the spoken operation is refused; native controls remain available. Approval cards keep their separate approval commands; cancellation does not submit form edits ([native target](../src/Kora/NativeQuestionViewModel.cs)).

For a model-question form, fill every displayed field, then say **Kora, submit answer**. Kora reads every field label and its complete current value before submitting that unchanged draft. Any edit during readback, even an edit back to the same value, refuses submission. **Speak field** still edits only one field and never submits ([form route](../src/Kora.Application/ViewModels/MainViewModel.QuestionVoiceCommands.cs)).

Typed **submit answer** uses the same complete spoken readback and unchanged-draft checks; it refuses when speech output is unavailable. The native **Submit answer** button is unchanged ([submission owner](../src/Kora/NativeQuestionViewModel.cs)).

Typed **answer question**, **hear then answer** and **cancel question** address the same exact target. Typed **answer question** opens the reply without readback; **hear then answer** requires speech output. Cancellation preserves the original request and records the actual reply channel; opening a reply is not an answer or approval ([cancellation contract](../src/Kora.Application/Interaction/HostQuestionService.cs)).

## Prepare hands-free assets

On Windows x64, **Settings > Speech & audio > Optional speech-input components**
offers **Hands-free CPU assets (capture remains unavailable)**. That component
label is not the wake-admission decision; Kora-name wake requires the explicit
verification, profile selection and listening consent described above
([component label](../src/Kora.Windows/Audio/HandsFreeSetupCatalogue.cs),
[wake gate](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs)).
Choose **Inspect** to check existing data without downloading or running a model.
Choose **Prepare / retry** to review the exact PocketSphinx/Silero sources,
licences, download/storage sizes, resource budget and private per-user scope.
**Approve Prepare**, or the separately confirmed exact component command below,
starts acquisition. Decline leaves existing input
choices unchanged. The installer offers the same optional preparation, unchecked.

**Prepared assets** means verified files, not permission or readiness to listen.
No microphone, inference, learning, speech profile or output setting is enabled.
Only the configured name **Kora** is admitted after explicit verification and
listening consent. Acoustic accuracy is unqualified and playback capture remains
unavailable ([asset and name gate](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs)).
The RAM value is an unmeasured planning budget, not a measured runtime claim.

After restarting, **Inspect** checks retained bytes; **Verify** explicitly checks
the complete native/data binding without executing it. For corrupt Kora-owned
data, review **Remove**, then prepare again. Unknown/shared data is preserved.
A native-library mismatch needs application repair, not another model download.
**Cancel speech data operation** requests cancellation; wait for its exact
outcome, inspect, then review a fresh retry. Cancellation may leave prepared data
or pending removal; it does not claim rollback or enable listening.

Typed or activated voice can use **get speech.input components**, then
**review speech.input install hands-free-cpu-data** or
**review speech.input remove hands-free-cpu-data**. Kora reviews that exact
component, its planned assets and current managed inventory with total bytes.
Separately use **confirm speech.input component** or
**cancel speech.input component**
([grammar](../src/Kora.Application/Configuration/SpeechInputCommand.cs)).

Voice reads the complete review through the speech-output/privacy policy;
forbidden or failed readback refuses the spoken route. Confirmation retains the
original channel and rechecks inventory, consumers, selection, owner, privacy
and call policy. During protected calls, spoken approvals must already be allowed
([command owner](../src/Kora.Application/ViewModels/MainViewModel.SpeechComponents.cs)).

Removing the active recognizer stops voice input after removal. Reinstall remains
available through the native **Settings > Speech & audio** controls; no other
profile is selected and microphone consent is unchanged. Unknown, shared or
absent data cannot be removed
([shared operation](../src/Kora.Application/Dependencies/SpeechComponentSetupService.cs),
[native controls](../src/Kora/SettingsView.SpeechComponents.cs)).

## Exact-session speech interruption

While reading one retained answer, typed `stop speaking` addresses only the
original foreground conversation and playback. Native **Cancel reading** remains
available on that selected answer. Cancellation does not cancel model work,
modify the retained answer or queue a replay. Completion is reported only after
owned playback releases; an unconfirmed release remains a recovery failure.

Push-to-talk interruption of retained-answer playback is **unavailable in the
shipped Windows profile**. It does not open capture or stop unrelated output.
Use typed `stop speaking` or the displayed **Cancel reading** control instead.

A source-only wake-interruption host path also exists for one exact retained
answer. It requires a separate playback-discriminating native adapter that is
not implemented in the shipped Windows profile. It does not enable wake
listening, general commands during speech, or interruption of other output.
See the [implementation boundary](../Design/Speech_Input.md#exact-retained-playback-wake-interruption-source-only).

A future qualified profile must preserve the activation-time foreground
conversation and exact playback. Focus changes, replacement output, retired
generations or unconfirmed capture release refuse interruption without
retargeting. Dictation, question replies and ambient audio never become stop
commands. This does not enable hands-free or full-duplex listening.

## Optional global hold-to-talk shortcut

In **Settings > Speech & audio > Global hold-to-talk shortcut**, choose **Control Shift Space**, **Control Shift F9** or **Unassigned**, then **Save global shortcut**. **Cancel global shortcut edit** restores the saved selection. Unassigned is the default and registers nothing ([native controls](../src/Kora/SettingsView.axaml), [choices](../src/Kora.Core/Voice/GlobalPttShortcut.cs)).

Hold the registered chord while any application has focus; release any chord key to finish. Or tap it to start and leave capture open until silence, another press or the capture limit. Existing microphone, consent, ownership, privacy and call checks still apply; the key never answers an approval ([binding](../src/Kora/GlobalPushToTalkBinding.cs)).

Typed input and already activated voice share `get global push-to-talk shortcut`, `set global push-to-talk to Control Shift Space`, `set global push-to-talk to Control Shift F9`, `set global push-to-talk to Unassigned` and `reset global push-to-talk shortcut`. Saving does not enable listening or change consent ([commands](../src/Kora.Application/Configuration/ForegroundPttCommand.cs)).

If another application owns the chord, registration is explicitly unavailable; no substitute chord is registered. The saved preference remains visible separately from registration status. Lock, privacy closure and disposal release an owned hold; teardown joins capture. Windows uses `RegisterHotKey` with repeat suppression and checks key state only while held, never a global keyboard hook ([Windows owner](../src/Kora.Windows/Input/GlobalPushToTalkHotkey.cs)).

The global and foreground shortcuts are independent. Their saved writes use separate device-local preferences and audited original-channel admission; unconfirmed state remains unavailable ([global preference service](../src/Kora.Application/Configuration/GlobalPttConfigurationService.cs), [product decision](../Design/Decision_Register.md#voice-to-action-interaction---2026-11-27)).

## Optional foreground push-to-talk shortcut

In **Settings > Speech & audio > Foreground push-to-talk shortcut**, choose **Control Shift Space**, **Control Shift F9**, or **Unassigned**, then **Save shortcut**. **Cancel shortcut edit** restores the saved selection without changing it. The default is unassigned ([native controls](../src/Kora/SettingsWindow.axaml), [supported choices](../src/Kora.Core/Voice/ForegroundPttShortcut.cs)).

Hold the selected chord while the Response window is foreground; release the main key to finish. Or tap to start and leave capture open until silence, another press or the capture limit. The microphone button supports the same gestures with mouse, Space and Enter. Text editors, pending questions/approvals and other windows remain excluded ([gesture owner](../src/Kora/PushToTalkButtonBinding.cs)).

A press shorter than 300 milliseconds is a tap; 300 milliseconds or longer is a hold. Tap capture uses the existing trailing-silence, speech-start and maximum-capture timing settings, with no new mode preference. A tap can finish opening after key-up, but focus loss, hide/close, privacy loss or shortcut replacement still cancel it ([gesture lifecycle](../src/Kora/PushToTalkButtonBinding.cs), [timing](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.cs)).

Customizations and dictation remain hold-only; releasing their controls still ends capture, including while opening ([default binding](../src/Kora/PushToTalkButtonBinding.cs), [Response opt-in](../src/Kora/ResponseWindow.axaml.cs)).

Focus loss, hiding/closing the Response window and preference replacement release the hold. Release all keys before pressing again. Repeats cannot start another capture, and a new hold cannot reuse input while its previous opening/release is still joining ([lifecycle](../src/Kora/PushToTalkButtonBinding.cs)).

Typed input and already activated voice use `get push-to-talk shortcut`, `set push-to-talk to Control Shift Space`, `set push-to-talk to Control Shift F9`, or `reset push-to-talk shortcut`. These use the same validated, audited preference path and original-channel call policy; model mutation is not registered ([commands](../src/Kora.Application/Configuration/ForegroundPttCommand.cs), [host route](../src/Kora.Application/ViewModels/MainViewModel.ForegroundPtt.cs)).

Only the listed chords are supported; other editing, navigation and system combinations are reserved. Kora does not detect arbitrary third-party OS hotkey conflicts. Saving neither enables listening nor acquires the microphone, changes consent or clears a manual/recovery hold. An unconfirmed saved write leaves the shortcut unavailable, with the existing microphone recovery unchanged ([preference service](../src/Kora.Application/Configuration/ForegroundPttConfigurationService.cs)).

## Speech capture timing

In **Settings > Speech & audio > Speech capture timing**, select the timing option, enter decimal **seconds** using a dot, then select **Review capture timing**. Use **Review reset capture timing** to propose that option's default without changing its companions. Review the current/default and proposed values; choose **Confirm capture timing** or **Cancel capture timing**. No preference changes during review ([native controls](../src/Kora/SettingsWindow.axaml), [shared review](../src/Kora.Application/ViewModels/MainViewModel.VoiceCaptureTiming.cs)).

- `voice.command-start-wait` - Default: 5 seconds. Supported bounds: 2-10 seconds
- `voice.reply-start-wait` - Default: 15 seconds. Supported bounds: 5-60 seconds
- `voice.trailing-silence` - Default: 1 second. Supported bounds: 0.5-3 seconds
- `voice.maximum-capture` - Default: 60 seconds. Supported bounds: 10-60 seconds

These are reject-only bounds, with at most seven fractional digits; values are never clamped. Each reset restores only that option, preserving its companions ([timing contract](../src/Kora.Core/Voice/VoiceCaptureTiming.cs)).

An admitted model may suggest one exact timing Set or Reset in its retained final answer.
Use **Review setting suggestion...** on that answer in Sessions or the compact conversation.
Review shows the full current/proposed tuple and saved/default state, then requires a separate **Confirm exact setting change** in the current native surface.
For example, `set voice.trailing-silence to 2.5` proposes more pause without changing a current capture.
The host verifies the exact retained source, current session, revisions, privacy, call policy and native lifetime again before the same audited timing save/readback.
Review expires after 60 seconds. Cancel retires pending source checks; it does not promise rollback of a write already started.
Unconfirmed persistence or audit remains unavailable until explicit inspection/recovery, with no automatic retry ([proposal workflow](setting-proposals.md)).

Typed input and already activated voice share `get voice.timing`, `status voice.timing`, `list voice timing settings`, `set voice.command-start-wait to 7`, `set voice.reply-start-wait to 20`, `set voice.trailing-silence to 2`, or `set voice.maximum-capture to 40`. Complete review with `confirm voice.timing` or `cancel voice.timing`; `reset voice.maximum-capture` proposes 60 seconds while preserving the other timing fields ([command grammar](../src/Kora.Application/Configuration/VoiceCaptureTimingCommand.cs)).

Confirmed timing is device-local and applies to the **next eligible capture**. An in-flight capture retains its snapshot until closure. Replies still address only the exact live question; speech-start expiry never answers or dismisses it. The 60-second hard utterance bound, transcript cap, open/cleanup deadlines and response-window timeout are unchanged ([activated consumer](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.cs), [capture limits](../src/Kora.Windows/Audio/VoiceCaptureLimits.cs)).

The maximum preference can only shorten that hard envelope: 10-60 seconds is delivered; the broader 10-120-second design target is not supported. Activated command/reply timers and the hands-free command deadline consume the admitted capture snapshot; expiry retains ownership until resource retirement joins. Independent review/permission lifetimes remain unchanged. Legacy version-1 three-field preferences retain 60 seconds without rewriting; the next confirmed save writes the four-field version-2 format. Malformed versions, fields, bounds or precision fail explicitly, never recover as defaults ([hands-free owner](../src/Kora.Application/Voice/HandsFreeVoiceRecognitionService.cs), [format](../src/Kora.Core/Voice/VoiceCaptureTiming.cs)).

Saving timing never opens a microphone, enables listening or grants consent. Unsupported profiles stay unavailable, and actual installed recognizer/device readiness is checked only at capture. Original voice requests remain subject to protected-call policy, even when later viewed natively. Invalid or unconfirmed saved timing refuses new capture rather than substituting defaults; inspect the saved preference and audit before repair/restart ([admitted persistence](../src/Kora.Application/Configuration/VoiceCaptureTimingConfigurationService.cs), [factory](../src/Kora.Windows/Audio/WindowsActivatedCaptureFactory.cs)).

The deterministic timing and lifecycle tests prove propagation and fencing, not acoustic or wake-profile qualification ([capture regressions](../tests/Kora.Windows.IntegrationTests/Audio/ActivatedVoiceRecognitionTests.Timing.cs)).

## Speech input profile preference

In **Settings > Speech & audio > Speech input profile**, choose the supported tuple and select **Review speech input switch**. Review the current saved, desired and effective selection, proposed tuple, required recognizer and runtime lifetime. Select **Confirm speech input switch** to apply, or **Cancel speech input switch** to leave the preference unchanged ([native controls](../src/Kora/SettingsWindow.axaml)).

Selectors and review alone do not retire capture or save anything. Closing the originating Settings view, changing its draft or losing the original admission cancels that review. **Inspect speech input** reports selection and unavailability separately ([shared action](../src/Kora.Application/ViewModels/MainViewModel.SpeechInput.cs)).

Typed input and already activated voice use `get speech.input`, `status speech.input`, or `set speech.input to windows-activated-v1 WindowsManaged CaptureLifetime`. Set opens the same review; complete it with exact `confirm speech.input` or `cancel speech.input`. Confirmation must use the original channel ([parser](../src/Kora.Application/Configuration/SpeechInputCommand.cs)).

The admitted operation retains one request through review, confirmation, runtime retirement and commit. Protected/unknown calls keep their original-channel restrictions; a voice request is not relabelled as native input. Consent, ownership, privacy, microphone, call, assistant-name and configuration-generation changes require fresh review ([host route](../src/Kora.Application/ViewModels/MainViewModel.SpeechInput.cs), [selection service](../src/Kora.Application/Configuration/SpeechInputConfigurationService.cs)).

The profile setting `speech.input` and microphone setting `speech.input-device` remain separate exact options. Profile commands never intercept microphone inspection, selection or recovery ([profile parser](../src/Kora.Application/Configuration/SpeechInputCommand.cs), [microphone commands](../src/Kora.Application/ViewModels/MainViewModel.InputConfiguration.cs)).

The shipped catalogue offers the existing Windows activated recognizer with `WindowsManaged` / `CaptureLifetime`. Actual installed English recognizer, microphone and permission availability is checked at explicit capture, not claimed by review ([catalogue](../src/Kora.Core/Voice/SpeechInputProfileCatalogue.cs), [Windows factory](../src/Kora.Windows/Audio/WindowsActivatedCaptureFactory.cs)).

The local wake selection is `pocketsphinx-5-1-1-en-us-cpu-v1 Cpu CaptureLifetime`. It is offered for the exact configured name **Kora** after prepared assets pass explicit verification, without claiming acoustic qualification ([name/profile gate](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs)).
Preparing assets or entering the command does not grant listening consent. Another display name, installed dictionary entry or successful parser test does not admit another wake name.

Changing the assistant name turns listening off. Separately review and confirm the exact local wake profile, then explicitly enable listening under existing consent and host policy. Old capture and keyword resources must finish cleanup before replacement. A missing or unsupported name/profile remains unavailable without old-name or Kora fallback. Immediate post-name command audio reaches the existing local recognizer; the recognized text is not rewritten with a fabricated name prefix ([selection service](../src/Kora.Application/Configuration/SpeechInputConfigurationService.cs)).

Previously saved unsupported tuples remain visible and unavailable, without Windows/hosted fallback. For the Windows activated adapter, `Cpu`, `Gpu` and `KeepLoaded` remain unsupported; they do not refer to the admitted CPU wake tuple above ([tuple boundary](../src/Kora.Core/Voice/SpeechInputProfileCatalogue.cs)).
Unsupported tuples cannot be confirmed as new selections. Recovery requires explicitly reviewing and confirming a compatible tuple; inspection never silently replaces the prior desired choice ([selection service](../src/Kora.Application/Configuration/SpeechInputConfigurationService.cs)).

Saving retires active capture, clears its buffers and waits for owned resource cleanup before publishing an immutable configuration generation. Old, late and duplicate final events cannot become commands in the new generation. Start PTT again explicitly afterward. Selection itself never opens capture, downloads anything, enables name activation, changes consent/learning/verification or changes reasoning/speech output ([cutover](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.Profiles.cs), [activated capture](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.cs)).

A failed or unconfirmed write does not advance the profile generation or enable capture. Pre-write cancellation retains saved/desired intent, even if capture was already retired; uncertain writes retain the prior desired intent but report saved evidence as unknown. Invalid saved state and unconfirmed audit/write markers remain unavailable ([selection action](../src/Kora.Application/Configuration/SpeechInputConfigurationService.cs)).

Inspect preference and audit evidence before explicit repair/restart; do not remove an evidence hold merely to retry. Typed/native recovery remains available. Deterministic lifecycle tests do not qualify another provider, runtime/resource/residency profile or acoustic behaviour ([typed persistence](../src/Kora.Application/Configuration/LocalSpeechInputPreferences.cs), [qualification boundary](../Design/Speech_Input.md#delivery-and-open-decisions)).

## Local speech setup comparison

In **Settings > Speech & audio > Local speech setup comparison**, edit the expected phrase, select **Start / review local comparison**, and read the exact installed profiles and microphone-use disclosure. **Test with microphone** explicitly starts two short inert captures per reviewed profile, at most two profiles and ten seconds per capture ([native controls](../src/Kora/SettingsWindow.axaml), [bounded workflow](../src/Kora.Application/Voice/SpeechSetupComparison.cs)).

Review names the microphone. Wait through **Opening** until **Speak now** identifies the current profile and first/repeat capture, then say the reviewed phrase. The ready indication comes from actual native recording start, not a startup estimate ([capture lifecycle](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.Comparison.cs)).

The result shows expected and final text, case-insensitive exact correctness or mismatch, and measured open-to-start time. First/repeat trials are not proof of cold/warm caches; cold/warm startup, end-of-speech-to-final delay and resource use stay **unknown** when the native seam cannot measure them. This is setup support, not release qualification ([result semantics](../src/Kora.Application/Voice/SpeechComparisonResult.cs)).

**Cancel and discard** cancels and joins owned capture cleanup. Closing Settings or a privacy change clears visible text; raw buffers are discarded after each joined capture. Edits and changed source/profile/device/owner/call admission invalidate the review. No phrase is executed, used as source context, sent to a model, archived or learned. Prior listening, consent, settings and selected profile remain unchanged ([isolated native capture](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.Comparison.cs), [host admission](../src/Kora.Application/ViewModels/MainViewModel.SpeechComparison.cs)).

Test phrases cannot confirm a prepared [ordinary-conversation maximum change](settings.md#independent-ordinary-conversations). That setting still requires its own separate confirmation.

Equivalent exact typed or already activated commands are `compare speech input`, `test speech comparison` and `cancel speech comparison`, with the current assistant-name prefix for activated voice. The first opens the same native review; the second explicitly confirms microphone use. During a comparison all other voice capture is excluded, so use native or typed cancellation, not a calibration phrase ([entry parser](../src/Kora.Application/Configuration/SpeechComparisonCommand.cs)).

Shared appearance, speech, playback and response settings changes, including confirmed settings undo, discard the comparison and cancel active captures without reopening listening or replaying results. Capture ownership remains held until cleanup joins ([settings invalidation](../src/Kora.Application/ViewModels/MainViewModel.SpeechComparison.cs)).

If native recorder release or disposal fails or is itself cancelled, the comparison reports failed/unconfirmed cleanup, not a joined cancellation. No results are retained and further capture remains unavailable; fresh review does not clear that resource hold ([native cleanup](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.Comparison.cs)).

**Currently unavailable:** no production profile is qualified for this inert comparison operation. The review truthfully shows zero offers and does not open the microphone, download/install anything, select a fallback or change readiness. Installed Windows recognition and profile switching alone do not enable comparison. Fake-driven tests demonstrate implementation only ([capability gate](../src/Kora.Windows/Audio/IActivatedCaptureFactory.cs), [qualification contract](../Design/Speech_Input.md#comparison-and-qualification)).

## Microphone selection

[Windows-native speech rate](settings-appearance-and-voice.md#windows-native-speech-rate) is a
separate Kora-owned Windows-provider preference: canonical integer -10..10,
engine-normal/default/reset 0, with no percentage or words-per-minute mapping.
Native Settings and exact `list rate settings` / get/status/set/reset
`speech.windows-rate` share admitted audited persistence. Kokoro explicitly
does not support this option and its synthesis remains unchanged. Saving retires
active/queued output; only future eligible Windows synthesis consumes the native
setter. There is no replay, automatic trial, capture/consent, provider/asset or
global SAPI/mixer/default-device effect. Unknown/corrupt/unconfirmed state stays
explicitly unavailable; acoustic qualification is not claimed.

[Kora playback volume](settings-appearance-and-voice.md#kora-playback-volume) is independent of
microphone selection and consent. It is integer 0-100, default 100 (original
unscaled output), applying only to owned Windows/Kokoro speech. Zero prevents
synthesis and automatic playback with full visual recovery. Settings and exact
`list volume settings` / `get/status/set/reset speech.playback-volume` share
audited admitted persistence. Saving retires old output; raising/resetting
never replays it. No global/call volume, microphone, permission, provider,
rate or output-device policy changes. Unknown capability/evidence is explicit
visual unavailability; hardware/acoustic audibility is not claimed.

[Current-run manual call commands](commands-records-and-devices.md#exact-current-run-manual-call-control)
are reserved exact typed/PTT phrases, also installed in the current-prefix
activation/recognition grammar. They are not ambient call detection or a wake
engine. Inspection is cached and never speaks or opens capture. Changed manual
state retires pending speech/input generations and late speech from old
requests; off/reset does not replay, grant consent or release the listening
hold. Use a separate fresh Enable listening/PTT when all current gates allow.
Protected/Unknown calls refuse original voice mutations, not merely the final
confirmation channel. Required evidence failure stays explicitly conservative.

The bounded [exact input-device commands](commands-records-and-devices.md#exact-input-device-preference)
also expose this same preference through typed or already **activated** voice.
They do not provide wake listening or receive speech while input is closed.
Use exact listed endpoint IDs, not names/indices. Per-option reset selects
System only; it does not enable listening, change consent/permission or reopen
a run hold. Protected/unknown calls deny original voice mutations.

Choose the microphone in **Settings > Speech & audio > Microphone**. The
dropdown works without voice, a model or network. It lists **System default**,
showing the device Windows currently uses, and each active microphone with an
icon and its type and connection, such as **Headset · USB**, **Webcam · USB**
or **Built-in microphone**. A disconnected saved microphone stays selected,
marked with a red error badge and **Unavailable · not connected or disabled**;
it is never replaced automatically. Choosing an entry saves that exact current
choice without capture or new consent. A refused choice returns the dropdown to
the saved microphone. Changed selection closes input; **Enable listening** under
**Listening permission** is a separate fresh input for the saved endpoint,
available only with existing consent and current
ownership/privacy/permission/readiness gates. Use **Refresh** on the
Microphone setting's actions button after device changes Windows did not
report. Disable and Stop speaking remain explicit separate actions.

When the saved microphone is unavailable and listening is allowed, the compact
chat window shows **Microphone unavailable · choose another**, which opens the
expanded window at this setting, and the Settings icon on the expanded window's
side rail shows a red badge.

Choosing a microphone has no microphone test or combined
consent/selection/enable, and cannot renew absent/withdrawn consent. Full
first-run onboarding, shared durable device questions, production wake and
native/hardware acceptance are still pending.

The Settings microphone card reports the current Windows privacy state
separately from device selection. An available **System** or named endpoint does
not by itself prove that desktop microphone access is allowed.

The microphone list contains:

- **System** - follows the live Windows multimedia-default microphone;
- each active Windows capture endpoint - pins Kora to that endpoint.

Choosing a specific microphone stores its stable Windows endpoint ID as a local
Kora override. Choosing **System** removes that override. A missing pinned
microphone is shown as unavailable and is not silently replaced by a same-name
or newly-default device.

The [tray microphone/listening recovery](windows-and-tray.md#microphone-and-listening-recovery)
is available without a model, network or working microphone. Opening its menu
refreshes metadata with a five-second single-flight deadline. A native selection
mark means preference only; stale menu selections are refused and a failed save
retains the old preference. Selecting a replacement closes input but does not
record or release a recovery hold. System may be explicitly selected even
without a default; enabling still requires a usable endpoint and all existing
consent/privacy/readiness gates. No test capture or automatic selection is added.

Changing the Windows default while System is selected automatically reroutes
an already active WASAPI capture to the new available default microphone.
Named endpoint selections remain pinned. A missing effective microphone closes
capture and requires explicit recovery; restoration or a default change cannot
reopen capture after it has closed or release a current-run recovery hold.

## Voice consent and explicit push-to-talk

First launch enumerates devices without recording. In **Settings > Speech &
audio**, review the explanation and choose **Enable voice (save consent)** or
**Continue without voice**. Consent is device/profile-local, separate from
Windows permission and endpoint selection. **Withdraw voice consent** persists
the closed choice across restart.

With saved consent and fresh ownership/session/permission/device gates, ordinary
startup enables push-to-talk. **Enable listening** explicitly releases a
current-run recovery hold, but does not open the microphone. **Disable
listening** closes input for the current run without withdrawing saved consent.

### Exact stop listening

The separate [New request literal dictation gesture](sessions-window.md#new-request-with-a-fresh-session)
does not use the command router. In that explicitly armed buffer, even "stop
listening" is inert draft content; use native Cancel dictation or Disable
listening to revoke capture. Literal dictation remains unavailable until its
capture/transcriber is qualified and does not change consent or listening.

Type exact `stop listening` or `disable listening`, optionally prefixed by the current assistant name. Already activated voice accepts the same phrases; this does not add ambient listening or a wake detector ([catalogue](../src/Kora.Core/Commands/BuiltInCommandCatalog.cs), [recognition phrases](../src/Kora.Application/ViewModels/MainViewModel.cs)).

These commands, native Settings and tray Disable listening share one run-only [stop action](../src/Kora.Application/Voice/ListeningStopAction.cs).
Acceptance disables input immediately; completion awaits native release and confirms quiescence. Unconfirmed release is reported explicitly, never as a released microphone. Repeated stops remain disabled ([release contract](../src/Kora.Core/Voice/IActivatedVoiceRecognitionService.cs)).

Exact stop is reserved before pending questions, grants and approvals. It is not an answer, approval, task cancellation or model fallback; pending visual decisions remain available ([command reservation](../src/Kora.Application/ViewModels/MainViewModel.cs)).
Native question voice replies also reserve exact stop before parsing an answer ([native reply reservation](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).

Manual disable retires queued capture/transcription and unlock-recovery generations. Refresh, endpoint/default changes, consent updates and unlock cannot restore readiness or restart capture automatically ([lifecycle integration](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).
A **new deliberate Push to talk** gesture remains available after confirmed release and current consent/privacy/readiness checks, without enabling listening readiness ([PTT regression tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.VoicePrivacy.cs)).
Old results cannot feed the new activation ([retired-callback tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ListeningStop.cs)).
Fresh native **Enable listening** restores readiness without opening capture ([readiness action](../src/Kora.Application/ViewModels/MainViewModel.cs)).
Both PTT and native recovery refuse while the stop's terminal receipt is still finishing; unconfirmed capture quiescence blocks a new capture ([request fence](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).

This is not Stop speaking, Cancel task, hiding, exit, stored-consent withdrawal or global microphone mute ([stop integration](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).
Protected-call stop remains available without authorizing voice recovery or weakening other mutations ([call policy](../src/Kora.Application/Communication/CallCommunicationPolicy.cs)).
There is no enable/unmute command or qualified model stop lane, and the six read-only capabilities remain observations ([catalogue](../src/Kora.Core/Commands/BuiltInCommandCatalog.cs), [retired fallback guard](../src/Kora.Application/ViewModels/MainViewModel.cs), [read-only registry](../src/Kora.Core/Tools/ReadOnlyCapabilityCatalog.cs)).

Deterministic fake-lifecycle tests cover exact typed/current-prefix activation, pending decisions, release failure, queued input and explicit recovery ([stop tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ListeningStop.cs)).
They do not claim physical microphone, acoustic or installed-native qualification ([native lifecycle tests](../tests/Kora.Windows.IntegrationTests/Audio/ActivatedVoiceRecognitionTests.cs)).

The production wake engine is not selected or integrated. The previous ambient
phrase grammar is not production wake and is no longer run on ambient audio.
The microphone stays closed until explicit push-to-talk or an admitted native
question reply action. When the response window offers its **Push to talk**
microphone control, hold it (mouse, Space or Enter), speak one command, then
release to finish. Settings manages consent, readiness and device preferences
only; it has no push-to-talk button or command-capture entrypoint.
Losing the capture control/window also ends
capture. Each answer or approval requires a new activation. Transcripts use the
same deterministic command pipeline as typed input; activation alone approves
nothing.

### Answer one native question by voice

The live foreground native question offers **Answer by voice** and the separate
**Hear question, then answer by voice** action. Neither enables listening,
grants microphone consent, selects another microphone, or releases a run hold.
All existing Windows privacy, ownership, local-recognizer, exact-device,
readiness and call-policy checks must already pass. Unknown state denies capture.
There is no global conversational-replies preference in this increment.

Only the authoritative host's exact current question/revision and original
session/generation can offer a reply. Retained/background questions, generated
prose, tools, skills, duplicate presenters and selected-session metadata cannot.
The hear-then-answer action keeps the microphone closed throughout playback and
opens only after successful completion of that exact question's speech.
Playback rejection, cancellation or failure never opens capture.

An accessible **Awaiting reply** countdown gives 15 seconds to begin speech.
Silence does not extend it. **Capturing reply** uses the existing local
single-utterance recognizer: one-second trailing silence and a maximum of
60 seconds. **Cancel reply** closes capture without answering the question.
Timeout leaves the native question answerable. No button release, assistant-name
prefix, wake listener or during-speech barge-in is used.

If **Reply was not accepted** appears, the microphone is closed and that reply
did not complete the question. Review the native question status before trying
again; an expired or changed question needs a fresh interaction. A still-current
question remains usable through native controls. Nothing is automatically
retried or sent to another question ([native recovery regression](../tests/Kora.Windows.IntegrationTests/NativeQuestionWindowContractTests.Voice.cs)).

Only the exact question schema accepts a reply: a complete option label,
one-based option number / `option N`, or a permitted bounded text answer.
Yes/No are accepted only when that schema permits them; the local-version
question instead requires **Show local version** or its option number.
Proposal/approval questions are refused by this voice path. A mismatch reports
no answer and cannot become a command, tool request, approval, composer input,
session switch or answer to another question.

Answer, cancellation (including external cancellation of the original waiting
task), timeout, expiry, edits, foreground/presenter/session or
control changes, mute/listening disable, privacy/ownership loss, call/device/
topology changes, recognition/playback failure and app close retire the target,
invalidate delayed generations and release capture. Afterwards the microphone
is closed; ordinary explicit PTT readiness may remain, never ambient listening.
Audio and rejected/raw transcripts are not persisted or logged, sent to a model
or network, or added to telemetry. An accepted schema-valid structured answer
uses the existing question record and typed audit transaction, not a new
transcript archive. Deterministic fake-platform tests establish this bounded
implementation; they do not claim wake/acoustic or installed qualification.

The configured [display / PTT command-prefix name](settings-appearance-and-voice.md#assistant-display--ptt-command-prefix-name)
is not a production wake profile. Native Apply/reset and exact
`list assistant settings`, `get/set/reset assistant.name` share typed audited
configuration. A name change closes and retires the old capture/grammar and
queued transcript/completion generations, including session/artifact prefixes.
It never replays a turn, reopens capture or releases a run hold. Explicitly
enable listening, then start a new PTT with the current prefix.
Invalid saved names disable prefix/capture with visible native/unprefixed
recovery. Failed new grammar startup does not restore an old prefix. Original
voice set/reset remains denied during protected/unknown calls. No custom wake
assets, enrollment, acoustic validation or download is implemented.

A result that arrives during microphone startup is staged as one bounded
transcript until the application acknowledges that exact activation generation.
Empty/timeout completion closes the recording and reports that no command was
heard; it does not authorize a late transcript or a new activation.
Releasing PTT while the microphone is still opening cancels that activation.
A late native open or callback cannot restore it. Exit/disposal retires the
activation before accepting any already queued command or completion.

**Settings > Calls** now provides manual protection for this run. Default
protected-call output, previews and approval readbacks are visual-only; pending
speech is invalidated before UI work and is never replayed on clearance.
Automatic detection remains unavailable. Saved activation preferences remain
independent from output and consent. Protected calls reject voice-originated
voice/in-call option writes and manual clear/reset; a later UI confirmation
cannot relabel them. Initiate a new Settings change instead. Status, stop speech,
disable listening and cancellation remain usable. New call-protection
downgrades and call-wide temporary exceptions remain unavailable. The separate
[current-response speak-once review](responses-and-calls.md#speak-one-current-response-during-call-protection)
requires fresh local UI review and separate confirmation; it changes no preference.
See [manual call behavior](responses-and-calls.md#manual-call-mode-and-call-settings).

Kora stops capture when:

- you disable listening;
- Kora exits;
- Windows reports lock (including Win+L/idle lock), disconnect or unknown state;
- Windows suspends;
- microphone permission or the selected endpoint is lost;
- detected-call policy disables voice activation; or
- capture fails.

Windows session, power and endpoint notifications are already observed externally.
Microphone permission also has a one-second polling fallback; it is not detected
only at startup. Unknown session/permission and failed observation fail closed.
Negative session notifications close input/output before slower device requery.
The polling interval is not a guarantee of native detection or release latency;
complete Windows-transition, routing and hardware acceptance is still outstanding.

If Windows reports microphone access as blocked, enable **Microphone access**
and **Let desktop apps access your microphone** in **Settings > Privacy &
security > Microphone**. If access is allowed but listening remains paused,
check the Voice activation status; Kora also blocks automatic capture when
Windows reports the current session as locked or the interactive input desktop
is unavailable. If Kora starts while Windows is locked, it shows that listening
is paused and starts listening when you unlock, once the same checks pass.

Unlock, resume, restored permission, hot-plug and refreshed/replaced devices
never release a current-run recovery hold. Use **Enable listening** explicitly.
Changing the assistant name invalidates current capture; enable listening again.
An ordinary restart uses its own saved consent and fresh gates, not old audio.

The legacy model-action approval phrases and review controls are retired.
Unmatched requests outside the session conversation route reject without
starting speech or inference; session questions retain their separate admission
([host routing](../src/Kora.Application/ViewModels/MainViewModel.cs),
[exact approvals](settings.md#permission-grants)).

## Speech providers

Kora always includes the **Windows** provider. It uses installed SAPI voices and
does not require a model, account, or network connection.

**Kokoro** is an optional local neural provider. Its inference support is part
of Kora, but its model and voices are not installed or downloaded by default.
To enable it:

1. Open **Settings > Speech & audio**.
2. Review **Kokoro** under **Speech provider assets (review only)**.
3. Select **Download**.
4. Leave Kora running while it downloads, verifies, installs, and prepares
   approximately 219 MiB of assets.
5. Choose an installed Kokoro voice under **Speech voice**, identified by
   `provider / ID`. Choosing the voice also selects its provider.

Kora pins the asset version, size, and SHA-256 digest. An incomplete, modified,
or unexpected download is rejected rather than activated. After preparation,
Kokoro's voices become selectable immediately without an application restart. Synthesis
then runs on this device and continues to use the selected Windows audio output.

The voice picker lists all installed voices matching the profile language without
loading their embedding data. Speech and previews load only the requested voice,
retain it for repeated use, and replace it when another voice is requested. Trying
another voice in Settings reuses the same loaded neural model; returning to a
previous voice reloads that voice's data rather than retaining every tried voice.
After eligible startup and speech selection changes, Kora prepares the installed,
selected Kokoro model, voice, and language processing in the background. Preparation
does not download assets, synthesize speech, play audio, or open the microphone.
Settings shows preparation progress or an explicit failure; Preview can retry a
failed preparation through the ordinary speech path. A preview requested before
preparation finishes still waits for the outstanding work. Preparation does not
eliminate normal inference latency.

Unknown or ineligible ownership/session state does not start preparation. Privacy
closure, protected call output, selection changes, asset operations, and exit retire
pending preparation. Already-running native initialization is joined before removal
or exit; handoff remains unavailable until resource quiescence. Diagnostic phase
timings distinguish voice loading, model loading, language preparation, and synthesis
without recording speech text, voice identifiers, or asset paths.

Selecting a provider that still needs to be downloaded does not interrupt the
working speech provider. Kora continues using the current installed voice for
download results and failures. A successful installation does not silently
change the saved provider or active voice; selection is a separate explicit
configuration operation.

Use **Remove downloaded model** to delete the optional assets. This leaves the
Windows provider intact.

## Speech voice selection

Kora never silently downloads or substitutes a provider or voice. Without a
saved voice choice it uses the selected provider's advertised default.
The **Speech voice** selector combines ready voices from all installed providers;
there is no separate provider selection in that card. The card's top-right cog
menu offers **Reset speech voice**, which
keeps the current provider and restores only its advertised compatible default.
For Windows that default ranks installed Windows voices in this order:

1. female voice matching the exact Windows profile locale;
2. female voice from the same language family;
3. male voice matching the exact locale;
4. male voice from the same language family;
5. compatible neutral voice;
6. compatible voice with unspecified gender.

Kokoro voice choices match the current Windows profile UI language, ignoring
regional culture: an English profile can choose both US and UK English voices,
for example. Windows voice choices are unchanged. If Kokoro has no matching
voices, none are offered. A saved Kokoro voice outside the profile language is
unavailable, not replaced; choose a matching installed voice explicitly.

Kora does not automatically select an unrelated language. An explicit voice
selection is stored locally and remains selected while that voice is available.
The provider/voice pair is persisted atomically. Qualified choices select that
exact installed pair; an unqualified voice ID must be unique. A provider with
no compatible advertised default can still be selected by choosing an exact
installed voice. Missing selected assets and malformed/unknown saved state are
explicitly unavailable and require selection/reset or repair and refresh.
No different voice is used while recovery is pending.

If the Windows provider has no voice, install a Windows text-to-speech voice
through Windows Settings. If Kokoro is selected but absent, download it from
Kora Settings. Typed commands and visual output continue to work.

### Review an installed voice suggestion

Supply an exact already installed `provider / voice ID` when asking an eligible model for a future speech choice. Its entire answer must be `set speech.voice to <provider / voice ID>`. In either Sessions conversation size, choose **Review setting suggestion...** on that exact successful answer ([shared review](../src/Kora/RegisteredSettings/SessionsViewModel.RegisteredSettings.cs)).

Review both current/proposed provider and voice, saved/default provenance, shared device-local scope and next-operation timing. Separately choose **Confirm exact setting change** or **Cancel setting review**.
Exact typed or current-name activated voice uses `review installed voice suggestion`, then `confirm installed voice change` or `cancel installed voice review` ([commands](../src/Kora.Application/Configuration/InstalledSpeechVoiceSuggestionCommand.cs)).

Review expires after 60 seconds. Changed answers, settings, installed choices, private control or call admission require fresh review. Original voice-channel restrictions survive later native confirmation.
Saving checks the exact persisted/current pair; only a separately requested next eligible ordinary speech operation uses it. Review/save never synthesize or replay the suggestion, install assets or qualify an unavailable adapter ([review and readback](../src/Kora.Application/Configuration/InstalledSpeechVoiceSuggestionReview.cs)).

Select an installed voice and available output, then select **Preview** to test
that explicit choice. Preview is disabled when no voice is selected and
revalidates both selections before playback. There is no retained substitute
voice for a missing saved choice. No ambient recognizer
runs during playback. Push-to-talk stops Kora playback before opening command
capture. The existing [native speech controls and exact stop command](commands-tasks.md#stop-speech-playback)
remain available; Stop speaking is not a tray entry. Exit also stops active playback before host teardown. Acoustic
playback rejection for a future production wake pipeline still requires
separate real-hardware proof.

## Ordinary spoken summary caps

**Settings > Speech & audio > Spoken summary limits** and exact
`speech.summary-sentences` / `speech.summary-words` commands share device-local
caps: **1-3 sentences / 1-80 words**, default **3 / 80**.
The complete ordinary result, including spoken title and warnings, must fit
both. Over-cap text is not truncated or paraphrased: speech is withheld with
truthful full visual recovery. No additional model call is made.
Exact approval/proposal readback and required questions/options retain their
existing mandatory bounds; these caps are not permission to shorten them.
Provider/voice, System/pinned output, consent and call/privacy rules are
unchanged. Changes invalidate pending speech; no reset or clearance replays it.
See [exact counting, commands and recovery](settings-appearance-and-voice.md#spoken-summary-limits).

## Audio output selection

The separate [device-default response mode](settings-appearance-and-voice.md#device-default) has
shared native and exact typed/activated get/set/reset/discovery for Hybrid,
VoiceOnly and VisualOnly only. It does not change endpoints, speech choices,
capture, gain or Windows mixer settings. Task/queue and call/privacy suppression
retain precedence. Save/reset retires stale Kora output without autoplay/replay;
required complete visual warnings/questions/approvals and interrupted responses
remain visible even in VoiceOnly. Invalid storage/evidence requires explicit
inspection/recovery, not a silent default.

The audio output list contains:

- **System** - follows the live Windows multimedia-default output;
- each active Windows render endpoint - displays an existing exact saved pin.

Refresh metadata, choose an exact presented endpoint, and explicitly save; reset
selects System and removes only Kora's override. Native Settings and exact
`list output settings` / get/status/set/reset `speech.output-device` commands
share persisted host session/generation admission, original-channel call/privacy
gates and audited atomic persistence. Neither draft selection nor save/reset
starts audio or changes Windows defaults, global mute/volume, microphone consent,
provider/voice or summary settings. Stale choices/evidence failures require
explicit recovery, not substituted endpoints or replay. Full visual recovery is
mandatory for missing/muted/zero-volume/open/playback failure; acoustic audibility
and full R10/native audio acceptance are not claimed.

System resolves the current multimedia default for each fresh eligible request.
Changed output metadata retires stale queued/in-flight Kora output without replay;
the underlying System WASAPI route follows Windows routing, not a saved endpoint pin.
Named endpoint selections remain pinned, even when Windows defaults or unrelated
devices change. A missing or muted effective output stops speech without replay;
subsequent eligible speech resolves the selected endpoint. A pinned endpoint is
never silently replaced.
An observed unavailable System output invalidates active speech before queued
endpoint refresh. Loss of the Windows default does not stop an available pinned
output. Restoring output availability does not replay retired speech.

## Mute and playback failures

Kora treats these conditions as unavailable speech output:

- no active selected endpoint;
- no Windows default while System is selected;
- removed or disabled pinned endpoint;
- Windows software mute;
- Windows endpoint volume of zero;
- endpoint-open failure; or
- playback failure.

Kora does not change global Windows mute or volume. It displays the response as
text instead.

Windows cannot reliably detect every physical failure. Speakers may be powered
off, disconnected after an analog output, or muted by hardware without Windows
reporting it.

## Bounds and validation boundary

Activated PCM and transcript handling are bounded and generation-tagged.
Privacy closure invalidates input/output before asynchronous UI recovery;
old opens, samples and transcripts cannot re-enable or dispatch. Audio is
memory-only and cleared on closure, not logged or saved.

Audio failures at UI and host boundaries are logged and shown without escaping
through the desktop dispatcher. Native recognition cleanup and lifecycle-lock
acquisition have hard deadlines. If Kora cannot confirm cleanup, voice remains
disabled and the UI requires restart rather than claiming that capture is safe
to reuse. Exit still enters controlled host shutdown so an unconfirmed cleanup
can retain the unclean-owner marker instead of reporting a clean handoff.
Audio synthesis/playback and provider disposal do not depend on Avalonia's UI
synchronization context. Output invalidation never stops WASAPI while holding
the completion-state lock, so Exit and privacy closure remain responsive even
while speech is playing.

Locking Windows, losing microphone permission or changing devices can stop
capture and clear private presentation. If Kora cannot confirm release of audio
resources, voice stays disabled and requires the displayed recovery action.
Do not treat a device reappearing as permission to resume listening.

### R03 validation evidence

For contributors investigating device-specific behavior, the
[validation register](../Design/Deferred_Validation.md#r03-windows-ownership-and-audio-privacy)
and [historical records](../Design/Archive/Deferred_Validation_2026-10-11.md#r03-windows-ownership-and-audio-privacy)
describe what was and was not checked. They do not make hands-free activation,
literal dictation or an unavailable speech profile usable.
