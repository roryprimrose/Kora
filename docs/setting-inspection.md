# Inspect confirmed current settings

**Answer generation is unavailable in this build.** You can inspect settings
directly without AI; this separate question-and-answer review cannot enable a
local model or change a preference.

Open **Settings > Appearance**, choose **Inspect confirmed current settings with
a local model**, and enter one original question. Opening Settings or the
inspection window does not read settings for a model.

Choose **Inspect confirmed settings and review**. Read the complete source,
saved/default provenance, unchanged question and **NEW Local context conversation**
target. Separately choose **Confirm ONE tool-free LocalOnly request** to submit.
This is not the ordinary model-settings suggestion route: any recommendation is
inert and changing a preference still requires its separate Review/Confirm/Apply.

For the distinct tool-enabled review, select **Use read-only registered-setting
discovery tools** before inspecting. Read the registered metadata, the closed
permitted value IDs, full confirmed source, original question, local destination
and expiry; then choose **Confirm ONE settings-discovery LocalOnly request**.
Changing this choice retires the previous review and requires a fresh inspection
([native review owner](../src/Kora/SettingInspection/SettingInspectionPresenter.cs)).

Only this explicit local request advertises `settings.list` and `settings.get`.
The complete reviewed metadata uses a JSON table with named `columns` and
ordered `rows`. Every registered field and confirmed-reader classification is
preserved; column names appear once so repeated local requests leave room for
discovery and the genuine final answer within the unchanged cumulative byte limit.
List accepts bounded `offset`/`count` fields and returns canonical registered
metadata, scope, validation limits, suggested values, native-review classification
and whether a confirmed value reader is composed. Get accepts only one exact
registered `id`; only the twenty-three reviewed observations below can return values.
Other registered values are explicitly unavailable, not guessed or loaded from
another source ([closed discovery contract](../src/Kora.Core/Tools/SettingsDiscoveryTools.cs)).

Each list page has at most six records. The existing serial protocol keeps its
six-call, 15-second, 32-KiB cumulative input and 4-KiB cumulative output ceilings;
an oversized result or continuation is rejected whole, never truncated.
Only the original question and genuine final answer are retained; discovery
results are volatile lower-trust data, not approval or future read authority
([bounded loop](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.cs),
[exact reviewed binding](../src/Kora.Application/Dependencies/ModelTurnHost.SettingsDiscovery.cs)).

Exactly twenty-three registered observations are included: theme, reading text scale,
ordinary spoken-summary word/sentence caps, Kora-only playback volume,
device-default response mode, Details presentation mode, `appearance.presence-display`, the compound
`speech.voice` preference, the configured quiet-hours schedule and the eight
presence, the response-window hide delay and four capture-timing preferences below. Presence display
is a reviewed Boolean (`true` or `false`), not a claim that the presence renderer
is currently available or visible. Its saved/default provenance and source
invalidation follow the same rules as the other observations
([closed source](../src/Kora.Core/Configuration/SettingInspection/SettingInspectionReview.cs)).

For example, ask **Which Details presentation mode is actually confirmed?**
The complete review includes `responses.detail-presentation`: exactly `Offer`,
`LinkOnly` or `OpenAutomatically`, its saved/default provenance and the current
service revision. Confirmed absent storage means the existing `Offer` default,
not an inferred choice from a description or model suggestion. The persisted
value must match the already-observed service; malformed, unconfirmed, changed
or unavailable state requires existing recovery and a fresh explicit inspection.
Both answer modes use that same source, and `settings.get` returns its validated
mode value and exact text. Reading, reviewing, receiving a recommendation or
reopening a retained answer never writes the preference, opens Details, captures
audio or renews presentation/answer authority. A confirmed future preference is
not proof that anything opened or that a renderer is available
([confirmed reader](../src/Kora.Application/Configuration/SettingInspection/DetailPresentationConfigurationService.SettingInspection.cs),
[domain modes](../src/Kora.Core/Presentation/DetailPresentationPreference.cs)).

- `appearance.presence-timeout` - Confirmed unsaved default: 10. Units: seconds
- `appearance.response-timeout` - Confirmed unsaved default: 5. Units: seconds
- `appearance.presence-size` - Confirmed unsaved default: 360. Units: pixels
- `appearance.dot-size` - Confirmed unsaved default: 100. Units: percent
- `appearance.dot-density` - Confirmed unsaved default: 100. Units: percent
- `appearance.movement-speed` - Confirmed unsaved default: 100. Units: percent
- `appearance.speech-scaling` - Confirmed unsaved default: true. Units: Boolean
- `appearance.speech-scale-amount` - Confirmed unsaved default: 100. Units: percent
- `appearance.reduced-motion` - Confirmed unsaved default: false. Units: Boolean
- `notices.quiet-hours` - Confirmed unsaved default: Off. Units: Off or ordered weekly days/start/end/explicit zone
- `voice.command-start-wait` - Confirmed unsaved default: 5. Units: seconds
- `voice.reply-start-wait` - Confirmed unsaved default: 15. Units: seconds
- `voice.trailing-silence` - Confirmed unsaved default: 1. Units: seconds
- `voice.maximum-capture` - Confirmed unsaved default: 60. Units: seconds

Ask **Which response-window hide delay is configured, and is that the same as
presence inactivity or my ordinary task deadline?** The complete source includes
`appearance.response-timeout`: an exact integer from 1 to 60 seconds, with the
existing 5-second default only when absent storage agrees with the observed
appearance service. Its saved/default provenance and service revision are checked
again before submission, each discovery callback and final answer publication.
Malformed, unconfirmed or changed state blocks the whole source; a change and
return cannot revive an old review.

This is the configured response-window inactivity hide delay, separate from
presence inactivity and any task/provider deadline. It does not establish current
visibility, performance or the absence of
[visibility exceptions](settings-appearance-and-voice.md#independent-visibility-timeouts).
Both answer modes require full-source review and a separate one-use confirmation.
Only the original question and genuine final answer enter conversation retention;
inspection never writes a timeout, hides/shows a window or changes a task deadline.
Windows-native speech rate remains value-unavailable in this source.

## Dedicated Windows-native rate source

The source picker defaults to **ConfirmedSettings**, the complete twenty-three
values above. Choose **WindowsRate** explicitly for: **Which Windows-native rate
preference is saved, what configured rate is effective, and why does it not change
Kokoro?** Model text cannot choose a source. Changing the source, question or
discovery choice clears the prior review and output; inspect and confirm again.

This separate complete profile contains only `speech.voice` and
`speech.windows-rate`. Review the full selected provider/voice preference,
saved/default provenance, desired native integer, configured effective integer
or explicit `null`, support, provider revision and rate-service revision, original
question and new local destination before separately confirming one request.
Native units range from -10 through 10; the absent preference is 0 only when
confirmed disk absence matches the observed service's default.

Effective `null` means an explicitly observed unsupported/unavailable configured
mapping, not zero or an assumed normal speed. Windows-native units apply only to
Kora's Windows synthesizer; they do not change Kokoro synthesis. Configured
effective/support is not actual playback speed, provider qualification, ready
voice, acoustic alignment or permission to speak. This source enables nothing.

Unobserved, held, malformed, unconfirmed or changed rate/provider state makes
this entire dedicated source unavailable. Inspection reads and validates off the
UI thread; it never refreshes/reloads/observes either service, repairs a preference,
probes a provider/account/network, invalidates output or starts synthesis.
Both bindings are checked at model/tool/final boundaries and after awaited work.
The default full source still excludes rate and does not require rate availability.

Optional `settings.list`/`settings.get` expose only these two reviewed entries,
with a closed `WindowsRate` profile and typed rate observation. A get outside
this profile is unavailable. Tool-free and discovery answers retain only the
original question and genuine final answer, with one-use confirmation, original
channel, cancellation, expiry, terminal audit and physical resource join unchanged.
Runtime local answer generation remains unavailable independently in this build.
See the [typed profile](../src/Kora.Core/Configuration/SettingInspection/SettingInspectionReview.cs)
and [read-only rate reader](../src/Kora.Application/Configuration/SettingInspection/WindowsSpeechRateConfigurationService.SettingInspection.cs).

For capture, ask "Why does capture stop or wait, and which command-start,
reply-start and trailing-silence timings are configured?" The complete review
includes all four exact timing values, units and saved/default provenance.
Fractional seconds retain domain precision (up to seven fractional digits),
without rounding or converting to whole seconds. The authoritative timing
service must already agree with the saved/default observation at its revision.
These preferences describe future eligible captures, not current microphone
state, measured acoustic behavior or permission to listen. Inspection never
starts capture, changes timing or repairs an unconfirmed preference.

For example: "Why does Kora disappear so quickly, and what presence size and
movement settings am I using?" Both modes review the full source before a
separate one-send confirmation; neither changes these preferences.
Reduced motion `false` means follow Windows, not force motion; `true` freezes
presence particles. These are confirmed saved/default intentions, not proof of
current visibility, rendered size, animation, Windows motion state or performance.
The appearance values must all match the live service and saved/default provenance
at its observed revision. A change during review, tool work or publication retires
the original source and requires fresh inspection
([confirmed appearance reader](../src/Kora.Application/Configuration/SettingInspection/AppearanceConfigurationService.SettingInspection.cs)).

Quiet-hours questions such as "Which quiet-hours schedule is configured, and why
might completion speech be quiet?" review exact `Off` or canonical
`weekly Mon,Wed,Fri 22:00 07:00 UTC` intent with saved/default provenance.
The host reads the strongly typed schedule from the authoritative quiet-hours
service and validated preference store without reloading, recovering or renewing
its state. `settings.get` returns a typed `quietHours` projection, never an integer
cast or arbitrary preference text; existing scalar results keep their `value` shape.
This does not determine current quiet-now, output availability or speech consent.
No clock evaluation, scheduler, quiet-hours write, speech-admission notification,
capture, listening or playback is caused by inspection.

For example, ask **Which installed speech provider and voice are configured?**
The complete review includes the exact configured provider ID and voice ID,
saved/default provenance and future-only semantics. `settings.get` returns a
typed `selection` containing `providerId` and an optional `voiceId`, not a scalar
or arbitrary preference text. An absent voice ID means that provider's advertised
default; the exact default voice is **not resolved** by this read. Confirmed absent
storage means the domain default `windows-sapi` with that default-voice policy,
not a fabricated installed voice ID.

The existing atomic selection reader also preserves its legacy-file precedence.
The selection must match the service's already-observed selection and provenance.
No provider/voice catalogue is enumerated or disclosed. A saved choice can refer
to unavailable assets; this read does not establish installation, availability,
effective playback, profile qualification or permission to speak. A selection
change or observed source failure retires an earlier review, including an
observed change-and-return.

Response timeout and Windows speech rate remain value-unavailable
([closed source](../src/Kora.Core/Configuration/SettingInspection/SettingInspectionReview.cs)).
No account, device, permission, privacy, credential, session, path or arbitrary
file content is read into this source. No setting is saved, applied or reset.
Service observations are independent, not an atomic cross-service snapshot.
Saved preferences must match the live service state; missing files mean a
confirmed default only when that service has actually observed that default.
Malformed, unconfirmed, externally changed or unavailable state blocks review.
Use existing setting recovery and explicitly inspect again; inspection never
silently reloads or applies an external edit.

The review expires after two minutes without renewal. Question edits, cancellation,
source revisions, privacy/call/input/owner changes or closing retire the review.
Confirmed state is read again before disclosure and across model/storage awaits.
Observed changes, including change-and-return, invalidate earlier observations.
Unobserved external filesystem history cannot be detected or certified.
Cancel closes answer authority immediately, but the operation remains owned until
source/model work physically joins; retained request receipts are not rolled back.
This ownership is established before native busy-state notifications or source
callbacks run. A Cancel or Close triggered during startup still waits for that
exact inspection or confirmed-answer operation; it cannot report completion by
joining an earlier request.

A qualified local runtime is required. The actual answer, unsupported response or
explicit unavailable/unconfirmed outcome is shown without automatic speech.
There is no hosted fallback, memory write, export or automatic retry.
The default inspection remains tool-free; the opt-in discovery mode permits
only the two read-only settings tools, never a setting write or another tool
family ([review policy](../src/Kora.Core/Configuration/SettingInspection/SettingInspectionReview.cs)).
Model interpretation is not semantic verification; compare it with the complete
reviewed values. A saved preference does not establish runtime readiness.
Only the original question and genuine final conversation result use the existing
conversation retention policy; source metadata is not copied into history.

The inspection surface uses original native/typed input and mandatory separate
native one-send review. Existing voice Settings navigation remains navigation
only, not inspection, source consent or a completed answer.
