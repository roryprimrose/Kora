# Kora user guide

Type `help` in a conversation and choose **Send**. You don't need a microphone or an AI account to use built-in commands.

## Start here

Right-click the tray icon and choose **New session** to start a fresh Chat. To return to your current conversation, choose **Show Kora** instead. You can [use Kora without voice](getting-started.md#first-launch).

- [Set up Kora](getting-started.md) or [find a command](commands.md).
- [Start a conversation](sessions-window.md#expand-and-collapse-the-interaction-window) or [find an earlier message](sessions-window.md#find-content-across-conversations).
- [Use push-to-talk](getting-started.md#enable-listening) or [start a command by saying "Kora"](voice-and-audio.md#wake-word).
- [Choose a model for answers](getting-started.md#choose-how-to-get-answers). An on-device model works on this PC. Choosing an online service lets Kora send your requests to that service.
- [Fix a problem](troubleshooting.md) or [review a problem report before posting it on GitHub](problem-reports.md).

## Everyday tasks

Use [Settings](settings.md) to change how Kora works. Links to individual settings open the control without changing it.

- [Choose a microphone or speaker](voice-and-audio.md), [switch between text and speech](responses-and-calls.md#response-modes) or [keep responses private during calls](responses-and-calls.md#manual-call-mode-and-call-settings).
- [Show Kora again](windows-and-tray.md#tray-icon), change [Response visibility](setting:settings.appearance.response-window.always-show) or adjust [Reading text size](setting:settings.appearance.theme-and-reading.reader-text-scale).
- [Change appearance, speech and call settings](settings-appearance-and-voice.md), [understand the moving dots](presence-states.md) or [use accessibility features](presence-accessibility.md).
- Find commands for [files, records, calls and devices](commands-records-and-devices.md), [windows and apps](commands-window-tasks.md), [settings and guidance](commands-settings-tasks.md) or [system information, models and skills](commands-tasks.md).

## Conversations and saved information

A **session** is a conversation and its work. Kora keeps unsent text separate for each conversation. Closing a conversation or exiting Kora saves that text privately for when you return. Selecting a session doesn't send a message or approve anything.

- [Read and send messages](sessions-window.md), [choose where a request goes](session-routing.md) or [check dictation availability](session-dictation.md#availability).
- [Schedule a prompt with Automations](sessions-window.md#schedule-a-prompt-with-automations) to start a new session once, daily or on weekdays.
- [Find a question waiting for you](waiting-questions.md), [understand a notice](conversation-notices.md) or [choose which actions need approval](session-permission-levels.md).
- [Choose what to include in an answer](reviewed-context.md), [save a preference for later conversations](profile-memory.md) or [review a suggested memory](model-memory-proposals.md).
- [Save and search a copy of a folder](knowledge-sources.md), [ask about a folder](folder-answers.md) or [inspect activity records](evidence-answers.md).
- Check [where your data is saved](data-storage.md), [what Kora records](privacy-safety-and-logs.md) or [what a model can learn about session names](model-session-discovery.md).
- Before allowing a screenshot, [check what the model can see and what Kora saves](screen-capture.md#what-is-sent-and-kept).

## Reusable guidance, models and connected tools

Open [Customizations](customizations.md) to manage reusable guidance. Saving something doesn't run it or give it permission to access your information.

- [Write an instruction or prompt](instruction-editor.md). Use an instruction [once](conversation-instructions.md) or [for a session](session-instructions.md).
- [Create a skill](owned-skill-authoring.md), [use built-in tools and skills](tools-and-built-in-skills.md) or [check what a skill can run](skill-and-task-execution-design.md).
- [Create an agent profile](agent-profile-authoring.md), [give an agent a shared skill](agent-shared-skill-guidance.md), [review separate agent runs](independent-agent-runs.md) or [check an agent result](agent-results.md).
- [Set up GitHub Copilot](copilot-requests.md), [request Copilot for one message](hosted-requests.md) or [set up Claude](claude-requests.md).
- [Review a suggested setting change](setting-proposals.md), [check an external tool connection](mcp-transport.md) or [ask about a tool result](mcp-result-follow-up.md).

## Reading results

Open [Details](responses-and-calls.md#brief-answers-and-full-details) to read a longer result. Learn about [code colours](code-highlighting.md), [diagrams](diagrams.md), [crossed-out words](markdown-strikethrough.md) and [opening a web result in your browser](external-browser.md).

## Words used in this guide

- **Model**: the AI that generates an answer. Check important facts before relying on it.
- **Context**: extra information included with a question, such as earlier messages or selected files. Viewing something doesn't automatically include it.
- **Instruction**: guidance for an answer. A **prompt** is a reusable request, a **skill** describes a task, and an **agent** has a role and limits.
- **MCP**: Model Context Protocol, a way to connect tools from another service. Adding a server doesn't sign in or approve a tool call.
- **USER**, **ASSISTANT** and **HOST**: your message, a model's answer and Kora's own status report. A status report isn't an AI answer.
- **Unavailable** means something can't run now. **Unknown** or **Unconfirmed** means Kora couldn't verify the result. Check the original conversation before repeating an action.

## Open this guide

Use [Search help pages](windows-and-tray.md#find-a-help-page) to find a task. Choose a result to jump to the matching section. Links to settings open Settings with the right filter; they don't change your preferences.

Choose **Help > Documentation** from the tray, type `open documentation`, or say **"Kora, open documentation"** with push-to-talk. If you renamed Kora, use your [Assistant name](setting:settings.speech-audio.input.name).

## Important limitations

- Use the [exact command](commands.md). Fetching a web page or checking for updates needs a network connection and permission.
- [Shutting down or restarting the computer](skill-and-task-execution-design.md#script-preserving-fixed-action-bridge) requires a separate confirmation. Reviewing a skill isn't power consent.
- If call detection isn't available, use [Manual call mode](setting:settings.calls.detection.manual-mode).
- Kora normally shows responses on screen while the microphone is open. [Automatic voice replies](settings.md#conversational-voice-replies) can let you answer a question after Kora reads it aloud. They don't grant microphone access or approve work for you.
- Previewing a file or the clipboard doesn't give permission to send its contents. Check [privacy and permissions](privacy-safety-and-logs.md) before sharing.
