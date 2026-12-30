# Independent local agent runs

Use two panels to prepare separate tasks for different existing Active conversations. Running both at once is unavailable by default. Wait for the first run to finish before confirming the second. Each needs a [suitable on-device model](settings.md#models).

Type `independent agents` or say it after your assistant's name. Both panels open in one Workbench tab. Opening the tab doesn't start either task or create a conversation.

## Review and confirm each run separately

1. Choose **Run 1** or **Run 2**.
2. Choose **Refresh Active conversations** and select the conversation that should keep the task and answer. If names match, select the conversation on screen.
3. Enter the full path to your local `.agent.md` file and the task. Use a format 1 or 2 text profile with `tools: none` and `maximum-calls: 0`. For tools or shared skill guidance, review one agent instead. See [Tools and built-in skills](tools-and-built-in-skills.md).
4. Choose **Consent to read profile and review**. This lets Kora read the file, not start the agent.
5. If the profile lists instructions, check which ones it names before choosing **Consent to read declared instructions**.
6. Check the complete profile, instructions, task and conversation. To start, separately confirm with **Confirm this exact invocation**.

Repeat for the other panel with a different conversation. Neither run can use the other's permission, task or answer. Kora won't switch to an online model.

## Check progress or stop a run

Choose **Status** in the relevant panel. If Kora is busy with the other run, wait for it to finish. Kora doesn't retry automatically. For an unconfirmed result, check the original conversation in **Sessions** before submitting anything else.

Use `agent run 1 stop` or `agent run 2 stop` to stop just that run. The model may stay busy until it actually stops. A late answer won't appear. Stopping a run or changing its file, task or conversation clears that panel's review and result. It doesn't delete an answer already saved in the conversation. Review and confirm any changed task again.

Leaving the tab, hiding the Workbench or minimizing it clears both reviews but doesn't stop confirmed work. Check **Sessions** for the answers when you return.

Use `independent agents close` to stop both runs and clear their panels. Exiting Kora or losing access because of privacy, call or Windows session restrictions also stops both. Kora does not autosave unsent tasks from these panels. Saved conversations follow the [privacy and retention policy](privacy-safety-and-logs.md).

## Typed and activated-voice commands

For voice, say your assistant's name first. Replace `1` with `2` for the other run. Use your own conversation name, file path and task. Use `next` for another page of conversations and `resolve` only if the profile lists instructions.

```text
independent agents
agent run 1 select
agent run 1 targets
agent run 1 next
agent run 1 target Current topic
agent run 1 source C:\Users\owner\existing.agent.md
agent run 1 request Explain this original task.
agent run 1 review
agent run 1 resolve
agent run 1 confirm
agent run 1 status
agent run 1 stop
independent agents close
```
