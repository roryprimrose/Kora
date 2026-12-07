# Assistant and Activation Name

Status: configurable assistant display and local command name implemented;
production wake-word profiles remain proposed.

Related: [User Configuration](User_Configuration.md),
[Interaction Fallback](Interaction_Fallback.md), and
[Acceptance Criteria](Acceptance_Criteria.md).

The approved [local speech-input design](Speech_Input.md) separates wake-name
detection from transcription, optional speaker observations and action routing.
Its configurable provider/resource profiles do not make every valid display
name a qualified wake phrase or enable production wake.

## Implemented Product Behaviour

The assistant name defaults to "Kora". One device-local configured name is used
consistently for:

- Main and Settings window titles, branding, and explanatory text.
- System-tray Show, Settings, and Exit labels and the tray tooltip.
- Built-in command phrases, descriptions, and the optional spoken command
  prefix.
- Visual responses, spoken responses, listening guidance, and voice preview.

The fixed product name "Kora" is always accepted alongside a committed custom
name for every command, prefix and name-activation check, including voice
approvals and name-gated settings (user decision, superseding the earlier
custom-only rule). Matching is case-insensitive with the same delimiters as
the configured name, and the longest accepted name wins when a custom name
begins with "Kora". Only "Kora" is added: any other previous custom name is
retired as a command prefix and is not retained as an alias. A custom name
whose phrases would route to a different action than a "Kora" phrase is
rejected before persistence. Tray and mouse controls remain available if the
user cannot use either name.

The active name is required to begin an unsolicited spoken turn, not to answer
every host-owned question. While the host question service has opened a
bounded conversational reply turn, a schema-valid answer such as "Yes", "No",
or an option name is accepted without a prefix and is bound to that exact
question/revision. Expiry returns to normal activation-name behavior. This
does not retain an old assistant name as an alias or create an unbounded
conversation microphone.

The product and host identity do not change. The executable remains `Kora.exe`;
assemblies, namespaces, icon resources, publisher/trust identity, internal IDs,
`%LOCALAPPDATA%\Kora`, `%APPDATA%\Kora`, and `kora-YYYYMMDD.log` remain fixed.
Internal diagnostics may identify the Kora product without changing
user-facing assistant identity.

## Settings and Persistence

The single-instance Settings window exposes the shared typed `settings.speech-audio.input.name`
state. Native **Apply name / Reset name to Kora**, exact typed commands and
explicitly activated voice share the same audited host configuration workflow.
Schema/default/bounds/revision/provenance are discoverable with
`list assistant settings` and `get settings.speech-audio.input.name`; exact `set/reset` accepts
only this one existing display/PTT command-prefix option. Model mutation remains
unavailable. See [the bounded contract](User_Configuration.md#delivered-bounded-assistant-displayptt-prefix-r10).

Implemented legacy validation accepts 1-3 words and at most 32 UTF-16 characters.
Letters, numbers, spaces, apostrophes, and hyphens are supported. Whitespace is
trimmed and collapsed. Blank, over-length, over-word-count, punctuation, and
separator-only values are rejected visibly without changing the active name.
Names that would make two built-in phrases route to different actions are also
rejected before persistence.

The normalized value is atomically stored at
`%LOCALAPPDATA%\Kora\Preferences\assistant-name.txt`. A missing preference uses
"Kora". Invalid saved data is reported as a failed setting load rather than
silently substituted. Access and I/O failures leave the prior name active.

Every requested name mutation emits correlated configuration-write audit
events. Outcomes distinguish succeeded, denied invalid input, cancelled
no-change requests, access denial, and I/O failure. Audit records and ordinary
diagnostics do not include the chosen name.

## Local Command Switching

The current Windows bootstrap uses the installed local speech-recognition
engine with an exact host-owned grammar. It recognizes catalogue phrases with
or without the configured name prefix; it is not the final continuous
wake-word detector.

Before a changed name is persisted, capture is retired and confirmed quiescent;
stale transcripts/completions and queued callbacks cannot route or replay.
If listening was on, it then resumes through the startup readiness path under
existing consent and gates; the microphone stays closed until a new PTT
([decision](Decision_Register.md#listening-survives-an-assistant-rename---2026-12-07)).
A rename/reset never turns listening on when it was off, never opens the
microphone and never clears an existing run hold.
The next activation generates grammar from the new name and "Kora", including
session discovery and artifact routing. A previous custom prefix is absent and
is no hidden alias.

Until persistence and terminal audit succeed, the previous name remains effective.
After replacement with unconfirmed audit/application completion, prefix routing
is unavailable until explicit inspection/recovery; no success is claimed.
Malformed/unreadable saved state likewise disables prefix/capture visibly.
If the new grammar cannot start on the next explicit PTT, the saved/display name remains committed, capture
stays unavailable, and the failure is shown visually; the old grammar is not
silently restored.

## Future Natural-Language / Model Rename

Once model-backed natural-language settings are added, rename must call the same
validated setting operation as the native Apply control. The model may propose
a value but cannot write the preference file, alter binary/product identity,
retain aliases, or bypass validation and audit.

Ambiguous spelling or pronunciation requires clarification before commit.
Material changes are shown exactly and any spoken acknowledgement follows the
effective speech, call, privacy, mute, and output-device policy. A preparation
or calibration utterance is not a task command or action approval.

## Production Wake-Word Requirements

Supporting a custom name in the current exact Windows command grammar does not
prove support for an always-on custom wake detector. The current PocketSphinx
wake stage binds one exact `keyphrase` per profile, so the "Kora" command
alias does not extend hands-free wake detection; a custom wake name still
requires its own qualified profile. A production detector must
advertise and validate the names/languages it actually supports and satisfy the
quality, false-activation, playback-rejection, privacy, and resource gates in
[Acceptance Criteria](Acceptance_Criteria.md).

Detector/profile preparation must be local and protected. It cannot modify
Kora binaries, embedded skills, trust policy, or executable loading roots, and
it cannot accept arbitrary model URLs, scripts, plugins, or paths from a model
or skill. Optional calibration audio is bounded, local, memory-only, and
discarded after the declared operation.

Atomic detector switching must pause capture, invalidate old callbacks, clear
old pre-roll, publish one new detector generation, and resume only when existing
listening consent and session policy permit it. Late results from a retired name
cannot route commands. A missing or corrupt custom profile reports activation
as unavailable and offers tray recovery; it never silently re-enables "Kora".

The [configured-name/profile cutover](Speech_Input.md#configuration-and-resource-profiles)
is implemented through the existing name preference, reviewed speech-input
selection and joined voice lifecycle. A supported custom wake name requires the
exact installed `pocketsphinx-5-1-1-en-us-cpu-v1 Cpu CaptureLifetime` tuple and
independent host qualification for that name; it cannot reuse Kora's evidence.
The shipped catalogue still qualifies no wake names, so production remains
unavailable. Changing the name and confirming its profile never enable listening
or clear a recovery hold.

The native engine receives exact dictionary-derived literal words, not
user-authored keyword syntax, generated pronunciations or modified assets.
Verified wake lineage is separate from the unchanged final recognized command
text. Fresh original request/channel and name/profile/capture generations remain
required at dispatch. Existing Stop listening precedence is preserved even when
the exact supported configured name is `Stop`.

Distinct names can reduce office cross-activation but are not identity
verification. A colleague, similar-sounding speech, or playback may still
activate a detector. Speaker-confidence, private-output, call, approval,
context-consent, and tool-permission policy remain independent of the name.
