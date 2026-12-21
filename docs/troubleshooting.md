# Troubleshooting

Start with the problem: [no AI answer](#local-storage-or-model-setup-needs-attention), [Kora can't hear me](#kora-cannot-hear-commands), [no speech](#kora-does-not-speak), [missing device](#a-saved-device-disappeared), [hidden window](#open-kora-after-hiding-it) or [Kora won't start](#another-instance-or-an-unclean-exit-blocks-startup).

If an action shows **Unknown** or **Unconfirmed**, check the original conversation and the affected app before trying again. Repeating the action could make the same change twice.

## Local storage or model setup needs attention

Type `what do you have left to do` or open **Settings > Readiness** to see what needs attention. Built-in commands work without a model.

**For an on-device answer:**

1. If Ollama or the suggested model is missing, follow [on-device setup](getting-started.md#choose-how-to-get-answers). You can stop an installation with `cancel task`. If Kora finds a model with the same name but different contents, it won't replace it automatically. Check the installed model before proceeding.
2. Check that Ollama is running on this PC and [On-device models](setting:settings.models.local-enabled) is on. Kora checks only the local address `127.0.0.1:11434`.
3. Open [Ollama](setting:settings.models.ollama.models) and choose **Refresh Ollama models** from the cog menu. Select an installed model in the conversation's model picker. Changing [For new chats](setting:settings.providers.profile) won't change an existing conversation.

If an answer takes longer than about 30 seconds, Kora may suggest an online model. It won't switch for you. Choosing an online service allows requests to go to that service.

**For an online answer:** check [Online models](setting:settings.models.hosted-enabled) and the account for the selected service. Follow the sign-in steps for [GitHub Copilot](copilot-requests.md#sign-in-with-github) or [Claude](claude-requests.md#sign-in-to-claude). Never paste credentials into chat.

**For a storage error:** [keep the original files](#private-durable-storage-cannot-reopen-after-interruption). Don't delete the database to clear an error.

## Another instance or an unclean exit blocks startup

Opening Kora again normally shows the copy already running. If it's busy, use the [tray icon](windows-and-tray.md#tray-icon) to show it. To close it, choose **Exit Kora**. If installation or repair is still in progress, let it finish first.

After an unexpected exit, open Kora normally. Kora records unfinished work as **Interrupted** or **Unknown**. It doesn't repeat requests, resume setup or assume an action finished. Check the original conversation and **Settings > Readiness** before starting anything again.

If Kora can't verify which copy is running or read the recovery information, it stops rather than starting a second copy. Don't delete recovery files or stop unrelated processes. Keep the exact error for a [problem report](problem-reports.md).

## Private durable storage cannot reopen after interruption

Kora checks stored data when it starts. Large histories can take longer to check. An interrupted check doesn't prove that the data is damaged or safe to use.

If Kora reports a missing or damaged database, an incomplete upgrade or a problem with access permissions, keep the original files together. Don't delete, rename or replace the database, its journal, any older copies or recovery files. Don't copy a journal from another database. Doing so could prevent recovery.

Record the message and the step that was interrupted. Use [diagnostic logs](#find-diagnostic-logs) if available. A failed check may require help recovering the original files. Kora won't silently rebuild missing records, change private permissions or repeat work. Don't run maintenance commands as a substitute for recovery.

If **Logs** can't check saved activity, that doesn't mean there are no records. Kora can repeat an interrupted check once. If another operation is using the records, wait for it to finish, then choose **Refresh**. For a related search, choose **Back to results** to return to the previous page.

**Task cancellation unavailable:** use **Inspect exact selected task** or `task inspect <session-id> <task-id>` to check its latest status. Use the current details shown for that task. A task that has already started, finished or expired may no longer support cancellation. A failed cancellation doesn't mean it stopped.

**Logical disposition denied:** refresh **Sessions** and check the exact conversation for running work, unknown outcomes or unanswered questions. Even an expired question can block removal. Resolve those issues before making a fresh review. Don't reuse an old confirmation. A removed conversation can't be resumed. See [what removal leaves behind](windows-and-tray.md#logical-session-disposition).

## PowerShell 7 is missing or failed its check

Open **Settings > Readiness** or ask `what are you currently working on`. If PowerShell 7 is missing, too old or failed its check, open its cog menu and choose **Install**. Review the installation for your Windows account. Use `cancel task` to stop a running installation.

Choose **Refresh** in the Readiness cog menu. Kora must verify PowerShell 7.4 or later before setup is complete. If the error continues, check the reported installation problem before installing again. This check doesn't run your scripts. Built-in commands and on-device answers don't require PowerShell.

## A script didn't run or stopped

- **"Scripts can't run right now."** [Check PowerShell 7](#powershell-7-is-missing-or-failed-its-check). Built-in skills also need [their own preparation](tools-and-built-in-skills.md#powershell-for-built-in-skills).
- **"... didn't run."** You chose **Never** or **Cancel run**, or a saved permission says **Never**. Check [script permissions](settings.md#script-permissions). Remove a saved refusal only if you want Kora to ask again.
- **"Kora didn't allow this script to ..."** Kora refused access to a program or website. Only that command failed. The rest of the script continued.
- **"Scripts can't use files or folders yet."** Kora blocked the file or folder command. The rest of the script continued.
- **"... took too long, so it was stopped."** The script reached its time limit. Time spent waiting for your answers doesn't count.
- **"... has mistakes, so it didn't run."** PowerShell couldn't read the script. Check the lines listed in the message.

Stopping a script also stops programs it started, but it doesn't undo changes already made. See [Scripts and their permissions](tools-and-built-in-skills.md#scripts-and-their-permissions).

## Kora cannot hear commands

1. Check that Windows has an English speech recognizer.
2. Open [Microphone](setting:settings.speech-audio.input.device). If Windows blocks access, choose **Open Windows microphone settings** and allow microphone access for desktop apps.
3. Choose **System default** and check which device Windows is using, or pick a connected microphone. If a device is missing, choose **Refresh** in the microphone's cog menu.
4. Check [Listening permission](setting:settings.speech-audio.input.listening-permission) separately. Choosing a device doesn't give consent or start recording. Read the status for any pause caused by a lock, call or manual stop.
5. When ready, choose **Enable listening** if required. Hold **Push to talk**, say **"Kora, help"** using your [Assistant name](setting:settings.speech-audio.input.name), then release.

If Kora can't confirm permission or the device, keep typing until you've resolved the problem shown. It won't silently substitute another microphone.

## The wake word misses me or wakes by itself

The [wake word](voice-and-audio.md#wake-word) works only with the name **Kora**. Check [Listen for "Kora"](setting:settings.speech-audio.input.automatic-listening) for the current status. If it misses you, move closer to the microphone or use push-to-talk. If it wakes unexpectedly, turn that setting off.

[Wake word diagnostics](privacy-safety-and-logs.md#wake-word-diagnostics) record timing, not audio or what you said. Review any information before sharing it.

## The Windows default microphone changed

Choose **System** under [Microphone](setting:settings.speech-audio.input.device) to follow the Windows default, even during capture. A named microphone stays selected until you change it.

## Kora does not speak

1. Finish speaking and release **Push to talk**. Kora normally shows text while the microphone is open.
2. Check the [response mode](responses-and-calls.md#response-modes) isn't **Visual only** and that [call settings](#call-settings-appear-inactive) aren't keeping Kora quiet.
3. Select an available [Speech voice](setting:settings.speech-audio.output.voice) and [Audio output](setting:settings.speech-audio.output.device). Check your speakers are on and connected. Kora can't always detect a disconnected cable or a hardware mute switch.
4. Check Windows volume and [Kora playback volume](settings-appearance-and-voice.md#kora-playback-volume). Both must be above zero. Use **Preview voice** to test the selected voice and speaker.

Type `status settings.speech-audio.output.playback-volume` to check Kora's saved volume. The default is 100. Zero keeps responses on screen without speech. This setting doesn't change Windows or call volume.

If Kora can't confirm a saved change, check the status before repeating it. After resolving the reported storage problem, use **Refresh volume preference only** in **Settings > Speech & audio**. Refreshing doesn't replay speech or open the microphone.

## The Windows default speaker changed

Choose **System** under [Audio output](setting:settings.speech-audio.output.device) to follow the Windows default, even during playback. A named output stays selected until you change it.

## A saved device disappeared

Kora won't silently switch devices. Reconnect the saved device and refresh its list, or choose another connected device.

- For a microphone, choose **System** to follow Windows or [select a different microphone](voice-and-audio.md#microphone-selection). Changing the device doesn't restart listening.
- For speakers, select the new output and choose **Save output preference only**. **Reset output to System** removes Kora's choice without changing the Windows default.

Use `list output settings` and `status settings.speech-audio.output.device` to compare the saved choice with what's available. If a save is unconfirmed, refresh and check it before repeating it. Kora won't replay previous speech.

## No speech voice is available

For Windows, install a text-to-speech voice or a language speech pack and refresh **Readiness**. For Kokoro, select the provider and choose **Download**. Kora won't download it automatically. You can keep typing and reading replies while it prepares.

If the download fails, check your connection and free disk space. Kora removes temporary files and won't use a download that fails its size or integrity check. If the downloaded file still doesn't match, keep the error details rather than trying to bypass the check.

## VoiceOnly still shows text

Kora shows text if speech is unavailable, playback fails, the microphone is open, a call requires quiet or you need safety or recovery information. See [when Kora must show text](responses-and-calls.md#forced-visual-output).

## Call settings appear inactive

Automatic detection isn't available. An open calling app doesn't tell Kora you're in a call. In [Manual call mode](setting:settings.calls.detection.manual-mode), check **I'm in a call**. Review [Responses during calls](setting:settings.calls.output.feedback-mode) and clear **I'm in a call** when the call ends.

## Open Kora after hiding it

Click or double-click the tray icon, or right-click it and choose **Show Kora**. To open Settings, right-click and choose **Settings**. To keep the Chat window visible, set [Response visibility](setting:settings.appearance.response-window.always-show) to **Always show**.

## Find diagnostic logs

Choose **Tray > Help > Diagnostics > Logs** to search diagnostic records. Choose **Next page** if the search reaches its limit. An unavailable page doesn't mean there were no matches. Check access to [private storage](data-storage.md), then choose **Search** again.

The daily files are separate. Open `%LOCALAPPDATA%\Kora\Logs` in File Explorer. These JSON files are kept for up to 30 days. Activity history doesn't search them. For the database, see [Keep diagnostic records](setting:settings.logging.diagnostics.sqlite-diagnostic-retention-days).

Read [what Kora records](privacy-safety-and-logs.md#logs) before sharing anything. To report an error, [review the problem report](problem-reports.md) instead of uploading a raw log.
