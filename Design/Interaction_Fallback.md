# Shared Questions and Voice Readiness Recovery

Status: required host capability from Slice A. Voice-first must not mean voice-only.

R05 supplies a portable
[typed question service](../src/Kora.Application/Interaction/HostQuestionService.cs)
with matching host IDs/revisions, bounded single/multiple-choice/text answers,
mixed-channel draft edits, explicit submit/cancel and expiry rejection.
A bounded native presenter is now composed through the existing durable
local-version query: tray **Review local version (native question)**. It uses
the production question service/store, explicit draft/submit/cancel and exact
original question/session targeting. The shared native component supports
single/multiple-choice and bounded text, and routes admitted exact approvals
through the authorization service, not ordinary submit. No production effect
proposal or generic onboarding/device question workflow is enabled.
The separate bounded tray microphone controls below use existing host services,
not the generic question gateway.
Generic voice focus, secure forms, full workspace integration and real native
accessibility acceptance remain pending.

## Delivered Bounded Native Question - 2026-10-07

### Current-run dismissal recovery - 2026-10-11

**Tray > Return to current question** reopens only the genuinely live original native local-version wait. Close/Escape now dismisses that presentation without completing its original question await. Review local version while that workflow remains pending uses the same return route, not another query.

One private host-owned registration exists only after the original committed intent, session, ordinary question and current-run pre-dispatch wait were admitted. Reopening rereads the exact task/wait, current key/revision and session generation, then audits the exact question through the existing review service under live desktop ownership/privacy gates.

No caller, model, selected session, history row or copied identity can create or retarget the registration.

The native composition captures the real ownership bridge's admission revision and open capability gate. Handoff/abort or other admission-generation changes revoke the original registration even when the gate later reopens; an unknown revision cannot enable recovery.

Dismissal clears native text, unsaved edits and review state. Return restores only the committed draft at the same revision, without an affirmative default, new question, task, grant or dispatch. An already-open exact window is activated. Neither return nor monitoring extends the original five-minute deadline, meaningful activity, queue slot or active-task clock.

An owned finite deadline and passive current-wait monitor survive absence of a window. Expiry, input/privacy/ownership closure, changed task/question/generation, cancellation, uncertain storage/audit, callback failure or disposal withdraw recovery and end the original await; timer and event resources are released. Late operations cannot revive it. Explicit Submit uses the original continuation for at most one version dispatch; explicit Cancel retains atomic pre-dispatch task/question cancellation and claims no worker termination.

After restart or original completion, recovery is **Unavailable**: inspect retained read-only status and start a fresh request. Intent-only unfinished work recovers as Interrupted; a dispatched uncertain outcome remains Unknown. No old task is replayed, Done resumed or historical question promoted to controls. General questions, exact approvals, provider handoff, forms and prefix-free voice remain separate and unqualified by this increment.

### Synchronized native terminal publication - 2026-10-12

The [native view model](../src/Kora/NativeQuestionViewModel.cs) publishes terminal state and its completion receipt under one private synchronization boundary. The external committed-cancellation relay and the original Cancel continuation cannot expose closed state with an undecided receipt, then replace actual atomic cancellation with presentation denial.

The first terminal publication remains authoritative for that original await. Earlier privacy/source/ownership closure remains Denied; an earlier failure preserves its exception. Later closure still withdraws and clears private controls, unsaved answers and review even after Answered or Cancelled. The host's actual pre-dispatch answer/source/privacy checks are unchanged; a completed answer never exempts it from withdrawal.

No gate, database I/O, logger or notification callback runs under that boundary. Late draft/review/restore results cannot restore cleared private text after terminal withdrawal; dismissal during a pending restore also invalidates that presentation result. The store remains the only task/question/audit authority. No deadline, registration, approval, replay or cancellation permission is added.

[Maintained recovery regressions](../tests/Kora.Windows.IntegrationTests/NativeQuestionRecoveryTests.cs) coordinate the real private-SQLite cancellation notification and original continuation while an existing PropertyChanged callback is blocked. They check the Cancelled store/receipt/original-query outcome, no dispatch, one control receipt/audit, notification-off-lock withdrawal, close/failure-first precedence, foreign revision/generation refusal and stale restore dismissal. These are deterministic contract tests, not installed-native, physical-storage or worker-stop qualification.

The host creates one Active durable session for the existing harmless query,
publishes a fresh ordinary-question policy snapshot with no exact proposal and
mandatory-effect gates closed, and presents a five-minute question under the
committed nonterminal task. A single owned, non-topmost native window displays
session/task/question identity, original request origin, generation, revision,
expiry, source/purpose and answer bounds. No option is preselected; existing
committed drafts may be restored. Local edits are not durable until **Save
draft**; saving advances the key and invalidates the old review. **Submit** and
**Cancel question** are explicit. Closing/Escape only closes presentation and
does not fabricate a submitted answer, approval or grant use.

Native activation rechecks the exact target through the audited review service
without counting activation as user review. Expiry and live privacy/ownership
loss disable input and clear presentation. Every decision revalidates the
serialized host snapshot and live desktop gate. Stale/revised/closed/foreign
targets fail closed instead of refreshing to another question. Deferred native
operations use linked new trace roots for the original host request, never
incoming correlation or foreground selection as identity.

**Review exact record** displays the complete immutable host question/proposal
record through the bounded passive plain-text renderer. All binding digests,
policy/proposal revisions, invocation, scope options and origin remain exact.
These are the existing host-resolved fields, not fabricated source bytes or
digests. The contract does not contain operation/script source bytes: their
absence is explicit, and source acquisition, containment and deployment gates
are not satisfied by the native reader. Approval additionally requires the
current complete review to have been displayed; the authorization service
still revalidates exact applicability and protected-call origin restrictions.
Review, answer/approval and grant consumption are distinct; the presenter has
no consume/effect route and legacy action-name grants are not migrated.

Atomic audit/storage failure disables retry on that target and reports failure,
not success. Explicit cancellation commits the original pre-dispatch task and
question as Cancelled atomically; it creates no incomplete dispatch record.
No cancelled query is labelled Succeeded. Close/conflict/privacy failures also
claim no successful answer/query receipt. Starting another review is a new
host request, not an automatic retry. The ordinary typed/voice version command
is unchanged. Tests use production services and private disposable SQLite,
with no app launch, speech, devices, models, network or side effects. Native
visual/keyboard/screen-reader/DPI and speech acceptance require separate approval.

Related: [Interaction and Sessions](Interaction_And_Sessions.md), [Environment Setup](Environment_Setup.md), [Task Lifecycle](Task_Lifecycle.md), [User Configuration](User_Configuration.md), [Information Display](Information_Display.md).

## Delivered Inline Settings Microphone Choice - 2026-11-29

This retires the passive recovery card below and the tray **Voice & audio**
submenu. Settings does not open child windows, so the microphone is chosen
inline. **Settings > Speech & audio > Microphone** is a dropdown of **System
default**, showing the current Windows default device, and each active
endpoint. Each entry has an icon and a type/connection description inferred
from its Windows device container: built-in, headset, webcam or microphone,
and USB or Bluetooth. Choosing an entry commits through the same audited host
preference path with the same revision, ownership, privacy and permission
gates; a refused choice returns the dropdown to the saved device. A
disconnected saved pin stays selected with a red error badge and is never
substituted. A successful choice rechecks the current voice-setup notice:
resolved device warnings disappear, while any remaining speech or output
problem stays visible. This does not replace a newer reply or failure, enable
listening, or open a microphone. **Refresh** and **Open Windows microphone settings** live in the
setting's actions menu. Windows endpoint notifications already trigger
refreshes, so nothing polls. While consent is held, an unavailable selection
appears as a compact-window link that opens Settings at the Microphone
setting, and as a badge on the workbench Settings rail icon. **Enable
listening** remains the separate Listening permission control, and **Disable
listening** remains a tray row. The fallback push-to-talk button is hidden
while another input owner is already listening; its own active hold or tap
keeps the control visible so the user can finish capture
([choice presentation](../src/Kora.Application/ViewModels/MicrophoneChoice.cs),
[view-model owner](../src/Kora.Application/ViewModels/MainViewModel.InputConfiguration.cs),
[Windows classification](../src/Kora.Windows/Audio/WindowsMicrophoneClassification.cs),
[Settings card](../src/Kora/SettingsView.axaml)).

## Delivered Bounded Native Microphone Recovery Card - 2026-10-07

Superseded on 2026-11-29 by the
[inline Settings microphone choice](#delivered-inline-settings-microphone-choice---2026-11-29);
retained as history.

Tray **Choose microphone (native recovery)** and **Settings > Speech & audio >
Choose microphone (native recovery)** open the same passive, non-topmost native
card. Opening/Refresh performs the existing five-second, single-flight metadata
refresh, not capture. Current endpoints have friendly names and exact IDs in
this private card to distinguish duplicate names; the tray tooltip remains
generic. System shows default availability. A missing saved pin remains visible
as unavailable and is never substituted. Highlighting is an unsaved local draft;
**Save preference only** commits the exact current endpoint/revision through the
existing audited host service. A changed choice invalidates/releases capture
and retains ongoing consent, requiring separate fresh **Enable listening**.
Enable is bound to the displayed saved endpoint, topology and call revision and
fresh ownership/privacy/permission/consent/readiness checks. It only arms PTT;
it neither opens capture nor tests a microphone. Stale, foreign/equal-but-not-
presented choice objects, device changes and late/disposed input fail closed.
Metadata failure/timeout reports Refresh/Settings recovery; closing retires
card input and late presentation without cancelling the shared refresh worker.
Disable and Stop speaking use the existing idempotent host controls.

This is **not an authoritative R05 durable question bridge**. The available
native question presenter is admitted through a committed local-version query;
audio recovery has no actual committed session/task/question orchestration with
atomic answer, consent, configuration and enablement authority/audit. It does
not fabricate those identities, pending authority, a restored answer or a grant.
Combined consent/selection/enable is absent. Saved consent is neither broadened
nor obtained here; its existing Settings flow remains separate. Viewing,
highlighting, closing/Escape or returning to Settings does not grant consent,
cancel work, mark a session Done or produce a question answer.

First-run onboarding/full consent matrix, generic device questions, production
wake, native accessibility/DPI/keyboard acceptance, permission-transition timing
and hardware capture/release acceptance remain open. No microphone-test control,
voice/model answer, automatic replacement, OS privacy write, or native hardware
acceptance is claimed. Deterministic maintained tests cover the card and shared
commands without launching the app, opening devices or playing audio.

Experiment disposition: no executable is retired by this slice.
`experiments/r02-speech-proof/capture_probe.py` remains consumed by its benchmark,
tests and validation script and is historical synthetic wake/pre-roll evidence,
not an equivalent native recovery-card check. Its benchmark/fixture/preparation/
validation scripts and evidence remain unchanged. Maintained card/catalog/
privacy tests do not replace unique speech, runtime or distribution evidence.

## Product Requirement

The separately [approved exact Details offer](Interaction_And_Sessions.md#exact-read-only-details-presentation-controls) uses fixed readable native Yes/Not now controls in the existing original-request panel, without a microphone or speech prerequisite.
The card cannot open capture; deliberately activated answers bind that same exact one-use question.
Expiry/private/source withdrawal clears it rather than restoring another target ([controls](../src/Kora/SessionRequestReviewPanel.cs)).

Kora can ask questions and receive mouse input when no microphone is configured, permitted, connected, or usable.
Voice, UI-only, and mixed-channel questions are equal supported paths, not merely microphone-failure fallbacks.
Single-choice, multi-choice checkbox, bounded text/form, draft, submit/cancel, and session ownership semantics are defined in [Interaction and Sessions](Interaction_And_Sessions.md#structured-questions-and-mixed-channel-replies).
This also applies when speech recognition/wake assets are unavailable or the user intentionally closes the microphone.
The fallback is always present in the native shell; it needs no model, skill, network, working microphone, or TTS engine.

**Settings > Calls** now includes run-scoped manual Active/clear and separate
automatic availability/status. Default protected-call output is visual-only;
pending synthesis/playback is invalidated before UI work, and clearance replays
nothing. Native input does not convert an earlier voice request into UI origin.
A protected-call voice/in-call option change needs fresh UI initiation, original
call revision and current ownership/privacy admission. Downgrades requiring
complete exact review remain unavailable, rather than borrowing an ordinary
question or legacy action-name approval. Stop/cancel and readable status need no
spoken acknowledgement. Native accessibility and actual audio/call acceptance
remain separate outstanding gates.

All questions appear as readable native prompt cards with explicit submit/cancel controls and selectable typed answers where possible.
Speech is an optional additional delivery channel when existing output consent/policy permits, not a prerequisite for answering.
Hidden speech text, visual detail preferences, or an unavailable rich renderer cannot hide these controls.
Provide equivalent keyboard/screen-reader interaction; mouse use never requires a spoken acknowledgement.

## First Launch: Obtain Ongoing Voice Consent

1. Open accessible first-run onboarding, even when the normal configured startup presentation is tray/minimal.
2. Enumerate audio capture endpoints before opening capture.
3. Select System without recording when no Kora override exists. Explain
   ongoing local wake listening and obtain explicit voice consent before
   enabling it; later ordinary startup uses saved consent and fresh gates.
4. Show each detected endpoint with friendly name, stable host identity, current availability, and a default-device badge where applicable.
5. Provide an immediately accessible Disable listening action that releases the
   microphone for the current run, plus microphone selection and test actions.
6. Explain local configured-name detection ("Kora" initially), bounded ambient audio, command transcription, visible listening status, and mandatory locked-session denial.
7. Offer "Enable voice" with explained ongoing consent, an explicitly consented
   "Test selected microphone", "Choose another microphone", and "Continue
   without voice"; also expose Disable listening once capture is active.
8. Before automatic startup or explicit recovery, revalidate session,
   endpoint, permissions, and assets; confirm readiness only after the real checks succeed.
9. If prerequisites are missing or opening fails, show the exact blocker and next actions; remain fully usable through mouse-based prompts.

After saved ongoing consent, ordinary safe startup attempts capture
automatically because listening is Kora's primary purpose. Declined/withdrawn
consent stays closed across restart. The
[microphone matrix](Security_Data_Flows.md#microphone-consent-and-enablement-matrix)
separates consent from current-run enablement and recovery holds.
Device selection by itself does not restart capture after manual disablement,
lock/unlock, suspend/resume, permission/device loss or capture/asset failure.
Offer [Activation Name](Activation_Name.md) selection before ongoing listening, including a custom-only recommendation for shared offices; this is available by mouse before voice is ready.
Distinguish duplicate friendly names with device details; bind operations to an enumerated endpoint ID, never the displayed label alone.
A system-default change may reroute active capture only while System is selected;
specific endpoint overrides remain pinned.

An optional microphone test opens only the chosen device after explicit consent, for at most 5 seconds.
Show a live level indicator, not continuous transcription; do not save/transmit test audio or invoke a model.
Stop/release on completion/cancel/lock/removal. Testing does not grant ongoing wake listening.

## Confirmed Release Before Question Reply Acceptance

The [question voice owner](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)
requires both completion of native stop and confirmed capture quiescence before
submitting an exact ordinary question answer or editing one volatile form field.
A completed stop task alone is not a resource-release receipt. Field entry still
requires independent native review and Submit of the whole form.

Unconfirmed release admits no answer or field edit, leaves the original question
pending for typed/native recovery and reports microphone cleanup as unconfirmed.
Cancellation, reply timeout, recognition failure and privacy withdrawal apply
the same release check. The owned retirement receipt faults and prevents another
voice reply, even if a later device observation appears quiescent; restart is
required rather than silently clearing that failed lifetime. Late transcripts
cannot retry or retarget the answer.

[Deterministic regressions](../tests/Kora.Application.UnitTests/Interaction/HostQuestionVoiceReplyServiceTests.CaptureRelease.cs)
cover single/multiple-choice, text and draft-only form fields, delayed successful
release and failed retirement. These are implementation evidence, not microphone,
ASR-provider, acoustic or installed-native accessibility qualification. No consent,
call policy, question authority, grant, audio archive or diagnostic content changes.

## Failure and Device Changes

Watch endpoint topology/default changes and capture errors; re-enumerate on refresh/open/recovery.
Represent at least Not Configured, Permission Denied, Missing/Disconnected, Disabled, Open Failed, Speech Assets Missing, Muted, Session Locked, and Ready.
Report "busy/in use" only when the actual API supports that diagnosis; do not guess from a generic open failure.

When selected capture becomes unusable:

- Close the audio-generation gate, discard incomplete command audio/pre-roll, invalidate stale callbacks/transcripts, and release owned device/recognition resources.
- Mark voice input unavailable, not listening. Retain the last requested endpoint preference, separately from effective availability.
- Preserve active task/queue/approval state; losing the microphone is not implicit task cancellation or approval.
- Show a recovery question: "Your microphone is no longer available. Which microphone should I use?"
- List current endpoints, the unavailable previous selection, refresh, permission help, and "Continue without voice".
- Require explicit selected-endpoint enablement before reopening capture, even if the original device returns.
- Revalidate playback rejection on a changed input/output route; disable TTS with explanation if necessary, rather than dropping required wake activation.

Hot-plug alone never starts recording, selects another device, or grants consent.
Opening a selection while devices change uses a topology/configuration revision; stale selection reports the change and refreshes rather than opening a similarly named substitute.
Bound capture-open attempts (proposed 5-second deadline) and allow cancellation without blocking queue/status controls.
Late successful opens after cancellation/lock/device replacement are closed and cannot restore listening.

No detected device: explain that none is available, offer Refresh and Continue without voice.
Permission denied: explain Windows privacy restrictions and offer a fixed trusted host action to open the relevant Windows settings page; Kora cannot grant itself permission or silently elevate.
Muted: offer an explicit Enable listening control; do not label intentional mute as missing hardware.
Locked/disconnected/unknown Windows session: no capture/test/interactive approval.
Hide sensitive prompts. Normal authoritative unlock may restore previously enabled
readiness after confirmed closure and fresh microphone-matrix gates, without
revealing sensitive presentation or resuming interrupted capture. Other session
or failure recovery requires explicit user action.

## Mouse Answers Across Kora

Different-build takeover and original-version return use native mouse prompts under [Instance Coordination](Instance_Coordination.md); they require no working microphone, and the waiting/supervisor process cannot act as another assistant.

Use the same prompt identity, validation, scope, and expiry for voice and visual responses.
Examples include microphone/provider selection, setup plans, task clarification, queue choices, skill revision review, update proposals, and permitted action approval.
Prefer selectable typed choices and source-qualified device/task/skill labels over forcing text entry.
Show the selected answer and its consequences; Apply/Confirm commits only the current valid proposal.

For genuinely free-form answers, provide a normal text field with an optional OS on-screen keyboard route and explicit "Use clipboard as my answer".
Neither typing nor clipboard use is mandatory for the microphone-selection workflow.
Clipboard input is an explicitly requested bounded snapshot with provenance and normal context/egress review, not silent polling or automatic submission.
Passwords/tokens remain in secure authentication flows, never model-visible prompt fields or clipboard-answer shortcuts.

### Delivered ordinary clarification clipboard answer

The native [question window](../src/Kora/QuestionWindow.axaml) offers **Use clipboard as my answer** only for the existing ordinary conversation Text clarification purpose/source, without an operation proposal. Single-choice, multiple-choice and Form questions retain their typed controls and explicit canonical submission, without clipboard capture or replacement of individual fields. Action approval, authentication, permission, consent, security and unknown-purpose questions also have no shortcut ([allowlist and owner](../src/Kora/QuestionClipboardAnswer.cs)).

The deliberate gesture consumes the same built-in `clipboard.read` grant and immutable snapshot broker as native preview; opening the question grants nothing.
Permission review is a separate native child, never a replacement of the original question. The read admission remains live through review, draft acceptance and independent Submit ([read workflow](../src/Kora.Application/Context/ClipboardReadWorkflow.cs)).

The complete bounded capture and provenance are inert native text. **Accept reviewed text as draft** changes only the volatile answer field; an existing manual draft requires separate replacement acknowledgement.
**Submit answer** independently records the canonical answer once through current question admission. Save draft is unavailable while this clipboard candidate is retained ([native state](../src/Kora/NativeQuestionViewModel.cs)).

The whole source must satisfy strict Unicode, credential and question bounds; there is no truncation, silent reread, polling, automatic answer, command fallback or clipboard archive. Manual editing cancels review rather than overwriting typing.
Native keyboard replacement records the new answer before publishing clipboard retirement, preserving exact text, caret and ordinary Undo/Redo while the original question remains unanswered. Editing an accepted snapshot becomes an ordinary manual draft; only a separate Submit records the edited answer.
Clipboard acceptance and retirement publish status only for the exact draft they describe. A newer edit admitted by synchronous presentation callbacks retains its own validation status, including the complete over-limit text and Invalid answer warning.
Cancellation, changed question/revision, expiry, revoked grant or private/owner/input/call loss retires the candidate and fences late callbacks ([behavioral tests](../tests/Kora.Windows.IntegrationTests/QuestionClipboardAnswerTests.cs)).

Draft acceptance and submission convey no action approval, authentication, source-copy permission or hosted transmission consent. The original task resumes only through its existing independently revalidated continuation; physical-send review remains separate.
Native OS paste in the ordinary editable field is unchanged, not a new programmatic read bypass ([continuation tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ClipboardAnswer.cs)).

Only one foreground voice-reply target exists, distinct from session selection and task execution; explicitly addressed valid UI cards in other sessions remain usable.
Device recovery is a separate host card; it cannot replace an action approval and let an old Confirm click apply to a new question.
Changing voice focus withdraws generic spoken eligibility; present/revalidate a background proposal before accepting its verbally targeted response.
Double clicks, delayed events, stale devices/configuration revisions, expired grants, and lock races produce no duplicate action.
An expired prompt shows Expired and a request to re-present/revalidate, never a silent lifetime extension.
Changing input channel does not extend deadlines, weaken action-specific review, or bypass mandatory OS/provider checks. High risk alone does not require mouse input.

The foreground Customizations editor's [target clarification](Definition_Management.md#foreground-editor-voice-targeting)
is owned by its live volatile editor request, not by a fabricated Active
conversation or committed session wait. Its native choices and explicitly
opened bounded voice reply consume the same exact question once. Closing,
expiry or any stale editor/source/draft/request/channel/host admission cancels
that continuation and joins owned capture; retained text cannot restore it.
Other canonical session questions and their voice-reply admission remain
independent. Original model disclosure and proposed-draft review still follow
the existing native authoring controls.

Model-generated option text remains untrusted: the host binds each selection to a validated typed proposal.
A webpage, Markdown button, or skill instruction cannot impersonate a native prompt/control.

## Visibility and Recovery Access

First-run/unconfigured interaction opens the native onboarding panel.
During normal operation, device-loss status and the inline Settings microphone choice are available without stealing focus or forcing topmost UI.
If Kora is hidden, its persistent tray/status indicator exposes input status, Disable listening, Settings and local status controls by mouse; the microphone and Enable listening are chosen in Settings.
Never require saying "Kora" to reveal a microphone-recovery question.
The tray/settings route also exposes [Activation Name](Activation_Name.md) recovery if a custom profile is unusable; restoring "Kora" is explicit, never an automatic office-wide fallback.
Dismissal chooses no change/continue without voice; it is not consent, and the recovery entry remains reachable.
Avoid repeated modal recovery prompts while the user has chosen non-voice operation.

## System Tray Icon and Context Menu

### Delivered bounded R03/R09 tray recovery

The native tray now displays a generic, non-sensitive input status: closed,
consent not granted, access denied/unknown, selected endpoint unavailable,
push-to-talk ready (microphone closed; wake word off), wake listening, or actual PTT capture.
Tooltip/status text contains no endpoint IDs/names, transcript, task or account
content. Microphone menu labels expose friendly endpoint names only while
ownership and Windows presentation gates are eligible; native radio marks
represent the saved preference, never recording.

Opening the menu or choosing **Refresh microphones** performs metadata-only
enumeration/permission/privacy observation on one background worker, with a
five-second caller deadline. Concurrent refreshes share the current request.
Native enumeration cannot be forcibly killed: after timeout/cancellation,
there is at most one outstanding worker, and late results cannot republish
the menu or restore enablement. Failures close input and report explicit
Refresh/Settings recovery, not a substituted endpoint or success indicator.

**System** follows the Windows multimedia default and explicitly shows
availability; an unavailable saved pin remains visible/marked and is not
selectable as an available endpoint. An explicit System choice can remove an
unavailable pin even when no default exists, without opening capture.
Selection is bound to the displayed topology/configuration revision and
revalidates bounded metadata plus current ownership/privacy before using the
existing audited preference store. Saving failure retains the prior preference.
Changed selection invalidates/releases input and requires explicit enablement.

**Listening controls > Enable listening** revalidates the displayed revision
and existing consent/readiness/session/call gates. It only arms PTT; no capture
or wake is started. **Disable listening** is an explicit idempotent close,
not a stale toggle, and remains usable while other work is busy. **Stop
speaking** calls the existing playback stop service and changes no input
selection, consent or task state. **Voice consent / push-to-talk** opens the
existing Settings recovery surface. Delayed native callbacks are retired on
disposal. All prior show/single-click/double-click, Settings, Sessions,
maintenance, documentation, skill inspection, evidence and exit routes remain.

This is a bounded delivery, not completion of the recommended menu or full
R03/R09. No microphone test, ambient wake, automatic selection, new consent
flow, generic device-question architecture or new OS side effect is added.
Explorer restart/tray failure, screen-reader/overflow/native Windows races,
hardware/acoustic/closure latency and full matrix acceptance remain open.

The Windows notification-area icon is the primary non-voice entry point, present for the lifetime of the normal desktop instance, even when the presence/details are hidden.
It is not optional while Kora is running; Windows may place it in the notification-area overflow and Kora must not claim it can force taskbar pinning.
Voice is a convenient primary path, not compulsory; the tray is deterministic host functionality requiring no model or working audio device.
Single- and double-click both show and activate the existing Kora window immediately.
Show Kora is the bold default menu action; Settings opens only through its
explicit menu entry or existing commands. No click-sequence timer delays reveal
or interprets a second click as a different action.

Remaining target context menu (not an implemented capability list):

```text
Kora - Voice input unavailable       [read-only actual state]
Show Kora
Show questions
Mute Kora
Stop speaking
Work and queue...
Sessions and history...
Settings...
Check for updates
Exit Kora
```

Friendly names above are illustrative; populate from validated endpoint enumeration.
Use a native selection mark for the saved microphone preference and separate text for effective availability/listening, so selected never falsely means capturing.
Opening the menu refreshes bounded endpoint metadata without recording.
Keep unavailable selected devices visible with the reason; do not silently remove the preference or select a replacement.

Selecting a device saves the endpoint choice after revision validation but never implicitly enables capture.
If another endpoint is currently capturing, selecting a replacement closes that capture, invalidates its generation, and exposes Enable listening for the new endpoint.
"Choose/test microphone..." opens the native question card with richer details, permission help, explicit test consent, and the combined selection/enable action.
"Enable listening" is an explicit user request for the current displayed endpoint; it follows the same consent/readiness/session checks as onboarding.
If blocked, explain the reason and open recovery/help rather than leaving a disabled control as the only route.
"Mute Kora" follows the existing host intent: close input, stop speech, and clear audio; it does not cancel task execution.
"Stop speaking" affects only playback. Device selection, mute, enable, and refresh never silently approve queued work.

The immediate Show Kora action activates the presence/status surface; Sessions opens the list-plus-conversation workspace, and right-click opens the tray menu.
These routes follow [Coordinated Window Design](UI_Workspace_And_Windows.md); they do not open a new window per running session.
Tray activation never toggles recording as an implicit side effect.
All actions share existing host services and lifecycle/approval rules; Exit Kora still confirms affected work, and Check for updates installs nothing.
Expose accessible icon/menu names and textual state, not colour alone; omit sensitive task/account/content details from the tooltip.
During locked/disconnected/unknown session state, sensitive menus/prompts are hidden and capture/approval actions are denied, including late clicks.

Re-register the icon after Explorer/notification-area restart without restarting Kora or reopening capture.
Retain an accessible standard window/launcher route that reveals the existing single instance if the tray API fails or is unavailable.
Report tray failure visibly where possible; a missing tray icon must not strand a hidden application behind a voice-only recovery requirement.
If neither tray nor native window can expose trustworthy microphone state, close capture and require explicit re-enabling after the visible recovery route is restored.

Closing a prompt is distinct from exiting Kora, cancelling a task, denying an action, marking a session Done, or deleting it; label those choices explicitly.
Session list/switch/new/Done/delete and pending question controls are reachable without voice, with the same lifecycle validation and exact confirmation rules.
Failures include actionable information and truthful state, not a success indicator or a silent device fallback.
Voice readiness must not prevent local settings, task management, basic output, or setup; model-dependent answering remains unavailable when its provider is not ready.

## Native clipboard Find count

The existing native clipboard preview offers explicit complete nonoverlapping literal count and selected ordinal over only its already-admitted immutable capture. Enter/First, F3/Next and Shift+F3/Previous retain exact case/spaces, bounded one-line validation and no wrap; edits clear count and match immediately without a new read ([clipboard owner](Security_Data_Flows.md#delivered-r07-local-clipboard-preview---2026-10-07)).
The count is presentation, not source authority, disclosure permission or model approval. Invalid queries remain explicit rejection, not zero; private/owner/source loss clears the state and fences retained callbacks. No clipboard transfer or automatic action is added ([native Find](../src/Kora/ClipboardPreviewView.Find.cs), [headless contracts](../tests/Kora.Windows.IntegrationTests/ClipboardLiteralFindWindowTests.cs)).

## Release Gate

Test first launch with zero/one/multiple endpoints, duplicate names, absent speech assets, privacy denial, intentionally muted input, and no model/network/TTS.
Complete microphone selection and all confirmations using only the mouse.
Test device removal/replacement/default change during wake listening, command capture, transcription, TTS, prompt selection, and blocked device open.
Verify no capture before consent and none after lock/cancel/topology invalidation, including delayed callbacks and successful late opens.
Reconnection cannot automatically record; selected endpoint identity and saved/effective configuration remain distinct.
Generic open failures do not become invented "device busy" diagnoses.
Mouse/voice answers share prompt IDs, expiry, validation, and exactly-once commit; recovery cannot approve unrelated work.
Hidden presence/caption/voice-only settings do not strand the user; tray recovery and accessible controls remain available.
Test native tray/menu device selection and Enable listening with no usable microphone, including notification-area overflow, Explorer restart, stale menu selection, lock races, and tray API failure.
