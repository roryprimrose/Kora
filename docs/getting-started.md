# Getting started

Open a conversation, type `help` and choose **Send**. You can also type `open settings`. These commands work without a microphone, an AI account or an internet connection.

To do more, [choose how to get answers](#choose-how-to-get-answers), [enable listening](#enable-listening) or [test a voice](#preview-speech).

## Requirements

- Windows 10 build 19041 or later. Windows 11 is recommended.
- For voice commands: a microphone and English speech recognition in Windows.
- For spoken responses: speakers or headphones and a Windows text-to-speech voice or the optional Kokoro download.

You can keep typing and reading responses on screen if voice isn't available.

## During installation

**Prepare speech data for Kora (recommended)** is optional and selected by default. Choosing **Install** or **Repair** downloads about 12 MB from GitHub for your Windows user. Kora checks and reuses existing data when it can. **Check dependencies again** keeps your choice.

Clear the option to skip the download. If you skip it or the download fails, you can prepare the data later with [Listen for "Kora"](setting:settings.speech-audio.input.automatic-listening). Preparing the data doesn't grant microphone access or start listening.

## First launch

Kora greets you on screen. If available, it uses the name from your Windows profile or account. That lookup stays on this PC. Kora doesn't speak or open the microphone before you give permission.

Kora checks storage, sound devices, speech, PowerShell and the on-device AI service. If **Settings > Readiness** opens, read the status beside each item. Type `what do you have left to do` or `what are you currently working on` to check later.

- To type, choose **Continue without voice**. Kora remembers that choice and keeps the microphone off on future starts. Dismissing the prompt doesn't save a choice. You can [start typing](#use-typed-commands) without setting up AI.
- To speak, choose **Review voice settings** and [enable listening](#enable-listening). Windows microphone access and Kora's listening permission are separate.
- For a storage error, [check the recovery steps](troubleshooting.md#private-durable-storage-cannot-reopen-after-interruption). Kora includes its database software. Don't install a separate copy or delete your data.
- For built-in skills, [check PowerShell setup](tools-and-built-in-skills.md#powershell-for-built-in-skills). If PowerShell 7 is missing, open its cog menu in **Settings > Readiness**, select **Install** and review the installation for your Windows account. Kora verifies PowerShell 7.4 or later. Setup doesn't approve or run a skill.

## Choose how to get answers

For questions beyond the built-in commands, open [For new chats](setting:settings.providers.profile). Choose a model under its service and complete any options Kora asks for. This saves the service and model together. To change just one conversation, use [that session's model picker](sessions-window.md#choose-this-sessions-model).

**On this PC:** Kora needs Ollama running and the model you choose installed.

1. In **Settings > Readiness**, open the cog menu for the on-device AI model and select **Install**.
2. Review the download and changes to your PC. Choose **Install and verify** to install Ollama and the suggested model for your Windows account. Kora reuses working components. It doesn't install Ollama automatically.
3. Check [Ollama](setting:settings.models.ollama.models) and choose an installed model. If it isn't listed, use **Refresh Ollama models**. See [model setup problems](troubleshooting.md#local-storage-or-model-setup-needs-attention) if the check fails.

On-device models can make mistakes. Check important facts. Choose **Full answer** to see whether a reply came from the on-device model.

**Online:** Under **Models > All chats**, turn on [Allow online models](setting:settings.models.hosted-enabled). This doesn't sign you in or send anything. [Sign in to GitHub Copilot](copilot-requests.md#sign-in-with-github) or [set up Claude](claude-requests.md#sign-in-to-claude), then choose a model. Check [what goes online](settings.md#models) before sending private information. Kora doesn't switch to an online service if a local answer fails.

## After an interrupted run

Open Kora again. It records interrupted work without repeating it or claiming it finished. Check the original conversation before repeating any action. If Kora won't start, [check for another copy or an unfinished installation](troubleshooting.md#another-instance-or-an-unclean-exit-blocks-startup).

## Enable listening

1. Open [Microphone](setting:settings.speech-audio.input.device). Choose **System** to follow the Windows default, or select a specific microphone.
2. Check [Listening permission](setting:settings.speech-audio.input.listening-permission). If you want to use voice, grant Windows access and choose **Allow listening on this device**.
3. In the Chat window, hold **Push to talk**, say **"Kora, what can you do?"**, then release. If you renamed Kora, use your [Assistant name](setting:settings.speech-audio.input.name).
4. To release the microphone, choose **Disable listening**. To use it again, choose **Enable listening**. Changing the microphone alone won't turn listening back on.

With saved consent, Kora can prepare push-to-talk at startup. It waits for you to say "Kora" only if you turn on the [wake word](voice-and-audio.md#wake-word). If it doesn't hear you, [check microphone access and the selected device](troubleshooting.md#kora-cannot-hear-commands).

## Use typed commands

1. [Open or start a conversation](sessions-window.md#expand-and-collapse-the-interaction-window).
2. Type an exact [command](commands.md), such as `help` or `Kora, help`.
3. Choose **Send**, or press Enter if [Enter sends the message](setting:settings.speech-audio.input.enter-submits) is on. The reply stays in the conversation.

An exact built-in command can run even without `/` or the assistant name. Other messages go to the selected model. If no model is available, check [Models](settings.md#models).

When you close a conversation or exit Kora normally, Kora saves unsent text privately for that conversation. Opening it again restores the text without sending it. A forced exit or privacy clearing can still remove it.

## Preview speech

1. In **Settings > Speech & audio**, choose **Windows** or **Kokoro**. Windows is the default. If you choose Kokoro and it's missing, select **Download** and wait for setup. Declining an offer to review Kokoro doesn't start a download.
2. Choose a [Speech voice](setting:settings.speech-audio.output.voice) and an [Audio output](setting:settings.speech-audio.output.device). **System** follows the Windows default, even if it changes during playback.
3. Select **Preview**. Select **Stop** to end playback.

Kora doesn't listen during the preview. If you can't hear it, [check the voice, speaker and volume](troubleshooting.md#kora-does-not-speak).

## Keep Kora available

Closing a window leaves Kora running. Use the [tray icon](windows-and-tray.md#tray-icon) to show it again. Choose **Exit Kora** from the tray to quit and release audio devices.

Drag the Chat window's title area to move it. Set [Response visibility](setting:settings.appearance.response-window.always-show) to **Always show** or **Hide when idle**. [Hide responses after](setting:settings.appearance.response-window.response-timeout) defaults to 5 seconds. [Keep responses on top](setting:settings.appearance.response-window.topmost) defaults to **Chat window only**.

Kora's moving dots are called the [presence](presence-states.md). Hold Ctrl and drag the dots with the left mouse button to move them. Kora remembers their position while the display stays connected. [Presence timeout](setting:settings.appearance.presence.presence-timeout) defaults to 10 seconds. The dots stay visible during work, speech and requests that need your attention.
