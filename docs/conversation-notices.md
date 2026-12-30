# Conversation notices

## Catch up in Sessions

Open the Workbench and choose **Sessions**. The number counts each conversation once, even if several items need attention. Close search to see **Needs attention**. Select it to filter the list, check the reason beside each conversation and open the one you want.

For a reply, notification or scheduled run, use **Choose a notification** in that conversation. Questions appear separately: open the original question and answer it there. Opening a question never approves anything.

- **Read** shows the selected item. **Listen** asks Kora to read it aloud once. If speech is blocked, interrupted or too long, use **Read**. Neither action marks the item reviewed or runs the prompt again.
- For **Reply may not have played** or **Scheduled result ready**, choose **Mark reviewed** when you're finished. A reply can appear here if speech couldn't start, stopped early or Kora couldn't confirm it finished. Other [answers not marked reviewed](sessions-window.md#answers-not-marked-reviewed) aren't automatically treated as missed.
- For **Notification** or **Scheduled work didn't finish**, choose **Dismiss** to hide that item or **Snooze 15 minutes** to hide it temporarily. Neither changes the schedule or retries work. For a run that didn't finish, choose **Read** to check the reason before [managing the automation](sessions-window.md#manage-an-automation-and-check-a-run).

When you click or press a key in the active conversation window after returning, Kora can show a short summary of new items. Unlocking alone doesn't trigger it. With [spoken notices enabled for this run](#optional-completion-voice-notices-for-this-run), Kora may say, for example, "You have three notifications. One needs an answer." It doesn't read the messages in the summary.

The spoken summary needs the conversation where you enabled notices in front. It respects call protection, quiet hours, speech limits and your output settings. Use **Listen** for an individual item when it's safe to hear it.

## Check notices in Activity

In the Workbench, open the conversation and choose **More session actions > Activity**. Choose **Check work** to see the requests, then **Refresh requests** to update the list. Notices show when a request finishes, fails, has an unknown outcome or needs an answer.

Hiding Sessions retires a pending notice refresh, including while its independent work snapshot is being published. Reopening does not revive that refresh or spend an unseen completion's delivery budget. Deliberately refresh again to observe the still-current original source; its expiry is unchanged.

Choose **Dismiss notice** to hide that notice or **Remind me in 15 minutes** to see it later if it hasn't expired. Neither action cancels work or answers a question.

Choose **Open question** to return to the original question. Check the conversation and question before submitting an answer. If you don't want to answer, use the question's cancel control.

The original task continues only after its current canonical answer has been accepted and revalidated. Opening is not an answer, approval, microphone or transmission grant. Claude retains separate complete-body review and consent for each physical send.

Closed, changed, expired, foreign, retired or no-longer-current questions cannot reopen from a notice. A competing question, foreground editor, prompt review or active dictation/reply must be resolved separately; Kora never opens the newest question as a substitute. Refresh and review again after a refusal. Dismiss and Defer are never answers or Cancel.

Observation and Review cannot answer, approve, retry, dispatch, speak, open a window or take focus. Only the deliberate response gesture activates the already-existing exact question; no duplicate question is created.

## Read one exact terminal result

In **Activity**, choose **Read answer** on the notice. With that notice selected, you can also type `read exact result` or say **Kora, read exact result** using the current assistant name. **Details** shows the complete saved answer marked **Historical**, not a new answer.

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

If source validation takes time, dismissal and reminders recheck the original
deadline before applying the choice. Defer starts from the fresh action time
and still ends no later than the original expiry. An expired notice or a clock
behind Kora's confirmed watermark cannot be acknowledged as current. Refresh
selected work and select again after the clock recovers; a held/unconfirmed
write is not a confirmed dismissal or deferral.

Kora spaces and limits routine notices to reduce interruptions. **Remind me in 15 minutes** hides
the current notice for up to fifteen minutes, never beyond its original expiry.
The one-minute category spacing starts from fresh authoritative delivery time,
including when refresh waited for the source. A clock rollback during that wait
holds delivery without spending its notice budget; refresh after the clock recovers.
Quiet hides routine completion notices, not Failure or Attention. Omitted work
is reported in the work panel's gap counts. Unknown is never inferred success.

## Optional completion voice notices for this run

Spoken notices start off. In **Sessions**, open **More session actions > Activity > Spoken notices...**. Keep the active conversation in front. You must have chosen **Enable listening** since starting Kora. If listening was restored automatically, turn it off and enable it again.

- **Speak when work finishes until exit** lets Kora say "Your conversation task is complete" and give a short [catch-up summary](#catch-up-in-sessions). It never reads notification text or answers.
- **Speak completions and new AI notifications until exit** also lets Kora read new AI notifications from this conversation and new scheduled reminders. **People nearby may hear private details.** Only this on-screen choice enables that extra speech.

For the second choice, Kora can read a new notification only if you've clicked or pressed a key in that private conversation within the last 30 seconds. Kora says "AI notification:" followed by the whole message, or stays silent if it won't fit your speech limits. It doesn't start listening for an answer or mark the notification reviewed.

Kora won't speak over a question or voice input. If an AI notification isn't spoken, use **Read** or **Listen** in [Sessions](#catch-up-in-sessions). Turning speech on doesn't read earlier notifications.

Choose **Stop spoken notices** to turn them off. Call changes, turning off listening, locking the PC, losing private access or restarting Kora clear the choice. Unlocking doesn't restore it. Kora won't replay suppressed notices or announce work that finished before you turned this on.

An independently reviewed [speak-once call exception](responses-and-calls.md) applies only to its exact requested response. Completion notices never use or consume that exception and remain suppressed during protected calls.

**Activity** shows notices for the selected conversation. It's not a general reminder scheduler. Use [Automations](sessions-window.md#schedule-a-prompt-with-automations) to schedule a prompt or [Sessions](#catch-up-in-sessions) to catch up across conversations.

## Exact typed and spoken notice choices

Open **Activity** for the intended conversation. The following typed commands use that selection. For voice, say your assistant's name before both the request and the confirmation:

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

Selection, choice revision, visibility, private ownership, assistant-name and call-policy changes retire the review. Protected calls refuse this route. Voice audit records the actual voice channel and fixed operation identifiers, never notice/answer content. `read exact result` speaks only the selected session and display-only effect, never the notice or result body; it sends no model request.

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

Off is the default. The schedule stays on this PC after restart. It never enables spoken notices or listening. Quiet hours silence automatic completion notices, catch-up summaries and new AI notifications. You can still see notices. Kora won't replay them when quiet hours end.

The separate run-only **Quiet routine notices** choice still hides routine rows; scheduled quiet hours never toggle it. Ordinary requested answers, mandatory questions/approvals and existing call/privacy restrictions are unchanged.

Reviews expire after sixty seconds and cannot survive changed original channel, settings visibility, private ownership, assistant name, consent or call policy. Malformed/unreadable saved intent or unconfirmed writes hold proactive speech unavailable rather than selecting Off. Inspect the displayed saved/effective status and audit evidence, explicitly repair the preference, then inspect again; there is no automatic retry.
