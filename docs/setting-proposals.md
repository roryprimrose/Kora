# Review a registered setting suggestion

Ask for a suggested change to an existing supported Kora preference in an
Active conversation. An admitted model's answer is **inert text**, never a
command, approval or write receipt.

Only the following settings support this workflow. The exact option IDs are
shown because the suggested command must use them; ordinary Settings controls
do not require you to remember these names.

## One answer, independently reviewed members

The original successful retained answer may contain one existing suggestion, or **2-8 canonical commands**, each on its own LF-delimited line, with **at most 3072 UTF-16 characters** in the complete answer. Every setting ID must be known and unique, including Set versus Reset of the same ID.
No blank lines, trailing newline, CRLF, numbering, code fences, commentary or partial parsing is admitted ([whole-answer parser](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingSuggestionCollection.cs)).

For example, the complete inert answer can be:

```text
set settings.appearance.theme-and-reading.theme to dark
set settings.sessions.execution.active-deadline-minutes to 10
set settings.speech-audio.output.playback-volume to 0
```

In the original Active conversation, choose **Inspect setting suggestions...**. Both native conversation sizes show the complete original answer and an initially unselected member list. Choose exactly one ID, then **Review this one chosen setting**.
Read its authoritative current/proposed/default values, saved/default provenance, scope and effects. Review saves nothing; **Confirm exact setting change** is a separate original-user action ([native workflow](../src/Kora/RegisteredSettings/SessionsViewModel.RegisteredSettings.cs)).

That selection consumes the collection chooser. To consider another member, deliberately inspect the same original answer again, choose that member, review fresh authoritative values and separately confirm. Nothing selects or applies the next member.
A confirmation never covers all members, creates model authority, or establishes a cross-store transaction. Earlier confirmed effects remain; there is no batch retry or rollback ([native effect regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SettingSuggestionCollection.cs)).

Existing single-command and Undo behavior remains independent. The exact per-setting commands below can select one supported member of a fully validated collection; older family phrases keep their single-answer restrictions ([command owner](../src/Kora.Application/ViewModels/MainViewModel.VoiceCaptureTimingSuggestions.cs)).
Native review controls retain their original source restrictions: clicking a voice-originated answer does not relabel its source.
Session/generation/source/page, private control, host ownership, call policy, preference revision, expiry and cancellation checks remain in the existing per-setting owners ([review owners](../src/Kora.Application/Configuration/AppearanceSuggestionReview.cs), [deadline owner](../src/Kora.Application/Configuration/OrdinaryTurnDeadlineSuggestionReview.cs)).

An unconfirmed persistence/audit/readback outcome may have written the chosen value. The chooser and confirmation are retired; inspect Settings and audit receipts before any fresh deliberate review.
There is no automatic continuation, retry, rollback, provider trial or new profile enablement ([recovery regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SettingSuggestionCollection.cs)).

## Supported members

The review channels below follow the [closed registry](../src/Kora.Core/Configuration/RegisteredSettings/RegisteredSettingRegistry.cs) and its [review command owner](../src/Kora.Application/ViewModels/MainViewModel.VoiceCaptureTimingSuggestions.cs).

- `settings.appearance.theme-and-reading.theme` - Suggested value: `system`, `light`, `dark`. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.theme-and-reading.reader-text-scale` - Suggested value: Integer 75-200 percent. Review channel: Native or exact typed/current-name voice review; preserve the reviewed channel
- `settings.appearance.theme-and-reading.reduced-motion` - Suggested value: `true`, `false`. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.presence.show` - Suggested value: `true`, `false`. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.presence.presence-timeout` - Suggested value: Integer 1-60 seconds. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.response-window.response-timeout` - Suggested value: Canonical integer 1-60 seconds, default 5. Review channel: Native or exact typed/activated-voice review
- `settings.appearance.presence.presence-size` - Suggested value: Integer 240-600 pixels. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.presence.dot-size` - Suggested value: Integer 50-200 percent. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.presence.dot-density` - Suggested value: Integer 25-200 percent. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.presence.movement-speed` - Suggested value: Integer 25-200 percent. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.presence.speech-scaling` - Suggested value: `true`, `false`. Review channel: Native or exact typed/current-name voice review
- `settings.appearance.presence.speech-scale-amount` - Suggested value: Integer 0-200 percent. Review channel: Native or exact typed/current-name voice review
- `settings.speech-audio.output.summary-words` - Suggested value: Integer 1-80. Review channel: Native or existing exact typed/activated-voice review
- `settings.speech-audio.output.summary-sentences` - Suggested value: Integer 1-3. Review channel: Native or existing exact typed/activated-voice review
- `settings.speech-audio.output.playback-volume` - Suggested value: Integer 0-100. Review channel: Native or existing exact typed/activated-voice review
- `settings.responses.output.default-mode` - Suggested value: Exact `Hybrid`, `VoiceOnly`, `VisualOnly`. Review channel: Native or exact typed/activated-voice review
- `settings.responses.presentation.detail-presentation` - Suggested value: Exact `Offer`, `LinkOnly`, `OpenAutomatically`. Review channel: Native or exact typed/current-name voice review
- `settings.speech-audio.output.windows-rate` - Suggested value: Canonical integer -10 through 10, normal 0. Review channel: Native or exact typed/activated-voice review
- `settings.speech-audio.quiet-hours.quiet-hours` - Suggested value: `Off` or one complete explicit weekly days/start/end/zone schedule. Review channel: Native or exact typed/current-name voice review; preserve the reviewed channel
- `settings.speech-audio.output.voice` - Suggested value: Exact installed `provider / voice ID` supplied in your request. Review channel: Native or exact typed/activated-voice review
- `settings.speech-audio.input.command-start-wait` - Suggested value: Exact decimal 2-10 seconds, default 5. Review channel: Native or exact typed/current-name voice review
- `settings.speech-audio.input.reply-start-wait` - Suggested value: Exact decimal 5-60 seconds, default 15. Review channel: Native or exact typed/current-name voice review
- `settings.speech-audio.input.trailing-silence` - Suggested value: Exact decimal 0.5-3 seconds, default 1. Review channel: Native or exact typed/current-name voice review
- `settings.speech-audio.input.maximum-capture` - Suggested value: Exact decimal 10-60 seconds, default 60. Review channel: Native or exact typed/current-name voice review
- `settings.sessions.execution.active-deadline-minutes` - Suggested value: Canonical whole minutes 1-60, default 5. Review channel: Native or exact typed/current-name voice review

### Exact per-setting commands

For appearance members, detail presentation, quiet hours, capture timings and the ordinary-turn check-in interval, use `review setting suggestion <exact ID>`, then separately `confirm setting change <exact ID>` or `cancel setting review <exact ID>`.
For example, **"Kora, review setting suggestion settings.appearance.theme-and-reading.theme"**, then **"Kora, confirm setting change settings.appearance.theme-and-reading.theme"** selects and confirms only that member of the host-pinned successful Active-session answer ([grammar](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingSuggestionCommand.cs)).

Voice requires existing consent/readiness, the current name, a clear call state and complete current/proposed/default/scope readback through the speech/privacy policy. Unavailable playback refuses review or confirmation; a later input cannot silently change the reviewed channel. Source, setting, privacy, owner, consent, name or call changes require a fresh review. These commands use the same per-setting writers, never a generic model setter or an approval for all ([review and effects](../src/Kora.Application/ViewModels/MainViewModel.VoiceCaptureTimingSuggestions.cs)).

For example, the complete answer may be `set settings.appearance.theme-and-reading.theme to dark`,
`set settings.appearance.theme-and-reading.reduced-motion to true`, `set settings.appearance.presence.movement-speed to 50`,
`set settings.speech-audio.output.summary-words to 40`, `set settings.speech-audio.output.playback-volume to 30`, or
`set settings.responses.output.default-mode to VoiceOnly`.
For future ordinary tasks, a single-command answer or collection member must be exactly
`set settings.sessions.execution.active-deadline-minutes to 10` (or another canonical integer 1-60),
or `reset settings.sessions.execution.active-deadline-minutes` with no value.
Choose **Inspect setting suggestions...** on that exact successful answer in the
original Active conversation. Read the current saved/default, effective and
proposed minutes, default five minutes, and future-only device-local scope.
Review changes nothing. Separately confirm in the same current native surface
within 60 seconds, or Cancel. Confirmed atomic persistence, audit and readback
are required before future dispatch uses it; Reset restores unsaved five minutes.
The value is the ordinary-turn check-in interval; running turns keep the interval
and check-ins they started with. Source/page replacement, hide/reopen, changed preference or host/call
authority requires fresh inspection. An uncertain save may have persisted:
inspect Settings and audit receipts, with no automatic retry or rollback.
The exact per-setting commands above provide typed/voice review and confirmation; they add no deadline undo, current-value
discovery authority or automatic allowance inference. Direct original-user
controls remain independent ([check-in interval controls](settings.md#ordinary-turn-check-in-interval)).
For slower Windows speech, the complete retained answer may be
`set settings.speech-audio.output.windows-rate to -1`. Rate alone permits canonical negative integers;
plus signs, negative zero, padding, leading zeroes, suffixes and commentary are rejected.
Other numeric speech suggestions use canonical decimal digits, without signs,
leading zeroes, fractions or commentary. Mixed registered settings require the complete collection grammar above.
Batch application, relative changes and unregistered setting families are not admitted.
Response-mode answers require the exact spelling and case shown above; numeric
enum values, aliases, surrounding commentary and batch application are rejected.
Presence suggestions likewise require the exact lowercase syntax and IDs above,
canonical decimal integers or lowercase `true`/`false`, with no surrounding text.
Response-timeout suggestions use the same canonical lowercase syntax, for example `set settings.appearance.response-window.response-timeout to 15`. This is the response-window inactivity hide delay, not a provider/request deadline ([existing preference](settings-appearance-and-voice.md#independent-visibility-timeouts)).
Native renderer selection is not an admitted model suggestion.
For detail presentation, a single-command answer or collection member must be exactly `set settings.responses.presentation.detail-presentation to Offer`, `set settings.responses.presentation.detail-presentation to LinkOnly`, `set settings.responses.presentation.detail-presentation to OpenAutomatically`, or `reset settings.responses.presentation.detail-presentation`.
Aliases, different case, numeric values, surrounding text and batch application are rejected ([parser](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingSuggestions.cs)).
Choose **Inspect setting suggestions...** on that exact successful answer in the original Active conversation.
Review shows the actual saved value (or unsaved Offer default), exact proposed choice and future-only shared device-local scope; it changes nothing.
Separately confirm in the same current native surface within 60 seconds. The existing Details owner performs validation, audited atomic persistence and confirmed readback.
Reset explicitly saves the owner's Offer default, not file deletion ([review adapter](../src/Kora.Application/Configuration/DetailPresentationSuggestionReview.cs), [native owner](../src/Kora.Application/Configuration/DetailPresentationConfigurationService.cs)).
No answer opens, replays or gains publication authority from the suggestion, Review or retained history.
Source/page replacement, hide/reopen, changed preference revision, privacy, ownership or call admission requires a fresh review; uncertain saves require explicit Settings/audit inspection, not retry or rollback.
The existing native/exact typed/current-name activated Details commands retain their independent channel policy; the per-setting suggestion commands add separate reviewed confirmation, not model execution or confirmed-value inspection ([suggestion route](../src/Kora.Application/Configuration/DetailPresentationSuggestionReview.cs)).
During a protected call, a fresh native appearance review and separate local
confirmation remain available under the table's existing channel restrictions.
They never clear call protection or enable speech. A changed call observation,
private host or source requires a fresh review; a later click cannot relabel a
voice-originated suggestion as an original local source.

For quiet hours, a single-command answer or selected collection member may be
`set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon,Tue,Wed,Thu,Fri 09:00 17:00 UTC`,
`set settings.speech-audio.quiet-hours.quiet-hours to Off`, or `reset settings.speech-audio.quiet-hours.quiet-hours`.
Use distinct days in Mon-Sun order, exact 24-hour times and an explicitly requested
installed zone ID (including spaces where the ID requires them). Missing zones,
duplicate/reordered days, equal start/end, extra fields, commentary and batch application
are rejected. Kora never infers your local zone.
Native review reads the actual current saved/effective schedule, shows the full
proposal and default Off, and expires after 60 seconds. Confirming separately
uses the same audited atomic save/readback as Settings. Reset removes the saved
schedule and restores unsaved Off; explicit Set Off saves Off.
Only future already-consented proactive completion speech is constrained.
Visual notices, ordinary requested answers, listening, consent, in-flight answers
and call/privacy protections do not change; suppressed completions never replay.
Hide/reopen, source replacement, cancellation, expiry or changed host authority
requires a fresh review. Unconfirmed saves remain unavailable, not successful.
Native Cancel remains available while quiet-hours source validation is awaiting completion; it retires that review or confirmation without requesting a new write. It does not undo an already persisted write ([review owner](../src/Kora/RegisteredSettings/SessionsViewModel.QuietHoursSuggestions.cs)).

For capture timing, a single-command answer or selected collection member may be `set settings.speech-audio.input.trailing-silence to 2.5000001`, `set settings.speech-audio.input.maximum-capture to 40`, or `reset settings.speech-audio.input.maximum-capture`.
Seconds use a canonical dot decimal with at most seven fractional digits; no exponent, suffix, padding, redundant zeros, rounding or batch application is accepted.
Review reads the authoritative current timing service and shows all four old/new/default values and saved/default provenance. Maximum capture supports only 10-60 seconds and reset restores 60, without changing independent review/permission lifetimes or the hard resource envelope.
Separate native or exact per-setting command confirmation saves only the selected field's change, preserving companions ([timing review](../src/Kora.Application/Configuration/VoiceCaptureTimingSuggestionReview.cs)).
Timing and appearance use distinct review owners; an appearance review cannot accept a timing Reset.
The save affects future eligible captures only; it never replaces an in-flight snapshot, opens a microphone, selects a provider or grants consent.
An unavailable timing service blocks review. No model result can confirm or apply a preference.

For an [installed voice](voice-and-audio.md#review-an-installed-voice-suggestion), supply its exact qualified ID in your request. A single-command answer or selected collection member must be `set settings.speech-audio.output.voice to <provider / voice ID>`.
Kora validates that exact installed pair privately; the model cannot enumerate choices, select a provider alone, download assets or invent an available voice ([parser](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingSuggestions.cs)).

## Propose one Reset

A single-command answer or selected collection member may instead be exactly `reset <exact ID>` for one setting in the table except `settings.speech-audio.output.voice`, for example `reset settings.speech-audio.output.playback-volume`.
Installed voice remains Set-only and requires an exact installed pair. No value, model-supplied default, aliases, commentary or batch application is accepted ([parser](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingSuggestions.cs)).

Use the same separate review and confirmation below. Review resolves the default through the host, shows current and proposed values/provenance and preserves the exact source and original channel. Reset does not mean every owner removes its saved preference:

- Appearance saves the option's default as a **saved** value when changed. If it already equals the default, Reset is unchanged and preserves its existing saved/default provenance; other appearance options are unchanged ([owner](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs)).
- Response-timeout Reset follows those same appearance-owner semantics with the authoritative 5-second default. It retains its existing native/typed/activated-voice review, 60-second expiry and original-channel call/privacy checks; other appearance members additionally support the exact per-setting commands above ([review](../src/Kora.Application/Configuration/AppearanceSuggestionReview.cs)).
- A summary cap saves the complete pair with that cap reset and the known companion unchanged. An unreadable companion blocks review; it is never defaulted ([owner](../src/Kora.Application/Configuration/SpeechConfigurationService.cs)).
- A capture timing Reset saves the complete timing tuple with only that field restored to its default and both known companions unchanged; it does not remove the saved tuple ([owner](../src/Kora.Application/Configuration/VoiceCaptureTimingConfigurationService.cs)).
- Volume and Windows rate remove their saved preference and use the authoritative **unsaved default** ([volume](../src/Kora.Application/Configuration/PlaybackVolumeConfigurationService.cs), [rate](../src/Kora.Application/Configuration/WindowsSpeechRateConfigurationService.cs)).
- Response mode saves **Hybrid**, matching native Reset; it does not remove the preference or change session/task/call overrides ([native route](../src/Kora.Application/ViewModels/MainViewModel.ResponseModeConfiguration.cs)).
- Detail presentation explicitly saves **Offer**, matching native Reset, after separate native confirmation. It does not open or replay any retained answer ([review owner](../src/Kora.Application/Configuration/DetailPresentationSuggestionReview.cs)).

Cancel requests no write. Reset grants no model undo authority and adds no settings, provider/device, consent, grant, retention or speech operation.
Existing review-channel restrictions and uncertain-write recovery remain unchanged ([review owners](../src/Kora.Application/Configuration/AppearanceSuggestionReview.cs), [volume review](../src/Kora.Application/Configuration/PlaybackVolumeSuggestionReview.cs)).

## Review, confirm or cancel

1. In Sessions or its compact conversation, choose **Inspect setting suggestions...**
   on the exact retained successful answer. The supported IDs and bounds are
   listed beside the review. Opening or reading that list saves nothing. For a collection, inspect the complete source, choose one member and then choose **Review this one chosen setting**.
2. Inspect the exact current/proposed value, saved/default provenance, units,
   shared device-local scope and effects. Speech limits show **both** caps and
   preserve the companion cap. Volume shows desired/effective percentages and
   explains that zero blocks future synthesis while retaining full visual output.
   Response mode shows saved/default provenance, desired and configured effective
   modes, the exact proposal, future-output timing and mandatory visual/privacy/call
   exceptions. It changes the shared device default, not session/task/queue/call overrides.
   Windows rate shows provider/support, saved/default provenance and desired/effective
   native units (-10 through 10, normal 0), not percentages or a universal speed scale.
   It uses the same guarded, validated writer as Settings > Speech & audio.
   Capture timing likewise uses its existing timing writer, requires separate current native or exact per-setting confirmation, and expires after 60 seconds ([timing owner](../src/Kora.Application/Configuration/VoiceCaptureTimingSuggestionReview.cs)).
   Cancel remains available while its source check or confirmation is awaiting. Late completions cannot revive the cancelled review.
   A write already started is joined, not rolled back; an unconfirmed save requires Settings and audit inspection, never automatic retry.
   Only the already available Windows provider/adapter can apply; Kokoro is unchanged.
   Installed voice review shows both current/proposed provider and voice, the current effective voice, saved/default provenance and the retained-answer/installed-catalogue binding. Confirmation saves the pair atomically, then checks exact persisted/current readback ([review owner](../src/Kora.Application/Configuration/InstalledSpeechVoiceSuggestionReview.cs)).
   Presence changes affect the existing display and animation immediately after a
   confirmed save. Disabling presence hides it; speech scaling only changes its
   animation, never speech permission, synthesis or playback.
   Reduced motion freezes presence particle movement in both animation modes.
   False/reset follows Windows and cannot enable motion against Windows reduced
   motion. Speech sizing and brief colour and visibility transitions remain independent.
   Response timeout changes only the existing inactivity hide delay. Always show, presence timeout, questions, approvals and response action links retain their existing visibility behavior ([visibility rules](settings-appearance-and-voice.md#independent-visibility-timeouts)).
3. Separately choose **Confirm exact setting change** to consume this review
   once through the same validated, audited writer as the existing controls.
   Or choose **Cancel setting review**; no new write is requested.

Keyboard activation of **Inspect setting suggestions...** moves focus to the
complete readback in either conversation view (the complete original source for a collection). Choosing and reviewing one member then exposes its independent confirmation. Focus and Enter on the readback
do not confirm a change. **Escape** from the readback or its confirmation/cancel
buttons cancels only this setting review and returns focus to the same answer's
review action when that exact source is still available. Escape outside these
review controls keeps its existing search/window behavior. After cancellation,
review the same answer again and confirm separately; no new model request is
needed. Confirmation likewise returns to the source unless focus has moved
elsewhere while the operation was pending.

Only one native setting review is active at a time. A new review retires the
old one. The original request, answer, session, preference revision, private
control/ownership and call admission remain bound throughout source checks and
confirmation. A copied message, stale page, changed settings or a changed source
cannot silently select a newer answer. Speech, volume and response-mode reviews expire after
60 seconds, including Windows rate, response timeout and installed voice. Closing or losing private control retires the review.

**Cancel setting review** remains available while review or confirmation is checking its source. Cancellation retires that exact review, including work that has not returned yet; a late result cannot restore confirmation or authorize a new write. Wait for the operation to finish, then explicitly review the retained answer again and confirm its fresh current/proposed values.
This also applies to the installed provider/voice pair and capture timing review in both conversation windows; a fresh confirmation still requires the exact installed catalogue or complete timing tuple and persisted/current readback ([shared review owner](../src/Kora/RegisteredSettings/SessionsViewModel.RegisteredSettings.cs), [timing review](../src/Kora/RegisteredSettings/SessionsViewModel.VoiceCaptureTimingSuggestions.cs)).
Cancellation is not rollback: if persistence has already started, inspect Settings and the exact audit receipts before a fresh review. Unconfirmed saves are never automatically retried ([shared review owner](../src/Kora/RegisteredSettings/SessionsViewModel.RegisteredSettings.cs)).

## Activated voice and mandatory exceptions

The existing exact **review speech limit suggestion**, **confirm speech limit
change**, **cancel speech limit review** and **review volume suggestion**,
**confirm volume change**, **cancel volume review** operations remain available.
Response mode uses **review response mode suggestion**, **confirm response mode
change**, and **cancel response mode review** through the same retained-source
and admitted preference writer as native review.
Activated voice requires the current assistant-name prefix, voice consent and
eligible call policy. They use the exact host-pinned successful session request,
never a guessed latest answer. No new static setting aliases are added; these
review commands do not execute model text as a direct setting command.
Windows rate uses **review rate suggestion**, **confirm rate change**, and
**cancel rate review** against that same exact successful-submission pin.
Response timeout uses **review response timeout suggestion**, **confirm response timeout change**, and **cancel response timeout review**, using the same exact retained answer and existing validated, audited appearance writer ([shared review](../src/Kora.Application/Configuration/AppearanceSuggestionReview.cs), [command route](../src/Kora.Application/ViewModels/MainViewModel.ResponseTimeoutSuggestions.cs)).
Installed voice uses **review installed voice suggestion**, **confirm installed voice change**, and **cancel installed voice review**, with the same original-source and channel restrictions ([commands](../src/Kora.Application/Configuration/InstalledSpeechVoiceSuggestionCommand.cs)).

Original voice provenance survives later typed/native confirmation; a protected
or unknown call cannot be laundered into local UI authority. Other appearance settings stay under their existing authoritative owners: default native review still requires an original local UI request; the [exact per-setting commands](#exact-per-setting-commands) additionally provide reviewed typed/current-name voice routes without relabelling. Authentication, secure
native workflows, privacy and pending question/approval exceptions are unchanged.
A generic "yes", the model's answer or the original request cannot confirm.

## Recovery and availability

After a confirmed registered change, [Undo the last settings change](settings.md#undo-the-last-registered-settings-change) offers one exact run-only preference restoration through separate review and confirmation. A model suggestion cannot invent the prior value or create undo authority; the host receipt and current authoritative writer decide eligibility ([undo owner](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).
Windows rate and installed voice are not added to that undo subset; direct Reset remains available
through its existing admitted controls.
Response timeout supports the same separate native/typed/activated-voice undo review and confirmation. Undo restores one compatible saved value or the unsaved default, with no redo or provider effect ([undo writer](../src/Kora.Application/Configuration/RegisteredSettings/AppearanceConfigurationService.Undo.cs)).

Review and cancellation never invoke a model or replay an answer. Voice review speaks only the exact preference readback through the existing speech/privacy policy ([readback helper](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingSuggestions.cs)). Confirmed speech changes apply to the **next** eligible ordinary speech,
not truncation or regeneration of the current answer. No system/device/call
volume, microphone, consent, grant or unrelated preference is changed. Only `settings.speech-audio.output.voice` changes the provider together with its exact installed voice ([atomic writer](../src/Kora.Application/Configuration/SpeechConfigurationService.cs)).
Windows rate applies only to future eligible Windows synthesis. It never switches
provider, sets system speech speed, qualifies an adapter or claims acoustic results.

Response-mode confirmation affects the **next** eligible response only. Even
`VoiceOnly` retains the complete visual answer for warnings, security, questions,
approvals, interrupted or unavailable speech and other mandatory recovery.
Privacy and call suppression always win; saving a mode never grants speech
permission or restarts the selected answer.

A failed terminal audit or readback can follow a persisted write. **Unconfirmed
is not success or rollback.** Inspect Settings and audit receipts, explicitly
repair unavailable/unconfirmed state where required, then start a fresh review.
There is no automatic retry, rollback or successful-write fallback.

Unqualified/unavailable models remain unavailable. **This build cannot generate
new model answers**; it approves no local model and hosted account-use approval
is unavailable. Review cannot install or enable one. Use [Settings](settings.md)
for direct controls and recovery without AI.
