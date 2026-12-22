# Local Speech Input

Status: product direction approved on 2026-10-22; span-end-capable local wake
component approved on 2026-10-28. The native/command implementation is present;
exact-profile enablement and acoustic qualification remain open.

Related: [activation names](Activation_Name.md),
[voice settings](User_Configuration.md#1-voice-input-and-activation),
[wake privacy](Security_Data_Flows.md#wake-listening-privacy),
[speaker privacy](Security_Data_Flows.md#shared-space-privacy-and-optional-speaker-verification),
and [speech acceptance](Acceptance_Criteria.md#configurable-local-speech-input-gate).

## Approved Outcome and Scope

Advance the approved [voice interaction outcome](MVP_Scope.md#product-admission-and-realignment):
the user says the configured name and a command without a compulsory pause,
receives timely capture feedback, and completes the existing reviewed operation.
Equivalent PTT, typed and native recovery remain available. The user can choose
qualified local speech options appropriate to their voice, microphone and
hardware rather than accepting one accuracy/resource trade-off.

The host owns microphone lifetime, input admission and shared settings because
they cross every command and permission boundary. They are not individual
tool/skill responsibilities. Speech components produce observations and final
text, never action authority. Existing text parsing, intent handling, tool
routing, confirmations, grants, audit and reasoning-provider admission remain
unchanged.

Hosted speech input, continuous general transcription, automatic cloud
fallback, command rewriting, mandatory biometrics and continuous large-model
training are excluded. The discussion does not approve a blanket owner-only
command mode; expanding speaker restrictions beyond existing selected
output/approval policy needs a separate product decision.

## Current Implementation Boundary

The device-local Automatic voice replies setting covers one exact confirm/cancel
capture after a completed D9 command-review readback. Each caller explicitly
opts in; no reply is a confirmation until the original review's own currentness,
channel and audit path admits it. Unmatched speech is not dispatched or sent to
a model. Consent, privacy, ownership, protected-call and speech-output gates remain
mandatory ([single-reply owner](../src/Kora.Application/ViewModels/MainViewModel.ConfirmationReplies.cs),
[behavioral regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ConfirmationReplies.cs)).

The [ordinary D13 admission](Acceptance_Criteria.md#ordinary-capability-admission---d13)
offers the prepared native Kora-name profile in every build (the former
Development Preview Wake capability was removed) without claiming acoustic
qualification. It uses the same compiled asset inventory, dictionary mapping,
keyword threshold, WASAPI/command endpoint, generation/source fences and
joined capture owner. Independent microphone consent and actual profile/name
selection remain required. Users turn it on with the single **Listen for "Kora"**
setting beside Microphone and its separate listening permission. The old
readiness-only Listening checkbox is not a second automatic-listening control.
The existing setup disclosure/consent and audited profile route prepare the data
the first time and select the explicit wake mode; with listening permission the
same operation requests a checked start. Complete asset verification is required
in the current host, including after restart. Saved desired wake intent and the
compatible setup offer are independent of effective verified capture: startup
verification must run even while the effective profile is unavailable, and
application initialization joins it before automatic admission. Startup never
downloads, selects another profile or grants consent. Removal or failed reverification closes
capture admission; privacy/lock/ownership/call/hold gates retire the capture and
cannot renew an earlier generation. Playback capture remains unavailable
([setup](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs),
[regressions](../tests/Kora.Windows.IntegrationTests/Audio/HandsFreeSetupTests.cs)).

If turning on **Listen for "Kora"** fails, its status distinguishes speech-data checks from an unconfirmed listening choice; neither is proof that capture started. The error's inline **Open diagnostics** link, or **View diagnostic records** in that setting's cog menu, opens the existing native Diagnostics view for the exact failed operation. When the host recorded the related profile-selection request, **View listening-choice details** reads that request’s typed diagnostic audit projection; **View setup records** returns to the original operation’s diagnostics. Each explicit read keeps the existing page bounds and privacy, ownership and native-presentation checks. Missing or incomplete records stay explicit. Opening records never retries setup, changes permissions, starts capture or sends records elsewhere.

The desktop [voice composition](../src/Kora/VoiceInputComposition.cs) shares one
host lifecycle across recognition, activated input and profile switching. It
borrows the DI-owned [Windows recognition service](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.cs)
for explicitly activated capture. Its [factory](../src/Kora.Windows/Audio/WindowsActivatedCaptureFactory.cs)
selects an installed English `System.Speech` recognizer, loads command choices
and a dictation grammar, and feeds local WASAPI/NAudio PCM into it.
The [service](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.cs)
reports ambient listening unavailable. A dictation grammar alone does not
qualify literal composer dictation; that has its own
[capture contract](../src/Kora.Core/Voice/IActivatedVoiceRecognitionService.cs).

Performance profiles, speaker learning and enrolled verification described
below are not delivered by this increment. A selected local reasoning model
or Kokoro output voice is not a speech-input provider. Source presence is not
runtime readiness.

The mode-independent [hands-free host lifecycle](../src/Kora.Application/Voice/HandsFreeVoiceRecognitionService.cs)
defines wake-only processing, generation-bound command capture, joined resource
release, existing governed text dispatch and fresh-policy re-arm. Its
[platform seam](../src/Kora.Core/Voice/IHandsFreeAudioSession.cs) separates wake
observation from command-only transcription; the
[pre-roll buffer](../src/Kora.Core/Voice/WakeAudioBuffer.cs) retains at most two
seconds and consumes only the exact post-name interval. These contracts and
deterministic fakes alone do not establish acoustic accuracy.
The [Windows stage](../src/Kora.Windows/Audio/WindowsHandsFreeAudioStage.cs)
now owns a real local native keyword-span path and command-only PCM consumer.
Its [host-owned release catalogue](../src/Kora.Windows/Audio/HandsFreeNativeProfileCatalogue.cs)
now binds a bundled, exact Windows x64 PocketSphinx library and an explicitly
prepared optional data package. Settings and optional installer assistance share
the [preparation offer](../src/Kora.Windows/Audio/HandsFreeSetupCatalogue.cs)
and existing speech-component service/store. Preparation verifies bytes and
the inert production asset binder; it does not load native code or execute a
model. The profile offers only **Kora** under D13 admission, not by
name/acoustic or playback-exclusion evidence. No microphone consent, profile
selection or capture readiness is inferred from preparation.

The keyword likelihood-ratio cutoff is compiled per-profile host metadata.
The [native adapter](../src/Kora.Windows/Audio/PocketSphinxKeywordDetector.cs)
sets it explicitly and rejects an effective-value mismatch. It is finite and
positive, not a probability capped at one. The default-name candidate and
separately selected [offline evaluation](../tests/Kora.Windows.IntegrationTests/Audio/README.md)
share `1e30`; source inclusion and a small generated corpus do not qualify
physical recall, false-activation rate, playback safety or production capture.

### Admitted wake utterance routing (source-only)

The [host lifecycle](../src/Kora.Application/Voice/HandsFreeVoiceRecognitionService.cs) mints ephemeral, single-utterance evidence only after valid wake/span capture and confirmed physical closure/join. The [event contract](../src/Kora.Core/Voice/VoiceTranscriptEventArgs.cs) carries it without serialization; implementing its portable interface or copying its values cannot grant activation.

The [consumer](../src/Kora.Application/ViewModels/MainViewModel.HandsFreeVoice.cs) uses the bound producer's exact event and host-request references once. Live name/profile/device, consent/privacy, call/owner, input and foreground-conversation observations remain required; retirement cannot renew that evidence ([producer validation](../src/Kora.Application/Voice/HandsFreeVoiceRecognitionService.cs)).

Wake admission binds both the voice-owner and call/control-owner binding revisions. Replacing an owner with another currently eligible binding retires the original utterance even when numeric call-policy and owner revisions are unchanged. The same admission check fences capture, physical closure, queued dispatch, destination review and terminal answer retention; replacement authority cannot renew earlier input.

The assistant-name configuration revision is part of that same admission, even when the name text is unchanged. Name/profile cutover cannot renew an earlier wake, and original capture and speech-output resources still require their physical joins before replacement work.

Ambient admission does not bind unsent composer text. At the validated native wake span, the host captures that utterance's composer revision before releasing wake or accepting subsequent PCM; changes after activation retire capture/evidence. Typing before wake neither retires ambient readiness nor causes transcription ([native boundary](../src/Kora.Windows/Audio/WindowsHandsFreeAudioSession.cs), [host binding](../src/Kora.Core/Voice/HandsFreeAudioBinding.cs)).

Host admission and capture-owner observations run outside the hands-free state lock, so speech-profile status can retain its authoritative configuration lock without reversing capture's lock order. The host rechecks the exact admission instance, wake phase, generation, retirement/disposal and cancellation under its state lock after observation; an idle snapshot cannot authorize a subsequently activated utterance. Activation callbacks and state notifications also run outside that lock. Profile switching keeps its existing exclusive runtime lease and joined retirement; capture closure still joins the native PCM owner before dispatch.

Voice-originated advice and destination reviews are shown without activating their window or moving keyboard focus. Switching focus or working in another application does not retire a captured voice review or its wake evidence. Clicking a review can activate its window normally. The [foreground owner](../src/Kora/SessionsPresentationOwner.Foreground.cs) separates foreground selection from captured resource validity: hidden/replaced source presentation, changed target session/generation/metadata, privacy, lock, ownership, call/owner binding, name/profile, expiry and cancellation still retire the original operation without substitution. Typed and LocalUi review activation and focus-bound admission remain unchanged; their [native routing presentation lease](../src/Kora/SessionRouting/SessionRoutingPresentationLease.cs) retains only its existing bounded owned-window focus transfers. No focus exemption grants new listening, session or submission authority ([routing owner](../src/Kora/SessionRouting/SessionRoutingController.cs)).

For an ordinary unmatched request, [conversation routing](../src/Kora.Application/ViewModels/MainViewModel.SessionRouting.cs) keeps the post-wake body unchanged, including semantic occurrences of the configured name. It uses existing destination review, original ActivatedVoice provenance and model/session/source admission. Missing routing composition refuses without legacy inference fallback ([dispatcher](../src/Kora.Application/ViewModels/MainViewModel.cs)).

This evidence satisfies only ordinary request activation. Exact static commands, Stop/Disable listening priority, pending questions and approval/channel rules are unchanged; generic voice still requires its existing literal prefix ([dispatcher](../src/Kora.Application/ViewModels/MainViewModel.cs), [command matching](../src/Kora.Core/Commands/BuiltInCommandRouter.cs)).

The [service regressions](../tests/Kora.Application.UnitTests/Voice/HandsFreeVoiceRecognitionServiceTests.Activation.cs), [admission concurrency regressions](../tests/Kora.Application.UnitTests/Voice/HandsFreeVoiceRecognitionServiceTests.AdmissionConcurrency.cs), [consumer/model regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.AdmittedWakeConversation.cs) and [native PCM/routing regressions](../tests/Kora.Windows.IntegrationTests/SessionRoutingTests.AdmittedWake.cs) exercise deterministic implementation behavior. The native cases use synthetic PCM, keyword/recognizer/model and headless focus notifications with the actual Windows PCM owner, foreground session owner, advice/destination windows and governed conversation/model route; they cover compact/expanded answers, unchanged ordinary text, idle typing, post-activation edits, physical join, source replacement and unrelated focus changes. Explicit barriers also cover real configuration-status reads overlapping PCM admission/activation, stale post-observation state, and Stop/disposal retaining ownership until paused PCM processing joins. Joined disposal clears the owned cancellation source before later invalidation can observe it. These fixtures are not acoustic, hardware, provider or installed qualification. No native profile, configured name, model or production listening is enabled by this source increment.

The [end-to-end native scenarios](../tests/Kora.Windows.IntegrationTests/SessionRoutingTests.EndToEnd.cs) compose nonforeground wake, inferred destination, nonactivated review, spoken readback/send, a real host-dispatched read-only version tool, and retained model output. They separately present a same-session Kora host-operation card through real authorization and answer it with **Kora, approve once**.

That card is not model-produced. Spoken answers for model web/MCP cards belong to a separate increment. After joining microphone shutdown, explicit selected-answer reading plays the exact retained brief through synthetic speech.
The companion named **Approve all** scenario verifies readback, automatic submission, original voice text and exact automatic-approval audit. These are deterministic I evidence, not hardware, acoustic or model qualification ([scenarios](../tests/Kora.Windows.IntegrationTests/SessionRoutingTests.EndToEnd.cs)).

### Exact retained-playback wake interruption (source-only)

The [interruption capture owner](../src/Kora.Application/Voice/WakeSpeechInterruptionCapture.cs)
and [host binding](../src/Kora.Application/ViewModels/MainViewModel.SpeechInterruption.cs)
implement one wake-activated **stop speaking** request against the original
foreground retained-answer playback. This is not general command barge-in or
interruption of arbitrary TTS. The host freezes playback/session and input
admission before opening; changed admission or lost qualification permanently
retires the attempt. Other recognized text is discarded, never dispatched to
commands, models, questions or approvals.

The [platform contract](../src/Kora.Core/Voice/IHandsFreeAudioStage.cs)
separates `SupportsSpeechInterruption` / `OpenSpeechInterruptionAsync` from
ordinary no-playback wake capture. Both default to unavailable, with no fallback
to `OpenAsync`. The [Windows adapter](../src/Kora.Windows/Audio/WindowsPlaybackDiscrimination.cs)
uses communications-mode capture against an explicit render-endpoint AEC reference,
with effect and endpoint observations separate from exact name/profile/device-pair
qualification. Reference-control availability alone is not discrimination evidence.
Its compiled qualification inventory is empty: ordinary builds and Development
Preview therefore keep this path unavailable, without opening native capture.

The [generation contract](../src/Kora.Core/Voice/IPlaybackDiscrimination.cs) reports
current availability and permanent loss. The adapter forwards only processed PCM,
without deleting or inserting intervals; invalid timestamps, discontinuities,
changed effects/endpoints or lost admission retire the generation. The
[PCM owner](../src/Kora.Windows/Audio/WindowsHandsFreeAudioSession.cs) revalidates
discrimination through wake detection, command capture and final acceptance,
clears queued PCM on loss and joins capture before releasing its dependent assets.
The [shared opener](../src/Kora.Windows/Audio/WindowsActivatedCaptureFactory.cs)
retains privacy/device admission, post-await revalidation and failed-open cleanup.

The shared voice owner excludes competing capture and profile initialization.
Stop/profile retirement joins physical capture; failed release retains ownership.
The [interruption owner](../src/Kora.Application/Voice/WakeSpeechInterruptionCapture.cs)
rejects loss even while physical close is pending. Successful cleanup releases
capture ownership without treating the rejected interruption as successful.
Only a current final from the original generation can reach the existing
audited exact-session interruption action, after capture has physically joined.
The action rechecks admission after its requested audit, cancels only the
original playback and joins output before reporting success. Playback shutdown
releases a playback-only receipt before joining the interruption callback,
avoiding a mutual wait. The full read-operation receipt remains pending until
capture cleanup finishes, so host disposal cannot return early. Eligible
ordinary wake listening can resume only after capture cleanup.

The [capture regressions](../tests/Kora.Application.UnitTests/Voice/HandsFreeVoiceRecognitionServiceTests.SpeechInterruption.cs)
and [host regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.WakeSpeechInterruption.cs)
use deterministic adapters. Native discrimination, actual acoustic/playback
measurements, exact name/profile admission and installed qualification remain
outstanding. Production names, listening availability and consent are unchanged.
The [Windows adapter regressions](../tests/Kora.Windows.IntegrationTests/Audio/WindowsPlaybackDiscriminationTests.cs)
and [PCM lifecycle regressions](../tests/Kora.Windows.IntegrationTests/Audio/HandsFreeNativePipelineTests.cs)
use synthetic processed PCM and platform observations; they do not establish that
an installed driver suppresses playback or qualify any hardware/profile.

### Approved development direction and remaining admission evidence

The [opt-in conversational reply increment](Interaction_And_Sessions.md#opt-in-exact-playback-conversational-replies) reuses the existing local question recognizer only after successful exact foreground question playback.
Its saved default-off preference does not select or qualify a speech profile, enable ambient wake or grant microphone consent. Explicit native question voice controls remain independent ([host routing](../src/Kora.Application/ViewModels/MainViewModel.QuestionVoice.cs)).

On 2026-10-24 the product owner approved local CPU sherpa-onnx keyword spotting,
initially English configured names, a narrow Windows native adapter, Silero VAD,
existing activated-only Windows ASR and conservative no-barge-in playback
exclusion. This is development direction, not deployment, capture or download
approval. Unsupported names, unknown playback and missing qualification remain
unavailable; no hidden default-name alias or hosted fallback is permitted.

Source inspection establishes only these bounded facts:

- sherpa-onnx tag `v1.13.8` resolves to
  `11afbd009a7f8c08f4bcf2fc1b265d0df4670fbf`; its
  [source licence](https://github.com/k2-fsa/sherpa-onnx/blob/v1.13.8/LICENSE)
  is Apache-2.0. The versioned NuGet pages for
  [managed bindings](https://www.nuget.org/packages/org.k2fsa.sherpa.onnx/1.13.8),
  [Windows x64](https://www.nuget.org/packages/org.k2fsa.sherpa.onnx.runtime.win-x64/1.13.8)
  and [Windows x86](https://www.nuget.org/packages/org.k2fsa.sherpa.onnx.runtime.win-x86/1.13.8)
  display Apache-2.0. Package payloads, native dependencies and hashes have not
  been admitted by this implementation.
- Silero tag `v6.2` has an
  [MIT licence](https://github.com/snakers4/silero-vad/blob/v6.2/LICENSE).
  This is not evidence for an arbitrary ONNX export or third-party redistribution;
  the exact VAD bytes and provenance still require admission.
- The historical sherpa candidate English model is documented as
  [sherpa-onnx-kws-zipformer-gigaspeech-3.3M-2024-01-01](https://k2-fsa.github.io/sherpa/onnx/kws/pretrained_models/index.html#sherpa-onnx-kws-zipformer-gigaspeech-3-3m-2024-01-01-english).
  Its exact model licence, redistribution terms and digest are **not verified**.
  Engine/package licences must not be substituted for model licensing.
- The pinned [C# keyword result](https://github.com/k2-fsa/sherpa-onnx/blob/v1.13.8/scripts/dotnet/KeywordResult.cs)
  exposes the keyword, not a timing boundary. The
  [native result](https://github.com/k2-fsa/sherpa-onnx/blob/v1.13.8/sherpa-onnx/c-api/c-api.h)
  includes token timestamps and start time, but does not establish an exclusive
  wake end. A last-token timestamp, detection callback time or arbitrary padding
  cannot supply the required boundary. Decoder population records token emission
  frames, not word/name ends; it does not qualify this operation. Synthetic
  sample-boundary tests verify the host contract, not acoustic alignment.

### Span-end implementation decision - 2026-10-28

The product owner approved a local span-end-capable wake/alignment component
after the sherpa limitation was established, preserving no compulsory pause,
no ambient general transcription and all existing host authority. The selected
implementation is CPU PocketSphinx **v5.1.1**, official commit
`511126b492dcb267cf30d49d631946d7b61a9530`, in **single-keyphrase search**, not
ambient language-model or dictation search. This supersedes sherpa as the
proposed wake producer; it does not select a new general ASR product.

The pinned [segment contract](https://github.com/cmusphinx/pocketsphinx/blob/511126b492dcb267cf30d49d631946d7b61a9530/include/pocketsphinx.h#L967)
explicitly defines inclusive first/last active segment frames.
[Keyphrase search](https://github.com/cmusphinx/pocketsphinx/blob/511126b492dcb267cf30d49d631946d7b61a9530/src/kws_search.c#L282)
populates the entire matched phrase's first/last frame from final-phone HMM
history, and its segment iterator copies that span. Reporting delay controls
when the stored span becomes observable, not its end.
The [frontend clock](https://github.com/cmusphinx/pocketsphinx/blob/511126b492dcb267cf30d49d631946d7b61a9530/src/fe/fe_interface.c#L234)
is fixed and checked at 16 kHz / 100 frames per second. A fresh decoder and
utterance receive every original mono PCM sample in each host generation:
the exclusive command start is **`checked((lastFrame + 1L) * 160)`**.
The upstream [time formatter](https://github.com/cmusphinx/pocketsphinx/blob/511126b492dcb267cf30d49d631946d7b61a9530/programs/pocketsphinx_main.c#L118)
independently uses the same inclusive-frame duration convention. No callback,
last-token start, silence endpoint, window padding or reporting-delay padding
is used as a name end. This deterministic API mapping is not a claim that a
particular acoustic model always places the boundary accurately.

The [typed C-ABI detector](../src/Kora.Windows/Audio/PocketSphinxKeywordDetector.cs)
disables the native default log sink, explicitly disables alternative searches
and dump paths, checks the effective clock, and owns config/decoder/library
lifetimes. Windows C `long` parameters are 32-bit. The
[pinned configuration API](https://github.com/cmusphinx/pocketsphinx/blob/511126b492dcb267cf30d49d631946d7b61a9530/include/pocketsphinx.h)
uses integer accessors for the 16000-Hz sample rate and 100-fps frame rate;
the adapter verifies both exact values before starting an utterance. This
native configuration check is not acoustic qualification. The
[asset binder](../src/Kora.Windows/Audio/HandsFreeNativeProfile.cs)
requires compiled host metadata, complete size/SHA-256 identities, exact
supported English names, non-reparse paths and closed model/native inventories;
it holds verified file handles until native resources have joined. Editable
JSON, installed/fake platform availability and an arbitrary model directory
cannot grant qualification. The [bundled native provenance](../src/Kora.Windows/Audio/Native/README.md)
records the frozen source-built DLL and its KERNEL32-only import closure.
The preparation catalogue pins the official en-US acoustic files, CMU dictionary,
Silero ONNX and their separate notices/size/SHA-256 identities. Native code is
delivered with Kora, never installed as an optional data download.

One [WASAPI owner](../src/Kora.Windows/Audio/HandsFreeMicrophone.cs) feeds the
bounded volatile ring and keyword detector. Subsequent discontinuities or
unknown sample timing fail closed; initial packet origin starts the fresh
generation. The [session](../src/Kora.Windows/Audio/WindowsHandsFreeAudioSession.cs)
allocates no general recognizer before a valid name span. It consumes only
post-name pre-roll and subsequent bounded command PCM into the existing
`System.Speech` recognizer/grammar helper, **without opening a second microphone**.
[Silero endpointing](../src/Kora.Windows/Audio/SileroCommandEndpoint.cs) retains
the approved v6.2 direction, pinned to
`be95df9152c0d7618fa1edfeb296fc3dae32376f` and its
[official ONNX wrapper](https://github.com/snakers4/silero-vad/blob/be95df9152c0d7618fa1edfeb296fc3dae32376f/src/silero_vad/utils_vad.py#L51):
512 samples at 16 kHz, 64 samples context, float state `[2,1,128]`, scalar
int64 sample rate. It processes command audio only, never determines the name
boundary, and ends speech after 800 ms silence or an empty activation after
four seconds. The command keeps the existing 60-second/4,096-character limits.

The host supplies a default-deny live callback for the exact consent, owner,
session/call/device/name/profile generation and no-playback admission. It is
checked before acquisition/start, on each callback and after native work.
Invalidation permanently retires the ring, clears/ends command PCM, rejects
late observations/finals, and retains ownership until microphone callbacks,
ignoring decoder/open/recognizer work, VAD and file leases have joined.
Session teardown releases resources in dependency order. A failed microphone,
command-recognizer, keyword-detector or VAD join retains the remaining native
resources and verified asset handles rather than disposing them in a `finally`.
PCM is cleared and late transcripts are rejected, but capture is not reported
quiescent. The existing setup owner holds that consumer Unavailable and denies
replacement capture or data mutation; repeated disposal observes the original
failed release rather than retrying uncertain native work. The
[failed-join regressions](../tests/Kora.Windows.IntegrationTests/Audio/HandsFreeNativePipelineTests.cs)
use deterministic platform fakes and do not qualify real wake or audio behavior.
The existing host closes capture **before** dispatching the final command into
the same governed operation and readable-result route used by typed/native
input. Wake detection alone performs no action or context acquisition.

Deterministic regressions exercise original chunk origins, inclusive/exclusive
mapping, no-pause command samples, forbidden preamble/name disclosure, stale or
expired boundaries, live admission/playback revocation, overflow, one final,
single use and ignoring native work/teardown. They execute no real model,
microphone or native keyword payload. Acoustic false
activation/boundary accuracy, echo/device playback exclusion and installed
resource qualification remain E/Q, and therefore production is **not enabled**
or advertised as a completed usable hands-free feature. Exact data preparation
is delivered separately through the [shared lifecycle](Environment_Setup.md#optional-local-speech-component-lifecycle).

## Processing and Data Boundaries

| Stage | Work and output | Lifetime and destination |
|---|---|---|
| Wake listening | Small local keyword detector for the supported configured name | Ambient samples reach only the local detector and existing bounded memory pre-roll; no general transcript |
| Activation admission | Bind the wake/PTT event to current host ownership, consent, device and generation | No context acquisition, action approval or model-reasoning call from activation alone |
| Command capture | Preserve immediate post-name words; local VAD/endpointing bounds speech | Only the admitted command interval reaches transcription; no unrelated ambient pre-roll |
| Optional speaker observations | Supported local checks for the explicitly selected protection | Host-only bounded confidence, not identity or permission |
| Transcription | Selected local ASR converts the eligible utterance to final text | No translation or LLM cleanup/rewrite by default; partial text cannot dispatch |
| Text admission | Recheck generation, ownership, privacy, selected protection and final-result validity | At most one final result enters the existing channel-appropriate text handler |
| Existing operation | Deterministic command or separately admitted reasoning request | Existing policy controls effects and any outgoing text/context |

The canonical [wake privacy rules](Security_Data_Flows.md#wake-listening-privacy)
own the two-second pre-roll cap, audio exclusions and clearing rules.
Preserve "Kora, open settings" without a pause, without transcribing the preceding
conversation. PTT enters command capture without requiring a wake name.
The response-window PTT control remains visible beside Submit. It is disabled
while the automatic wake listener owns input, but readiness without active wake
listening does not hide or disable an otherwise eligible held gesture. The
[call-time held exception](Call_Aware_Speech.md#default-behaviour)
does not enable automatic listening or change saved call settings.
Host-opened replies remain bound to their exact question/revision and cannot
become general commands or extend ambient transcription.

Explicit PTT owns the original gesture before awaiting prior prompt,
dictation, editor-reply or wake cleanup. Releasing a hold during that wait
retires it: cleanup remains joined, but its eventual completion cannot
open command capture or accept a transcript. A Response-window or global-shortcut
tap retains that original intent after key-up; lifecycle/privacy cancellation
still retires pending opening. Concurrent activation cannot replace
that pending owner. A fresh deliberate press after confirmed cleanup rechecks
ordinary consent, device, ownership, privacy and call policy; early release does
not change saved consent or listening preference. The existing five-second
native-open deadline remains independent of joined prior-input cleanup.
The [shared gesture owner](../src/Kora/PushToTalkButtonBinding.cs) treats presses
shorter than 300 milliseconds as taps and longer presses as holds. A second
press ends its tap capture without opening another one. The existing
[capture owner](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.cs)
retains speech-start expiry, trailing-silence endpoint and maximum duration
from `VoiceCaptureTiming`; no mode setting or listening authority is added.
Only the Response button/foreground shortcut and global shortcut opt in;
Customizations and dictation remain hold-only.
The [held-intent regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.PushToTalkPreparation.cs)
use deterministic capture barriers, not hardware or acoustic qualification.

The [shared response-window PTT regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.cs)
synchronize the rendered hit-test scene and prove the translated button point
hits that control or its visual descendant before real headless mouse down/up.
Keyboard, Enter, pointer release, focus loss, hide and close retain the same
host-owned consent and capture route. An explicit capture-end barrier separates
release requested from exactly-once physical quiescence. These fixtures do not
qualify a physical pointer, microphone or provider.

Explicit command interruption of a retained-answer reading captures the
foreground session and exact playback at PTT activation, not final recognition.
The host revalidates that immutable binding and original generation, joins
command capture, cancels only that playback and joins output before reporting
interruption. Other model work, dictation and question replies remain untouched.
`IActivatedVoiceRecognitionService.IsSpeechInterruptionAvailable` defaults to
false; the Windows adapter remains unqualified and cannot open concurrent
capture for this operation. Deterministic fakes prove this bounded implementation,
not acoustic enablement. Typed exact-session stop and native Cancel reading
remain recovery routes; unknown or stale targets never select current output.

Wake detection, VAD, speaker verification and ASR are separate capabilities:
speech presence is not a wake match; a wake match is not a speaker match; a
speaker match is not permission. If multiple voices overlap or a different
speaker follows a wake phrase, do not infer command-speaker continuity from the
wake word. An applicable selected protection must evaluate sufficient eligible
command audio or report uncertainty; no new ambient identification is allowed.

All speech stages run locally. Wake listening and transcription make zero
hosted inference requests and incur no hosted token/audio-duration charges.
They still consume local CPU/GPU, memory and power. Explicit asset acquisition
is separate consented setup, never ambient audio egress.
Enabling hosted command reasoning does not enable microphone transmission.
Only text/context from a separately admitted reasoning request may use that
provider under its existing policy. Local failure never selects hosted speech.

### Editor-targeted text admission

**Bounded activated-command implementation, not speech-profile qualification.** The
[foreground editor contract](Definition_Management.md#foreground-editor-voice-targeting)
allows the host to snapshot one eligible foreground Customizations editor at
admitted wake/PTT activation. The capture generation and original voice channel
stay bound to that instance/source/draft/component and host admission. Final
recognition or UI dispatch must not observe a different foreground window and
retarget the utterance. A background editor is not an implicit speech target.

This snapshot supplies routing context only. Local, tool-free interpretation
requires its own admitted, reviewed text/minimal-metadata disclosure; authoring
requires a separate complete draft/request disclosure and proposal review.
Neither wake detection, focus nor transcription grants those authorities.
Existing question/reply and literal-dictation capture retain exclusive ownership.
This adds no ambient transcription, ASR rewriting, hosted fallback or speech
profile qualification.

Ambiguous targeting asks one bounded addressed question. Retired, rejected or
unavailable editor input cannot become a session request or answer another
question; the [session routing exception](Interaction_And_Sessions.md#editor-targeting-precedence)
excludes automatic New session fallback. Focus/source/draft/capture or host
admission changes retire the snapshot, including late final results, without
revival on reacquisition. Host-owned modal handoffs preserve the original
binding rather than following arbitrary focus. Clarification and review use
native choices; this adds no spoken choice-answer capture or automatic session
handoff. Native text and existing exact commands remain recovery routes when
the selected speech/model capability is unavailable.

## Provider Choices and Selection

The installed Windows recognizer (`System.Speech`) is the default and only
selectable speech-to-text provider. It provides the grammar-capable comparison
baseline; availability depends on the installed recognizer. The candidates
below are not approved dependencies or measured Kora profiles. Pin code,
native runtime, model bytes, licence and supported environment separately
before offering a profile. Do not accept arbitrary model URLs, executable
extensions or loading roots through a settings/model request.

| Capability | Candidate and fit | Selection concern |
|---|---|---|
| Wake detection | [sherpa-onnx keyword spotting](https://k2-fsa.github.io/sherpa/onnx/kws/index.html) permits configured keywords without retraining | Evaluate custom names first; supported language/tokenization, false activation, latency and native integration still need proof |
| Wake detection | [openWakeWord](https://github.com/dscripka/openWakeWord) uses prepared wake models and can add voice-specific filters | Custom names need model preparation; code and included pretrained-model licences differ, including non-commercial model terms |
| Wake detection | [Porcupine](https://github.com/Picovoice/porcupine) provides dedicated keyword detection and Windows/.NET integration | Console-prepared custom profiles, access-key lifecycle, redistribution and local preparation must fit Kora policy; no exception is granted here |

Evaluate sherpa-onnx early for configurable-name fit, but retain the D-002
candidate comparison before selection. Supporting a display name does not prove
acoustic wake support; [activation-name validation](Activation_Name.md#production-wake-word-requirements)
remains authoritative. No silent default-name alias or engine fallback is added.
Handy's [speech pipeline](https://github.com/cjpais/Handy#how-it-works) is a useful
VAD/local-ASR reference, not a replacement for Kora's action admission.

### First additional local transcription profile (proposed)

The [D-002 selection proposal](Decision_Register.md#first-additional-local-transcription-profile---2026-12-22)
orders these options for English speech after activation. It does not change wake
selection, enable ambient transcription, or establish which engine is more
accurate on Kora commands.

| Option | Disposition and reason |
|---|---|
| Whisper.net `1.9.6` + Whisper `base.en` | **First candidate.** The [pinned Windows x64 CPU package and local decoding API](Dependency_Catalogue.md#proposed-local-transcription-dependency-pins) can read the English model from a local file and decode a bounded utterance after Kora endpointing. This isolates the recognizer change without adding a second segmenter. Decoder segments are not live action input. |
| sherpa-onnx `2.0.4` + offline Moonshine Tiny English int8 + Silero VAD | **Second candidate.** The [pinned .NET API](Dependency_Catalogue.md#proposed-local-transcription-dependency-pins) can segment incoming speech with VAD and decode each completed segment offline. This produces near-live results at segment boundaries, not incremental hypotheses from a stateful streaming model. Segment cuts, joining and trailing silence add variables to qualify. Never use it to retry the first profile's audio. |
| Moonshine Tiny Streaming English on sherpa-onnx `2.0.4` | **Retired.** The pinned .NET online configuration does not expose Moonshine. Offline decoding with VAD cannot run the stateful streaming model. |
| [NVIDIA Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) | **Comparison only.** The pinned Whisper.net release also exposes Parakeet, but that is a separate engine, runtime and weights. Published throughput does not establish the resource fit of its converted model on D-007 Windows CPU hardware. |
| [Vosk](https://alphacephei.com/vosk/) | **Rejected for this profile.** Offline streaming, C# bindings and adjustable vocabulary are useful, but a separate engine and model family add packaging and calibration work without evidence of better short-command and open-ended recognition for Kora. A restricted vocabulary cannot replace the speech used for open-ended requests. |
| [faster-whisper](https://github.com/SYSTRAN/faster-whisper) | **Rejected for this profile.** Its Python/CTranslate2 distribution adds a Python runtime or a separately maintained native bridge and dependency set. Whisper.net is the narrower Windows/.NET route for evaluating Whisper. |
| [Windows online voice typing](https://support.microsoft.com/en-us/accessibility/windows/use-voice-typing-to-talk-instead-of-type-on-your-pc) / [Azure Speech](https://learn.microsoft.com/en-us/azure/ai-services/speech-service/speech-to-text) | **Rejected.** Online speech processing requires network access and sends speech off-device, violating the local input contract. These are not the installed `System.Speech` baseline and cannot be fallbacks. |

The [Moonshine authors' paper](https://arxiv.org/html/2410.15608) reports
eight-dataset mean word error rates of 10.32% for Whisper `base.en`, 12.66%
for Moonshine Tiny and 12.81% for Whisper `tiny.en` (Tables 2 and 3).
It reports up to a 3x latency reduction for the Moonshine models compared
with their corresponding Whisper sizes (Tiny versus `tiny.en`, Base versus
`base.en`), not a latency result for the two pinned Kora candidates.
Neither result measures these exports, the Windows .NET backends, Silero
endpoint delay or Kora's command and accent mix. [OpenAI's model card](https://github.com/openai/whisper/blob/main/model-card.md)
warns that Whisper can invent unspoken text and repeat text. The Moonshine
paper reports repeated tokens on some subsecond utterances; VAD is not
evidence that Moonshine avoids false text. Test both on short commands,
silence, background noise and playback, with no action from partial or stale
text.

The additional profile stays unavailable until its exact Windows CPU stack
passes the [Configurable Local Speech Input Gate](Acceptance_Criteria.md#configurable-local-speech-input-gate)
on [D-007 reference hardware](Decision_Register.md#decision-inventory).
Record zero speech-provider network requests even when hosted reasoning is
selected; silence, noise, playback, hallucination and critical wrong-action
fixtures; independent confidence calibration; cold and warm startup and
end-of-speech-to-final-text latency; and idle/peak CPU and memory use,
including contention with local reasoning. Partial or stale text must never
route an action. Until then, Windows speech recognition remains the only
selectable choice, and users can type instead.

Every provider advertises supported languages/names, timing controls,
personalization, confidence semantics and compute backends. Unsupported
features are unavailable, not simulated. Recognition confidence is neither
action correctness nor comparable across engines; the current Windows
threshold must not be copied to another provider without calibration.

## Configuration and Resource Profiles

Use the shared typed host settings and existing voice/UI review rules.
This defines setting concepts, not new registered IDs, schemas or command
syntax. Native controls and applicable typed/activated voice routes must
complete the same validated operation; model proposals acquire no authority.
The [protected-call exception](Call_Aware_Speech.md) still applies.

| Setting concept | Intended choice and boundary |
|---|---|
| Activation mode | Explicit PTT or qualified local wake-name listening; mute/recovery remains independent |
| Wake profile | Exact delivered engine/model and supported name/language; prepare and validate before cutover |
| Transcription profile | Exact delivered local engine/model, explicit supported language or qualified auto-detection |
| Optional component management | Inspect, explicitly install/verify, retry or remove eligible assets through Settings; installation is separate from selection/enablement |
| Compute | Supported CPU/GPU backend and bounded resource policy; unsupported hardware reports unavailable |
| Model residency | Keep loaded for lower startup delay, or unload after an explicit bounded idle interval for lower idle memory |
| Timing | Existing bounded speech-start, trailing-silence and maximum-utterance controls where supported |
| Personalization | Separately consented learning and supported calibration/vocabulary capabilities; never implied by microphone consent |
| Speaker protection | Existing independently selected enrolled-verifier privacy/approval policies; not a performance toggle |

Offer Low resource, Balanced, Accuracy focused and Custom profiles only after
their actual trade-offs are measured. A profile resolves to explicit versioned
settings; its label is not an accuracy guarantee or an automatic hardware
benchmark. Larger models are not presumed better for every command or accent.
Offer a measured default, not an unqualified "best model."

Keep saved preference, effective profile and unavailable reason distinct.
Selection does not silently download assets, open capture, re-enroll a voice,
clear a recovery hold or substitute another model. A missing/corrupt model or
unsupported backend leaves the affected path unavailable with retry, explicit
qualified alternative or typed/native recovery. Do not imply an unqualified
PTT path is a fallback.

Apply a changed input profile only after capture retirement, confirmed
quiescence, buffer clearing and a new generation. Each admitted utterance keeps
its immutable provider/configuration snapshot; never transcribe the same audio
automatically through another provider on failure. Residency controls model
memory, not microphone enablement or retained audio. Unloading/switching must
not dispose in-use resources or permit stale results to dispatch.
CPU/GPU limits and optional background updates must preserve UI responsiveness,
cancellation and safety controls, including contention with local reasoning.
Hardware suggestions require explicit acceptance; they cannot weaken selected
protection or silently change an admitted turn.

The bounded [native/typed/activated review](../src/Kora.Application/ViewModels/MainViewModel.SpeechInput.cs) completes an explicit switch or recovery for the existing Windows activated tuple. **Settings > Speech & audio > Input > Speech-to-text provider** exposes an inline provider dropdown through this same selection, persistence and audit owner. Windows speech recognition (`System.Speech`) remains the default and only selectable provider. Selecting it preserves an existing PocketSphinx wake tuple; wake selection remains separate.

The catalogue also contains the typed `OnDevice` provider and `on-device-transcription-v1 Cpu CaptureLifetime` placeholder. It is always **unavailable**: no engine/model dependency, download, native runtime or capture route is supplied or approved. Settings disables that choice and explains that users can choose Windows speech recognition or type instead; there is nothing to install from this setting. The authoritative selection service rejects it before review, retirement or persistence, including command requests without a review callback. Existing saved placeholder intent remains unavailable without substituting Windows. The Windows capture factory also rejects that identity before opening a microphone or recognizer. An additional provider must implement the existing profile-runtime/capture boundary with its own immutable tuple and qualification; it must never re-transcribe failed audio through Windows or another provider.

The existing route also composes exact configured-name selection for `pocketsphinx-5-1-1-en-us-cpu-v1 Cpu CaptureLifetime` when the trusted Windows platform independently qualifies that name/profile. Review displays saved/desired/effective state, the immutable proposed tuple, configured name and required local capabilities; confirmation retains the admitted original request/channel through the [joined cutover](../src/Kora.Application/Configuration/SpeechInputConfigurationService.cs).

Cancellation or stale review does not replace saved intent. A pre-write retirement failure keeps the prior desired selection while withholding effective capture; uncertain persistence explicitly withholds saved-state confirmation. The [shared lifecycle](../src/Kora.Application/Voice/HandsFreeVoiceRecognitionService.Profiles.cs) excludes wake, PTT and reply capture throughout the exclusive cutover lease.

The [shared lifecycle](../src/Kora.Application/Voice/HandsFreeVoiceRecognitionService.Profiles.cs) physically joins the old keyword/capture/ASR generation before acquiring verified asset leases for the proposed profile. Unknown release quarantines ownership and blocks replacement. Rename keeps listening on only if it was already on, through the startup readiness path; profile confirmation neither grants listening nor automatically rearms it. Unsupported names keep desired intent visible and effective wake unavailable, never retaining the old name or substituting Kora. The default Kora capture route is preserved; custom wake names require explicit native-profile selection.

The [actual native consumer](../src/Kora.Windows/Audio/PocketSphinxKeywordDetector.cs) receives a [bounded literal keyword](../src/Kora.Windows/Audio/PocketSphinxKeywordConfiguration.cs) derived from exact entries in the installed, hash-bound CMU dictionary. Strict UTF-8 and byte/entry/token bounds reject malformed or ambiguous mappings. There is no generated phonetics, network lookup, arbitrary keyword-file syntax or dictionary mutation. Native keyword and clock readback must match before capture. A [separately typed host wake admission](../src/Kora.Application/Voice/HandsFreeCommandActivation.cs) preserves the original request and fresh name/profile/capture generations; final recognized command text is unchanged, not reconstructed with a synthetic name prefix. The admitted span's immediate command reaches existing local ASR and command routing. Privacy-reducing Stop listening precedence is retained, including the supported name `Stop`.

The production native profile in the [platform catalogue](../src/Kora.Windows/Audio/HandsFreeNativeProfileCatalogue.cs) offers only **Kora**, under D13 admission once its data is verified in the running Kora; with **Listen for "Kora"** on, Kora verifies it automatically at startup. Installed assets, accepted keywords and deterministic [composed native API/resource fakes](../tests/Kora.Windows.IntegrationTests/Audio/CustomNameWakeCutoverTests.cs) do not establish acoustic, quality or playback qualification; custom wake names remain unavailable (E/Q). Other wake/ASR/backend/residency choices remain unavailable. Unsupported legacy intent is retained until an explicit compatible reviewed switch. No download, automatic listening enablement, hosted audio, biometric enrollment or qualification claim is added.

### Windows activated model residency implementation

The [Windows lease owner](../src/Kora.Windows/Audio/WindowsRecognizerResidency.cs) implements only `windows-activated-v1 / WindowsManaged` with `CaptureLifetime` or `KeepLoaded`. Acquisition is lazy and exclusive. Its immutable key binds the profile generation, exact grammar snapshot and consumed speech-start timing; a mismatch joins disposal before replacement. The current native end-silence values remain fixed.

The [capture owner](../src/Kora.Windows/Audio/WindowsActivatedCapture.cs) releases each microphone/endpoint independently. Return requires actual recognition completion, callback retirement/join, native input detachment and clearing/disposal of the capture-owned stream. Stop listening, privacy closure, profile cutover and shutdown retire and join retained model state. Unknown reset/release quarantines input; it never substitutes another engine or claims a confirmed stop.

The [native adapter](../src/Kora.Windows/Audio/WindowsActivatedNativeFactory.cs) implements the real System.Speech branches behind a deterministic seam, but deliberately reports KeepLoaded unqualified. The [existing tuple review/persistence route](../src/Kora.Application/Configuration/SpeechInputConfigurationService.cs) remains authoritative; production saved/desired KeepLoaded intent stays inspectable and effective capture unavailable. Fixture admission does not enable production.

The [residency regressions](../tests/Kora.Windows.IntegrationTests/Audio/WindowsActivatedCaptureResidencyTests.cs) and [composed review regressions](../tests/Kora.Windows.IntegrationTests/Audio/WindowsRecognizerResidencyReviewTests.cs) provide I evidence, not E/Q. Exact native reset/content-release, callback and installed-profile proof remains required by [qualification policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy).

There is no eager load, automatic listening, idle-unload preset, adaptation or audio/transcript cache. The existing [timing argument](../src/Kora.Windows/Audio/IActivatedCaptureFactory.cs) remains consumed unchanged; integration of [the unmerged timing request](https://github.com/roryprimrose/Kora/pull/685) must retain its complete immutable timing key without mutating an in-use engine or transplanting that feature here.

## Optional Installation and Runtime Lifecycle

Additional wake, VAD, ASR and optional verifier model assets must support both
explicit install-time preparation and later Kora Settings setup, like the
existing optional Ollama/Kokoro flows. This is a requirement for future
qualified components, not a claim that today's installer offers them.
[Environment Setup](Environment_Setup.md#optional-local-speech-component-lifecycle)
owns the shared catalogue, detection, consent, readiness and removal workflow;
[Distribution](Distribution_And_Updates.md#selected-windows-installer-direction)
owns WiX/Burn integration and launch prerequisites.

The bounded [shared lifecycle implementation](../src/Kora.Application/Dependencies/SpeechComponentSetupService.cs)
now connects [the wake-word setting](../src/Kora.Application/ViewModels/MainViewModel.WakeWord.cs) and
[Burn preparation](../installer/Kora.Setup/SpeechComponentInstallChoice.cs).
The portable [input-data catalogue](../src/Kora.Core/Dependencies/SpeechComponentCatalogue.cs)
contains no platform offers; desktop and Burn use the existing
[Windows hands-free CPU data offer](../src/Kora.Windows/Audio/HandsFreeSetupCatalogue.cs).
It admits preparation only, not a selectable qualified capture profile.
Deterministic fixture preparation does not qualify a production backend.

The WiX MSI owns the protected application payload and first-party adapters.
Burn offers **Prepare speech data for Kora (recommended)**, selected by default
when the existing exact offer can be prepared or reused. Users can clear it;
rechecking dependencies preserves that opt-out. **Install** or **Repair**
approves the displayed selection for this setup run, but preparation starts
only after native installation succeeds. A Kora-only path remains. The choice
freezes the displayed component/storage/native/runtime snapshot and requires a
matching fresh one-use shared review immediately before preparation, under the
original host request. Long prerequisite installation does not consume that
review's lifetime. Changed/unknown state, cancellation, closure or an attempted
operation cannot silently renew approval. Shared review expiry, integrity,
transfer limits and worker joins remain unchanged. Settings uses the same
approved preparation/verification services and exact component identities.
Do not duplicate URLs, digests, licence decisions or readiness semantics in a
second installer-only catalogue. Missing adapter/native executable code requires
an admitted application release, not a downloaded model that patches Kora.

Distinguish optional model data from bundled native code and its launch
dependencies. Declining a speech model does not prove that bundled ONNX/other
native imports or shared VC++/.NET requirements disappear. Assess installer
payload/native-loader closure and supported Windows/architecture on every
runtime/backend change; do not silently acquire a GPU toolkit or driver.

Installed, verified, compatible, qualified, selected and currently usable are
different states. Neither install-time acquisition nor Settings setup selects
a provider, opens a microphone, starts learning, enrolls a verifier or changes
reasoning/output settings. Runtime settings control only the explicitly
selected speech engine/model/backend, residency and supported personalization.
The running app revalidates component readiness and its current input policy.
Skipped/failed optional work leaves Kora installed and explains how to retry
through setup/Settings without weakening a selected protection.

Removal or replacement joins owned model/capture work before changing assets;
never remove shared/user-owned dependencies or another profile's required files
as collateral cleanup. Preserve saved choices as visibly unavailable when their
assets disappear, rather than selecting Windows/another model automatically.
App repair/upgrade/uninstall must preserve user assets/preferences by default
under distribution policy, disclose incompatible retained versions and never
migrate/retrain learned profiles or delete them implicitly. Explicit profile
deletion must include active, candidate and recovery revisions/cached features;
model-file removal and biometric-profile deletion are distinct operations.

The existing hands-free CPU data offer now has bounded native **Remove**
review and separate destructive confirmation. [Review](../src/Kora.Application/Dependencies/SpeechComponentSetupPlan.cs)
shows exact observed remaining file names/bytes/digests, ownership/receipt,
model/source identity, current owned consumers, saved/desired/effective input,
resource planning impact and independent privacy/consent exclusions.
Unknown/foreign inventory cannot reach confirmation; oversize unbounded data,
changed receipts/source, aliases, replacement objects or native identity fail closed.

The [shared runtime owner](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs)
excludes future consumers, invalidates only capture/model work using these
assets and joins its opens/teardown before removal. Exact qualified-name
profile preparation also retains a tracked asset consumer until its lease
is released or joined by removal. Pending or acquired exclusive mutation
withholds profile availability before publication; the removed profile's capture hold denies
both preparation and capture without a default-name/profile fallback.
A consumer admitted after
review invalidates that review. The [store](../src/Kora.Windows/Dependencies/WindowsSpeechComponentStore.cs)
rehashes and revalidates the exact inventory under the private store lease;
[Windows bindings](../src/Kora.Windows/Dependencies/SpeechComponentFileBinding.cs)
pin ancestors, reject reparse/hard-link/canonical aliases, and delete finite
files through the same identity/digest-checked handle. Only empty inventoried
directories and exact recovery receipts are removed; no recursive cleanup.
Final recovery-receipt cleanup retains the identity reviewed before mutation
or created by that operation. An identical-byte replacement during deletion
is preserved and reports failure; only a fresh exact native review can authorize
its removal.

Partial failure/cancellation reports the actual remaining inventory while the
original host still permits disclosure, otherwise withholds it. Recovery is a
fresh inspection/review/confirmation, never rollback, replay, reacquisition or
a physical disk-release guarantee. Saved choices/consents remain unchanged;
affected assets are visibly Unavailable without fallback. Native code,
shared software, user originals and every biometric/learning/retention domain
remain outside removal. This native-only destructive operation retains the
[setup channel exception](Environment_Setup.md#optional-local-speech-component-lifecycle);
typed/voice profile switching is not removal authority. Fixture
[join/delete regressions](../tests/Kora.Windows.IntegrationTests/Audio/HandsFreeModelRemovalTests.cs)
prove implementation, not capture or installed E/Q.

## Optional Learning and Calibration

The [security contract](Security_Data_Flows.md#optional-local-frequent-speaker-learning)
owns separate consent, eligible samples, per-SID/device protection, deletion and
enrollment separation. Implementations must distinguish these mechanisms:

| Mechanism | Possible benefit | Limit |
|---|---|---|
| Wake pronunciation calibration | Better supported-name detection for a user's pronunciation | False-activation limits still apply; explicit calibration samples are bounded and not general learning input |
| Frequent-speaker features | Personalization or attribution of a commonly encountered voice | Not authenticated ownership; does not necessarily improve the transcript |
| Supported vocabulary/pronunciation adaptation | Better recognition of recurring names and terminology | Provider-specific; over-biasing can invent words or force noise into command phrases |
| Acoustic/model adaptation | Potential accent/speech improvement | Separate demonstrated capability and resource/privacy evidence; not implied by installing an ASR model |

Prioritize lightweight, bounded calibration and provider-supported
personalization over continuous large-model retraining. Stock Whisper/Parakeet
does not become more accurate simply because Kora uses it repeatedly.
Advertise improvement only for the selected mechanism and measured conditions.

Use only eligible deliberately activated commands after learning consent.
Exclude conversational replies, ambient audio, history, playback, mixed or
uncertain samples. Successful command execution or an accepted transcript is
not a correctness/speaker label. Corrections may inform supported vocabulary
adaptation through an explicit bounded workflow, not a retained audio archive.
Do not ask the command-reasoning model to infer identities or train a profile.

Bound update time, sample contribution, derived state and CPU/GPU/memory use.
Prefer scheduling optional updates when resources are available; cancellation,
consent withdrawal or interactive load must stop/defer them safely.
Publish a candidate profile atomically between utterances after validation;
keep a bounded known-good revision for explicit recovery without retaining raw
training recordings. Reject/quarantine unstable updates rather than silently
replacing the current profile or enrolled verifier. Few other-speaker samples
cannot replace the established primary candidate without confirmation.
Version changes cannot reinterpret incompatible learned features as valid.

Provide learning/ready/paused/unavailable status and supported
test/correct/reset/delete operations. Off stops adaptation immediately and is
not a claim that derived features were deleted. Missing learning capability
does not block baseline voice; unavailable selected protection never silently
reverts to the unprotected baseline. Replay/synthesis limits must be disclosed:
speaker resemblance is not strong authentication.

## Comparison and Qualification

A short, explicitly started local setup comparison may help choose among
already qualified installed profiles. It uses bounded representative phrases,
shows errors, end-of-speech-to-final-text delay, cold versus warm startup and
resource use, and discards raw audio afterward. Calibration/test phrases are
inert: never route them as commands, approve operations, acquire task context
or confer listening consent. Cancel leaves prior settings unchanged.
Do not conflate this with the existing no-transcription microphone
test or a release-quality benchmark; it is supporting setup, not a new utility.

The [bounded implementation](../src/Kora.Application/Voice/SpeechSetupComparison.cs)
connects [native review/test/results/cancel](../src/Kora/SettingsWindow.axaml)
and [exact local input](../src/Kora.Application/ViewModels/MainViewModel.SpeechComparison.cs).
It reviews one editable inert phrase and at most two exact installed compatible
capabilities, then performs two finite captures per profile. Phrase, source,
profile, owner, device, call or privacy drift requires fresh review; cancellation
retains exclusivity until native cleanup joins. Close/privacy changes clear the
visible memory-only text. No preference writer, command grammar, conversation,
source-context or listening-consent publication receives comparison text.
Comparison and profile preparation remain mutually exclusive; an unconfirmed
profile-asset release keeps comparison unavailable without opening input.

The [comparison owner](../src/Kora.Application/Voice/SpeechSetupComparison.cs) clears volatile results and review before requesting asynchronous cancellation. Cancel, close, admission withdrawal and disposal retain both the native attempt and its cancellation callbacks until they join; neither completion alone permits replacement capture.
Callback failure is reported through the original retirement await and comparison status, without claiming successful cancellation or permitting another comparison until restart. The [retirement regressions](../tests/Kora.Application.UnitTests/Voice/SpeechSetupComparisonTests.cs) hold each join independently and exercise failing callbacks; they do not enable a speech profile.

The [native seam](../src/Kora.Windows/Audio/WindowsVoiceRecognitionService.Comparison.cs)
measures actual open-to-start elapsed time. First/repeat trials do not establish
cold/warm cache state. End-of-speech-to-final, cold/warm startup and resource use
are explicitly unknown because the current native seam does not measure them.
Final-text correctness is a visible case-insensitive exact comparison, not a
correct-command, word-error-rate or acoustic qualification claim.

The [production factory](../src/Kora.Windows/Audio/IActivatedCaptureFactory.cs)
offers no comparison capabilities until exact-profile enablement evidence is
admitted. Installed Windows recognition and ordinary profile switching do not
grant comparison readiness. Zero offers reports unavailable without opening
audio, acquiring assets or substituting another engine. Deterministic
[native fake](../tests/Kora.Windows.IntegrationTests/Audio/SpeechSetupNativeComparisonTests.cs)
and [actual Settings](../tests/Kora.Windows.IntegrationTests/SpeechComparisonNativeUiTests.cs)
regressions exercise the complete interaction, not real acoustic/hardware trials.

The [acceptance criteria](Acceptance_Criteria.md#configurable-local-speech-input-gate)
own measurement and thresholds. Evaluate complete correct-command outcomes and
false-action cases, not word error rate alone. Report name/voice/noise/device
variation, false wakes, missed wakes, immediate-command loss, hallucinated
commands, playback, speaker acceptance/rejection, latency, idle cost and active
resource peaks separately. No average or personalized improvement waives a
critical safety failure.

## Delivery and Open Decisions

Follow [I/E/Q delivery policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy):

- **I - Implementation:** bounded provider contracts, immutable generations,
  profile/settings admission, quiescent switching and deterministic fake
  lifecycle/denial tests may merge while production profiles remain unavailable.
  A broad R09/R24 label or absent physical trial alone is not an implementation
  dependency; cite the concrete consumed contract if missing.
- **E - Enablement:** exact offered wake/ASR/backend/name/personalization profiles
  need their applicable licence, native/offline, acoustic, resource and lifecycle
  evidence before exposure. Optional learning/verifier evidence gates only that
  capability, not baseline speech.
- **Q - RC:** integrated final-byte evidence applies to the actual enabled
  manifest, not every candidate or optional mechanism listed here.

D-002 retains engine/endpointing/playback selection. D-006 retains learning,
verification and privacy qualification. D-007 retains supported Windows and
reference hardware selection. Concrete profile defaults, resource/update
budgets, idle-unload intervals and provider-specific settings remain engineering
decisions backed by those measurements; this approval does not invent values
or waive the existing speech targets.
