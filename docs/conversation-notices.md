# Conversation notices

In an already-open **Sessions** window, refresh the selected session's work to see bounded, content-free notices for admitted conversation tasks: completed, failed/unavailable, Unknown, or an exact pending clarification.

Hiding Sessions retires a pending notice refresh, including while its independent work snapshot is being published. Reopening does not revive that refresh or spend an unseen completion's delivery budget. Deliberately refresh again to observe the still-current original source; its expiry is unchanged.

Select an exact notice and use **Review**, **Dismiss**, or **Defer**. These actions inspect or suppress content-free status without changing the conversation, work selection or focus.

For an ordinary conversation clarification, **Review** shows the exact session, task, question and original expiry. Then deliberately select **Answer question** to activate only its existing canonical **Questions** window. Enter an answer and **Submit**, use the existing eligible question voice controls, or **Cancel** there.

The original task continues only after its current canonical answer has been accepted and revalidated. Opening is not an answer, approval, microphone or transmission grant. Claude retains separate complete-body review and consent for each physical send.

Closed, changed, expired, foreign, retired or no-longer-current questions cannot reopen from a notice. A competing question, foreground editor, prompt review or active dictation/reply must be resolved separately; Kora never opens the newest question as a substitute. Refresh and review again after a refusal. Dismiss and Defer are never answers or Cancel.

Observation and Review cannot answer, approve, retry, dispatch, speak, open a window or take focus. Only the deliberate response gesture activates the already-existing exact question; no duplicate question is created.

## Read one exact terminal result

Select one current terminal conversation notice in the already-open **Sessions** management window, then deliberately choose **Read result**, type `read exact result`, or say **Kora, read exact result** using the current assistant name. This opens that task's complete retained **ASSISTANT** answer in the existing integrated **Details** reader, with **Historical** provenance and its original request/task/session identity.

**Back to notice** returns focus to that exact still-selected notice in its existing window, not a similarly named conversation or newer message. No conversation-page read, composer replacement, speech, model invocation, continuation or Resume occurs. Reading a result does not review or answer a pending question. The existing Find, reader scale, inert rendering and blocked copy/export policy still apply.

No retained answer means explicit **Unavailable**, never an empty success or a body invented from a status or model claim. Inspect the separate typed **HOST** outcome in Work or ordinary history. Done, deleted, expired, revoked or changed notice sources also require fresh ordinary history inspection; reading history does not Resume a Done conversation.

Unavailable native controls, a full reader limit, or failed window display/activation fail the read operation rather than recording completion. Unconfirmed private reader state is cleared; refresh and deliberately select the exact source before retrying. Successful content rendering alone does not confirm that the reader opened.

Each body access is freshly resolved under the existing private read policy and rechecks the exact broker receipt/source. Losing the source cannot recover an old body from a cache, logs or the newest task. Notice metadata and completion-voice consent grant no body-disclosure authority by themselves.

Notices come from Kora's actual work records for this run, not from claims in
user or model text. A missing notice, an older record or an omitted page is
not proof that work succeeded.

Task notices expire thirty minutes after the original submission, not after
you read them. Questions may expire sooner. Privacy or protected-call changes,
loss of control, marking a session Done, deletion or restart can withdraw a
notice. Refresh never renews activity or authority; it does not extend a notice's lifetime.

If source validation takes time, **Dismiss** and **Defer** recheck the original
deadline before applying the choice. Defer starts from the fresh action time
and still ends no later than the original expiry. An expired notice or a clock
behind Kora's confirmed watermark cannot be acknowledged as current. Refresh
selected work and select again after the clock recovers; a held/unconfirmed
write is not a confirmed dismissal or deferral.

Kora spaces and limits routine notices to reduce interruptions. **Defer** hides
the current notice for up to fifteen minutes, never beyond its original expiry.
The one-minute category spacing starts from fresh authoritative delivery time,
including when refresh waited for the source. A clock rollback during that wait
holds delivery without spending its notice budget; refresh after the clock recovers.
Quiet hides routine completion notices, not Failure or Attention. Omitted work
is reported in the work panel's gap counts. Unknown is never inferred success.

## Optional completion voice notices for this run

In the already-open **Sessions** window, review the disclosure beside local events and choose **Speak when work finishes (until Kora closes)**. This separate choice starts Off and does not follow Speech only/VoiceOnly or saved listening consent.

An explicitly enabled voice conversation must already be active this run. Startup/unlock-restored push-to-talk readiness does not count: explicitly disable then enable listening first, and keep the exact active conversation foreground. If the required voice/session/output profile is unavailable, the operation stays visual.

For a new successfully committed ordinary conversation task, Kora may say only **Your conversation task is complete.** once during a gap. It never reads titles or answers, announces failures/questions, changes focus or activates the microphone. The normal passive visual notice remains.

Choose **Stop speaking when work finishes** at any time. Quiet, capture, prompts, changed input and expired/stale sources suppress without replay. Call changes, listening disable, lock/privacy loss and restart remove the choice; unlock never restores it. Enabling excludes already-current completions. Queued is not delivered; the terminal distinguishes joined completion from cancellation/unconfirmed output.

An independently reviewed [speak-once call exception](responses-and-calls.md) applies only to its exact requested response. Completion notices never use or consume that exception and remain suppressed during protected calls.

This remains a bounded selected-session surface, not a general reminder scheduler or a watcher over every conversation. No live audio/provider qualification or new detector enablement is implied.

## Exact typed and spoken notice choices

Keep **Sessions** management open and select the intended session. The following exact typed commands use that single selection; activated voice also requires the current assistant-name prefix on both the request and confirmation:

```text
review selected event
dismiss selected event
defer selected event
quiet routine notices for this run
turn routine quiet off
enable completion voice notices for this run
turn off completion voice notices
confirm notice choice
cancel notice choice
```

Kora shows the exact session name and complete effect before a change. For voice, it must finish speaking that readback through the speech/privacy policy first; forbidden or interrupted readback refuses the route. Say **Kora, confirm notice choice** within sixty seconds, or **Kora, cancel notice choice**. Typed reviews require typed confirmation; switching channels does not apply the choice.

For selected-event commands, also select one exact current notice in that session. Kora reads back the session name, action, notice kind and local observation time, never notice or answer content. **Review selected event** then shows status on screen without a confirmation; it cannot answer, execute work or open another window.

**Dismiss selected event** requires confirmation and rejects only that exact notice revision. **Defer selected event** requires confirmation and defers fifteen minutes, capped at the original notice deadline; it never extends a work deadline. Neither answers or cancels a question. The existing exact-ID/revision commands stay available ([exact commands](commands-records-and-devices.md)).

No selected conversation or notice means refusal, not name matching or a newest-notice fallback. Changing the selected notice, conversation, filters or window lifetime retires the captured choice; refresh and select again after refusal.

Quiet is one run-wide Work/Maintenance choice, not a per-session mute. Turning it off permits only future new notices, never a muted backlog. Completion speech retains its separate exact active voice-session/run consent and full disclosure. Commands cannot enable listening or restore a retired choice.

Selection, choice revision, visibility, private ownership, assistant-name and call-policy changes retire the review. Protected calls refuse this route. Voice audit records the actual voice channel and fixed operation identifiers, never notice/answer content. **Read result** speaks only the selected session and display-only effect, never the notice or result body; it sends no model request.

## Scheduled proactive speech quiet hours

Open [Quiet hours](setting:settings.speech-audio.quiet-hours.quiet-hours), check **Quiet hours on**, then enter the days in order and the start and end times in 24-hour format. Choose a time zone (your local zone by default). Each change applies when you leave the field. The cog menu's **Reset** turns quiet hours off.

Exact typed commands use the same review and save operation. Activated voice requires the current assistant-name prefix on both requests, existing consent/readiness and clear call/channel admission:

```text
get settings.speech-audio.quiet-hours.quiet-hours
set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon,Tue,Wed,Thu,Fri 09:00 17:00 UTC
confirm settings.speech-audio.quiet-hours.quiet-hours
set settings.speech-audio.quiet-hours.quiet-hours to Off
confirm settings.speech-audio.quiet-hours.quiet-hours
reset settings.speech-audio.quiet-hours.quiet-hours
confirm settings.speech-audio.quiet-hours.quiet-hours
cancel settings.speech-audio.quiet-hours.quiet-hours
```

Use distinct days in `Mon,Tue,Wed,Thu,Fri,Sat,Sun` order. A zone such as `Australia/Sydney` replaces `UTC` explicitly; changing the Windows local zone does not change this choice. The starting day owns an overnight interval, start is inclusive and end is exclusive. Equal times are rejected. Repeated DST hours stay quiet when their local clock is inside the interval; skipped times create no replay.

Off is the default. One confirmed device-local schedule survives restart, but it never enables completion-speech consent or listening. Quiet hours affect only otherwise-admitted proactive completion speech, checked again at synthesis and playback start. Visual completion notices and their fatigue receipts remain; suppressed speech is consumed and cannot replay when quiet ends.

The separate run-only **Quiet routine notices** choice still hides routine rows; scheduled quiet hours never toggle it. Ordinary requested answers, mandatory questions/approvals and existing call/privacy restrictions are unchanged.

Reviews expire after sixty seconds and cannot survive changed original channel, settings visibility, private ownership, assistant name, consent or call policy. Malformed/unreadable saved intent or unconfirmed writes hold proactive speech unavailable rather than selecting Off. Inspect the displayed saved/effective status and audit evidence, explicitly repair the preference, then inspect again; there is no automatic retry.
