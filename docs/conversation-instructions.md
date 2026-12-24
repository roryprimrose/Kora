# Use an instruction once

Use a [saved instruction](instruction-editor.md) to guide one answer on this PC. It doesn't grant access or permission. To keep using it in the same conversation, choose [session instructions](session-instructions.md) instead.

In **Sessions**, select an Active conversation and write your message. In the Workbench, choose **More session actions > What Kora uses to answer > Use an instruction once...**. Select an instruction, then choose **Review instruction and message**. If none are available, choose **Cancel** to keep writing or check **Customizations** > **Instructions**.

Review shows the complete pinned native source, original request and one-request scope; it does not submit or enable anything.

Choose **Send request (on this device)** separately. The ordinary **Submit exact message** action ignores the instruction selection.

A successful local turn retains the original USER request and genuine ASSISTANT answer separately; an unavailable qualified runtime reports an explicit HOST failure without a substitute answer.

Only an already reviewed/enabled exact Kora-owned native instruction is eligible. Review expires after two minutes and is single-use. Editing the request, changing session, changing the source, losing access, or withdrawing use invalidates pending review; Kora never substitutes another revision.

An explicit use-disable permits an already captured answer to finish under the existing definition contract, but never admits another request or continuation. Access loss and source revocation are not use-disable.

Instruction text is lower-trust guidance under host policy, not policy, consent, identity or tool authority. This route admits no tools, hosted transfer, history, memory, attachments or persistent instruction applicability.

Closing private presentation clears its selection and review; the next ordinary request remains context-free.

## Typed and activated-voice requests

The same one-shot operation is also available through an original typed command or current-name activated voice:

```text
instructions request review "brief-style" in "Project planning" -- Summarize the next three steps.
```

Use the readable name of an existing enabled owned instruction and an existing **Active** conversation. Each name must match uniquely (ignoring case); ambiguous names are refused, not guessed. Rename an ambiguous conversation in Sessions first. Names containing a quote use two quotes inside the quoted name. No path, selected-window fallback, new conversation or automatic enablement is used.

The private supporting review tab in the Workbench shows the **complete pinned instruction**, **complete original request**, exact named target, original typed/voice channel, local-only one-request scope and expiry. It does not open another Kora window. Internal source/session identities and revisions are host bindings; you do not need to recite them.

After reviewing, separately say/type **instructions request confirm** (voice: **Kora, instructions request confirm**, using your current assistant name), or choose **Send request (on this device)** in that tab. Confirmation binds only the host's current pending review and cannot change the original channel. A voice confirmation queued before that review was presented cannot confirm it.

Use **instructions request cancel**, **instructions request stop**, or **Cancel / stop and join owned work** to retire the review and join any owned work, including a late cancellation-ignoring completion. Stop is not rollback: inspect the original conversation for any already retained USER request and HOST/task terminal. No automatic retry or replacement answer is produced. Exit and restart join owned work before proceeding.

Hiding/minimizing the workbench or switching away from this review clears its private body and retires an unconfirmed review. Once separately confirmed, hiding is presentation-only: the admitted task remains owned through actual completion, but its late answer is not republished into the old review on return. Inspect the exact original conversation for the retained result; use explicit Stop to stop work.

Starting another review requires cancelling the previous one. Privacy, call protection, ownership or original voice admission changes retire the pending operation; fresh UI confirmation cannot renew it. Existing Sessions controls and ordinary Submit are unchanged.
