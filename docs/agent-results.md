# Check an agent result

Open [Sessions](sessions-window.md#expand-and-collapse-the-interaction-window) and select the conversation you chose when you [ran the agent](tools-and-built-in-skills.md#run-one-reviewed-local-agent-profile). Find your original task and read the answer or status. If you need another run, [review the task again](#recover-without-replay).

## Check what a tool reported

If the agent used a read-only tool and Kora saved its result, choose **Open observed result** beside the answer. **Details** shows the tool's original data and the time it was collected. This isn't the agent's explanation or a check of the current state.

With the expanded conversation in front, you can also type `open observed result <presented name>` or say it after your assistant's name. If the same tool appears more than once, choose its link or use the full name, for example `open observed result application.get_version message 1 result 1`.

Only the six built-in read-only tools support these links. Older answers may not have saved results. Kora can't recreate a missing result from the answer.

You can read a saved result after restarting Kora or marking the conversation **Done**. Opening it doesn't run the tool again, resume work, extend storage time or replace unsent text. You can't copy, export, play aloud or send the result to a model from this view. If the view closes for privacy, reopen the conversation to see results you still have access to.

## If there's no answer

**No assistant answer was produced** means the agent didn't return a final answer. Check the reason shown for the original task. If the on-device model isn't available, check [Ollama](setting:settings.models.ollama.models) in **Settings > Models**. Kora won't switch to an online model.

If the status is **Unknown** or **Unconfirmed**, Kora can't tell whether the request finished. Check the original conversation before starting another run. Kora doesn't retry automatically.

## Recover without replay

1. Type `review agent` if the review is no longer visible. Check the profile, task and original conversation. The conversation must be **Active**.
2. Choose **Read source and review exact invocation**. Review the files, tools and limits again. Give separate permission for any instructions or shared skill you want the agent to use.
3. To start a new run, choose **Consent to this exact bounded invocation** once.

The new run creates a separate task. It does not rewrite the original failed task or reuse its confirmation. If Kora can no longer read a file, check the source before starting a new review.
