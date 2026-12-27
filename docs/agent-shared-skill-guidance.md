# Give a shared skill to an agent

A format 3 agent can use one [shared skill](customizations.md) as guidance for one task on this PC. It can't run the skill as a program, use tools, start another agent or send the task to an online model. Use `review agent`, not **Independent local agent runs**.

## Review the skill and run the agent

1. Type `review agent` or say it after your assistant's name. Enter the full path to your local `.agent.md` file and your task.
2. Choose **Refresh existing Active conversations** and select the conversation that should keep your task and answer.
3. Choose **Refresh registered shared skill sources** and select the source. Choose **Read selected source catalogue** and select the name and version listed in the profile. If the source isn't registered, use **Customizations** first.
4. Choose **Read source and review exact invocation**, then **Review selected shared skill declaration**. Check the profile, skill and list of extra files. Kora hasn't read those extra files yet.
5. Choose **Consent to read declared skill Markdown** only if you want Kora to read those files. Check every file, the task, the conversation and the limits shown.
6. Choose **Enable this complete skill review once** to allow this version of the skill for this task. This doesn't start the agent.
7. Choose **Consent to this exact bounded invocation** to start the agent. Check the [answer or status](agent-results.md) in the selected conversation.

## Use commands

Type these commands or say them after your assistant's name. Register sources and inspect the catalogue on screen. If names match, select the item on screen.

- List conversations with `agent targets`. Use `agent conversation <unambiguous displayed conversation name>` or `agent conversation Active` for a single unnamed Active conversation.
- Use `agent skill sources`, `agent skill source <displayed source>`, `agent skill catalogue` and `agent skill select <displayed name and version>` to find and select the skill.
- Use `agent review invocation` and `agent skill review declaration` to check the files, then `agent skill consent references` to allow the extra reads.
- Use `agent skill enable` to enable the skill once and `agent confirm invocation` to start the run. Use `agent stop` to stop it.

## Check the profile and skill

The profile must specify `kora-agent-format: 3`, `runtime: local`, `input: text`, `output: text`, `tools: none` and `maximum-calls: 0`. In `references`, list exactly one skill as `shared-profile:<registered-source-id>:<skill-name>@<version>`. This doesn't register the source. Don't add other instructions, paths, URLs or scripts.

Use a `skill-md-instructions-v2` skill that lists all its Markdown files. The profile and skill files together must fit within 64 KiB. The complete request, including the task and file information, must also fit the limits shown in the review.

## If the review expires or the run stops

Reviews last at most two minutes. If the files, task or conversation change, check the current version and start a new review. Kora won't substitute a newer skill or reuse an earlier approval.

If a call or privacy restriction interrupts the review, wait until you can view the files privately again. If the model isn't available, check [Ollama](setting:settings.models.ollama.models) in **Settings > Models**. If the outcome is unconfirmed, check **Sessions** before starting another run. Stopping can't undo work already done. Kora doesn't retry automatically.
