# Troubleshooting

Start with the symptom: [AI unavailable](#local-storage-or-model-setup-needs-attention),
[cannot hear me](#kora-cannot-hear-commands), [no speech](#kora-does-not-speak),
[missing device](#a-saved-device-disappeared), [hidden window](#open-kora-after-hiding-it),
or [diagnostic logs](#find-diagnostic-logs).

For **Unknown** or **Unconfirmed** work, inspect its original conversation and
status before trying again. Repeating an action is not a recovery check.

To share a retained managed exception, use the separate
[reviewed GitHub problem-report flow](problem-reports.md), not a raw log upload.

## Local storage or model setup needs attention

Open Settings > Readiness or use **what do you have left to do** to see the
current setup task and blocker. Bootstrap readiness can recreate missing setup
directories and initialize the setup-only SQLite schema. If SQLite fails its
integrity check, the existing database is retained; restore a known-good
backup rather than deleting it. The local Ollama probe checks only
`127.0.0.1:11434`. Select **Install** under the on-device AI model and approve the pinned
Ollama 0.35.1 / qwen3:1.7b plan to install and verify them. Setup can be
cancelled with **cancel task**. A model with the selected name but a
different digest is not replaced automatically; inspect it before taking
further action. On-device answers need Ollama running and the on-device model
chosen in **Settings > Providers** (or the session's model picker) installed; if
either is missing, local answers are unavailable and Kora never switches to an
online service instead. Use **Refresh** in the **Default service and model**
menu after installing or removing a model.
Built-in commands still work without a model.
Missing inference opens the Readiness tab on startup.
PowerShell has its own setup task, but an unhealthy PowerShell installation
does not block local reasoning or the C# built-in commands.

## Another instance or an unclean exit blocks startup

A secondary Release launch asks the authenticated existing owner to show Kora,
then exits after acknowledgement, regardless of build/version. It does not
start another assistant or offer a takeover. Debug launches retain explicit
different-build handoff. Locked-session privacy is unchanged. If the owner is
busy, unreachable or too old to support activation-only requests, resolve or
close it explicitly; the new Release process does not bypass ownership.

Release still requires explicit reconciliation after an unverified exit.
Only Debug builds compile automatic recovery: a user-initiated launch can
recover when the restricted `unclean-owner.debug-recovery` record proves the
previous process lifetime ended and no tracked external work remains. Normal
audited task recovery then records Interrupted/Unknown outcomes without replay.
Missing legacy recovery metadata, malformed records, inaccessible process
identity and outstanding/uncertain external work remain explicit blockers.
Reconcile installers, owned runtimes and uncertain effects before manually
removing the exact marker/recovery files named by the native error. Do not clear
a live owner's files, terminate unrelated services or treat a process-name
snapshot as proof of resource quiescence. No automatic restart is enabled.

## Private durable storage cannot reopen after interruption

The consolidated private task/question/authority-audit database and independent evidence database retain their
rollback journals. A valid interrupted transaction is rolled back when the
production store reopens; committed records remain committed. Startup recovery
marks intent-only work **Interrupted** and dispatched work without a verified
receipt **Unknown**, without rerunning it or treating an approval as an effect.

Missing databases/journals, unsupported or corrupt schemas, invalid private
permissions and unavailable storage ownership/access are explicit blockers.
Kora does not recreate a missing journal or silently repair its ACL. Do not
delete or replace database/journal files to clear the error: retain the related
files and review the reported storage failure with support. Do not copy a
journal from another database. Daily JSON diagnostics remain an independent
source when SQLite is unavailable. These recovery checks are not a guarantee
against physical power loss or a complete backup/restore workflow.

Persisted evidence is fully validated before admission. Initial evidence-store
admission allows up to 30 seconds for its SQLite integrity check; normal reads,
writes and migrations retain five-second integrity budgets. Large histories use
fresh five-second SQLite progress budgets for schema checks and each row
advance, independently of time spent in earlier validation phases or decoding
earlier bounded envelopes. Audit-sequence and
foreign-key queries remain separately bounded, and cancellation stops validation.
An interrupted validation means evidence is unavailable, not proven corrupt or
successfully validated. Retain the database and journal; do not delete them to
work around the failure.

Segmented evidence startup applies the same 30-second allowance to read-only
legacy sealing, segment-state checks and initial identity admission. It validates
legacy history before creating the new inventory partition. If an earlier failed
cutover already left `EvidenceSegmentsV2` without committed inventory metadata,
startup reports an incomplete inventory and preserves it; the corrected
validation budget does not make that partial state safe to reuse. Keep the
legacy database, its journal and all new-partition files intact for explicit
supported investigation. Do not remove an inventory, staging file, segment or
unclean-owner marker to force another launch. A source fix does not authorize
recovery or an automatic restart.

The explicit operator argument `--recover-evidence-cutover` is a narrowly scoped
offline maintenance route, not an ordinary launch or a general inventory repair.
It requires a verified build, exclusive instance/storage gates, one authoritative
unlocked session and a native confirmation. It accepts only an existing
`EvidenceSegmentsV2` containing an empty `Artifacts` directory and an existing
zero-byte `operation.lock`, with retained valid legacy evidence. Committed or
pending inventory, any candidate segment, unknown entry, unavailable ownership
or validation failure blocks it. It completes that first cutover in place;
existing database, journal, lease and marker files are not removed or replaced.
Normal startup never invokes it automatically.

This route does not start assistant services, providers, microphone capture,
task recovery or replay, and does not release the unclean-owner marker. Session
eligibility is rechecked before mutation and atomic publication. Cancellation or
failure after candidate/staging creation preserves those files and refuses
another first-cutover recovery; investigate the actual resulting state instead
of repeating the command. Its stdout JSON is a bootstrap completion receipt,
not a security-audit receipt or permission to restart. A failure writing that
receipt after commit is explicitly reported as committed, not rolled back.
Refusals/failures emit a separate content-free stderr JSON receipt with a
typed reason code; exception text and private paths are not copied into it.
`NotAdmitted` / `NotStarted` means the native admission gate did not permit the
storage operation. Other failures report commit state `Unconfirmed`, never
claiming rollback; notification failure after a returned completion receipt
reports `Committed`. The native confirmation uses Yes/No: Yes requests only
offline evidence recovery, not host startup or ownership-marker removal.
Declined, timed-out or otherwise unavailable confirmation shares the explicit
`ConfirmationUnavailableOrDeclined` reason, not a guessed button choice.
If stderr output itself fails, the native error explicitly reports that loss.
Live recovery, instance reconciliation and any subsequent launch require
separate operator approval; source-only validation authorizes none of them.

If the UI stalls while recording presentation updates, completed desktop
activities use the shared bounded off-UI evidence buffer rather than
hashing the entire evidence database on the UI thread. Required audit
writes retain acknowledged durable delivery. Queue exhaustion or persistence failure stops
admission with explicit evidence gaps; it is not permission to discard
activity records, weaken tamper checks or clear the ownership marker.

The validated upgrade freezes and retains the legacy task ledger before
consolidating complete IDs/events with existing questions, generations,
metadata, grants and audit. An interrupted migration can revalidate and
complete storage maintenance, never replay work. A missing consolidated store
cannot be rebuilt from that retired snapshot; retain both partitions for
explicit support recovery, rather than deleting files to force initialization.

For **task cancellation unavailable**, use `task inspect <session-id> <task-id>`
or native **Inspect exact selected task**, then copy every current conflict
token. Only admitted current-run local-version work still waiting for its
native question before dispatch is cancellable. Already answered/dispatched,
terminal, Unknown, expired or prior-run work is not reported stopped. Resolve
privacy/ownership/channel failures and initiate a fresh action; uncertain
commit/receipt failure is inspected, never automatically retried.

For **logical disposition denied**, refresh Sessions, select the exact ID and
preview again only after resolving its live/Unknown work and unanswered
questions. Expired questions still block; unsupported effect reconciliation
is not automatic. A rename, completed intervening task or changed host
privacy/call/ownership revision invalidates the preview. Missing/corrupt
authority requires explicit storage recovery, never deletion of database files.
An uncertain error may follow a commit: refresh first, and do not replay an
old confirmation. A Removed ID cannot be resumed. This workflow removes live
authority rows only; [retained data](windows-and-tray.md#logical-session-disposition)
includes task/audit provenance, journals/free pages and copied/inert databases.

## PowerShell 7 is missing or failed its check

Open **Settings > Readiness** or ask **what are you currently working on**.
The PowerShell 7 setup task reports whether `pwsh.exe` is missing, too old,
or failed its no-profile version check. Open PowerShell 7's settings menu (the cog)
and select **Install** to approve a per-user winget installation, or **cancel task**
to stop a running install. Then select **Refresh** in the Readiness page's settings menu. A package-manager success is
not sufficient: Kora must verify PowerShell 7.4 or later before reporting
the task complete. If a corrupt installation or package-manager failure
persists, review the reported error and repair the installation manually.
Kora does not run user-created scripts during this check.

## A script didn't run or stopped

- **"Scripts can't run right now."** PowerShell 7 isn't ready. Fix it in
  **Settings > Readiness** (see above), then ask again.
- **"... didn't run."** You chose **Never** or **Cancel run** in the review, or the
  script is set to **Never** in [Permission grants](settings.md#script-permissions).
  Remove that record to be asked again.
- **"Kora didn't allow this script to ..."** in the output: a program or
  website was refused, now or by a saved **Never**. Only that command failed; the
  script carried on.
- **"Scripts can't use files or folders yet."** in the output: the script used a
  file or folder command. Scripts have no file or folder access until Kora has a
  locked-down runner. Only that command failed; the script carried on.
- **"... took too long, so it was stopped."** The script ran past its time
  limit. Time spent waiting for your answers doesn't count.
- **"... has mistakes, so it didn't run."** PowerShell couldn't read the script;
  the message lists the lines.

Stopping or cancelling a script also stops programs it started. Anything it
changed before it stopped stays changed. See
[Scripts and their permissions](tools-and-built-in-skills.md#scripts-and-their-permissions).

## Kora cannot hear commands

1. Confirm an English Windows speech recognizer is installed.
2. Open Settings, then **Speech and audio**.
3. Confirm the microphone card says Windows desktop-app microphone access is
   allowed. If blocked, select **Open Windows microphone settings** in Kora,
   then enable microphone and desktop-app access.
4. In **Settings > Speech & audio > Microphone**, confirm **System default**
   shows an active Windows default microphone, or choose a specific active
   microphone. An unavailable saved microphone shows a red error badge and is
   never automatically replaced. Choosing does not test or record.
5. Read the Voice activation status. It identifies a locked-session safety
   pause, call-policy pause, or manual disablement.
6. Select **Refresh** on the Microphone setting's actions button (no
   model/network/speech dependency).
7. Review saved voice consent. After manual disablement, lock, disconnect,
   suspend or device/permission loss, select **Enable listening** explicitly.
8. Hold **Push to talk**, use an exact phrase, then release.

Choosing a microphone cannot grant Windows permission or combine new consent
with selection/enable. Missing/unknown permission, ownership or session state
fails closed and returns the dropdown to the saved microphone. Review the
explanation and existing Settings consent separately.

Safe startup with saved consent arms push-to-talk. It listens for "Kora" only
if the [wake word](voice-and-audio.md#wake-word) is on.

## The wake word misses me or wakes by itself

The wake word only works while the assistant name is **Kora** and **Listening**
is on. If it misses you, speak a little louder and closer to the microphone, or
use push-to-talk. If it wakes when you didn't say its name, turn it off in
**Settings > Speech & audio > Listen for "Kora"**. Either way, please share your
diagnostic log; it records wake timings but never audio or what you said
([wake word diagnostics](privacy-safety-and-logs.md#wake-word-diagnostics)).

## The Windows default microphone changed

Leave the Kora microphone on **System**. System follows Windows default changes,
including changes during active capture. A specifically named microphone stays
pinned until you select System or another endpoint.

## Kora does not speak

Check:

- the effective response mode is not **Visual only**;
- listening is disabled;
- a compatible Windows voice is selected;
- System has an active Windows default output, or a specific output is selected;
- Windows output is not muted and volume is above zero; and
- **Kora playback volume** is available and above zero; and
- detected-call policy is not forcing visual responses.

Use **Preview voice** to test the selected voice and output. Kora cannot always
detect powered-off speakers, disconnected analog cables, or unreported hardware
mute.

`status settings.speech-audio.output.playback-volume` reports the separate Kora-only percent and
saved/default/unavailable source. Default/reset is original unscaled 100;
zero intentionally prevents synthesis and keeps the full result visual.
Use Settings > Speech & audio > **Refresh volume preference only** after
repairing invalid/unreadable saved state or failed audit/readback evidence.
A file may already be committed when terminal evidence fails; do not infer
rollback or automatically retry. Save/reset never tests playback, replays
stopped speech, opens input or changes Windows/call volume. If a playback
adapter lacks qualified owned-gain support, continue visually. These software
checks do not establish physical audibility or complete acoustic acceptance.

## The Windows default speaker changed

Leave Kora audio output on **System**. System follows Windows default changes,
including changes during active playback. A specifically named output remains
pinned.

## A saved device disappeared

Kora does not replace a pinned device silently. Microphone recovery can choose:

- **System** to return to Windows default routing; or
- another explicit endpoint.

For audio **output**, reconnect the exact saved endpoint and refresh, or explicitly
choose a fresh presented endpoint and **Save output preference only**. **Reset output
to System** removes Kora's override; it does not change the Windows default.
No alternative is silently substituted. `list output settings` and
`status settings.speech-audio.output.device` show saved/effective/unavailable state and exact IDs.
Stale choices, changed owner/privacy/call/input revisions, detection/persistence/
audit failures require explicit refresh/recovery. A file may be committed before
terminal evidence fails: inspect before a fresh request, not automatic retry.
Continue visually if output cannot be confirmed; recovery never starts a trial,
replays speech or opens a microphone.

## No speech voice is available

For the Windows provider, install a Windows text-to-speech voice or language
speech pack, then refresh readiness. For Kokoro, select the provider and choose
**Download**. It becomes available after validation and preparation without a
restart. Typed commands and visual responses remain available.

Kokoro is optional and is not queued automatically. The first-run offer opens
Settings only if you choose to review it; downloading still requires selecting
**Download**. If a previously selected provider disappears, Kora offers a
recovery prompt once per loss episode rather than downloading it silently.

If a Kokoro download fails, Kora leaves it unavailable and removes temporary
asset files. Check network access and free space, then try Download again.
Kora will not activate an asset that has the wrong size or SHA-256 digest.
Validation errors identify the affected asset and report both the expected and
received digests so a release-pin error can be distinguished from a modified
or corrupted download.

## VoiceOnly still shows text

This is expected when speech is unavailable, playback fails, capture is active,
a detected call forces visual output, or Kora must show safety or recovery
information.

## Call settings appear inactive

Automatic call detection is not implemented in the current Windows bootstrap.
The policy is ready for a supported detector, but an open communications
application is not treated as proof of a call.

## Open Kora after hiding it

Single-click the tray icon or use **Show Kora** from its right-click menu.
Double-click opens Settings.

## Find diagnostic logs

Open:

`%LOCALAPPDATA%\Kora\Logs`

Logs are structured JSON, roll daily, and are retained for up to 30 days.
**Tray > Help > Evidence & diagnostics** source **DailyLog** can inspect an independent
bounded prefix of existing daily diagnostic envelopes even when SQLite is
unavailable. **All** remains SQLite-only. A scan limit is not a complete-file
search; missing/changed/expired snapshots require a fresh search, while corrupt
or truncated data is reported without an empty-success fallback. Audit mirrors
and activity/legacy copies are unsupported and counted explicitly. An unavailable
page or included source is not a successful empty snapshot: verify private storage
access, then explicitly use **Search / refresh** to read a fresh snapshot after
recovery. There is no automatic retry. See
[privacy and evidence limits](privacy-safety-and-logs.md) for exact bounds.
