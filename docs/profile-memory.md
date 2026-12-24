# Memories on this PC

In Chat, choose **Open the workbench** if the window is compact. Choose **More session actions > What Kora uses to answer > Memories...**. **This conversation** keeps a memory with one conversation. **This Windows account** makes it available for later conversations on this PC, even if you delete the original conversation. It doesn't follow you to another PC.

You can create, inspect, edit and forget memories without AI. Saving a memory doesn't automatically include it in an answer or enable a model. [Review what to include](reviewed-context.md) before sending a question.

## Create, review and admit

1. Open an Active conversation. In **Memories...**, choose **This Windows account**, then **Add memory...**.
2. Choose a category and enter one memory. For example, choose **ResponsePreference** and enter `Prefer short examples`.
3. Choose **Review new memory**. Check the entire value, category and Windows account. Choose **Reject** if anything is wrong.
4. Choose **Accept review**, then **Save memory**. Accepting alone doesn't save it. You can still reject it before saving.

**Replacing a memory removes its old value immediately. You can't undo this.** To edit, open the memory and choose **Edit memory...**. Choose **Cancel** before **Replace and review** to keep the original. After replacement, rejecting the new value or closing without saving won't restore the old one. Check the replacement, then choose **Accept review** and **Save memory** separately.

Values are bounded to 512 UTF-16 code units, 1,024 UTF-8 bytes and 2,048 bytes
for the complete serialized candidate. Oversize values are rejected, not
truncated. Never enter credentials, secrets, health information, inferred
traits, transient tasks or model claims. Those classifications are forbidden;
choosing a permitted label is not proof that a value contains no secrets.

## Keep one reviewed Session memory for later sessions

1. In the original Active conversation, choose **More session actions > What Kora uses to answer > Memories... > This conversation**. Open one saved memory that's turned on.
2. Choose **Copy to this Windows account...**. Check the original value and where it came from. Choose a category for the copy; Kora doesn't choose one for you.
3. Choose **Propose copy**. Check the complete value, category and destination. Choose **Accept copy**, then **Save and turn on copy**, or choose **Cancel copy**. Accepting doesn't save anything.
4. Open **This Windows account** and check the new memory. If the result is uncertain, check here before making another copy.

The review lasts 60 seconds. If you change the selection, lose private access or the original changes, reopen it and start a fresh review. Changing a memory cancels any pending review to use it for an answer.

This makes a copy, not a move. The original keeps its permissions and retention dates. Forgetting the original or deleting the conversation does **not** delete the copy. Turn it off or forget it separately. Saving a copy doesn't share it with a model.

### Copy by typed command or activated voice

The selected-memory command route uses the same source-bound sixty-second copy review:

1. Select ONE Active conversation in Sessions. Request `memory list selected`, then `memory inspect <number>` for one enabled admitted Session memory. Inspection is private visual output; its value is never spoken.
2. Request `memory keep <number> for device profile <class>`, explicitly choosing `ResponsePreference`, `WorkflowPreference`, `ExplicitFact` or `Decision`. It requires that exact row to have been inspected in the same unchanged list; no classification is inherited.
3. Check the content-free readback: conversation name, row number, source classification and revision, fresh classification, NEW DeviceProfile scope and independent lifetime. Separately request `confirm memory choice` to propose the unadmitted copy.
4. Request `memory copy accept`, check its readback, then separately `confirm memory choice`. Acceptance alone saves nothing.
5. Request `memory copy admit`, check its readback, then separately `confirm memory choice`. Inspect the new device memory separately after admission.
6. To retire pending copy work, request `memory copy cancel` or `cancel memory choice`. No automatic retry or rollback is claimed after an uncertain admission outcome; inspect device memories first.

Prefix spoken commands with your configured assistant name, for example
`Kora, memory copy accept`. Voice requires private speech output outside a
protected call; forbidden readback refuses the route. Each voice stage retains
its voice origin and needs a fresh confirmation. The single review expires
sixty seconds after opening, not sixty seconds per stage. Changing the selected
conversation, numbered list, source or private control retires pending work;
start a fresh list and inspection.

## Explicitly use in a later conversation

1. In an Active chat, choose **More session actions > What Kora uses to answer > Memories... > This Windows account**.
2. Choose **Choose memories for a question...**. Only saved memories that are turned on appear. If this choice is missing, check that you have a saved, enabled account memory.
3. Select **1 to 16** memories yourself. Nothing is preselected. Press Space to select or deselect a row. Enter your question in **Ask a question**, not the Chat message box.
4. Choose **Review question and selection**. Check every complete value, category, account and the exact question. Review alone doesn't contact a model.
5. Within **two minutes**, choose **Get answer on this device** or **Cancel**. This permits one answer using only the reviewed selection and question, on this PC, without tools or an online fallback. For another answer, select and review again.

Ordinary conversation **Send** never reads these memories. A foreign profile,
stale source, changed memory, privacy/ownership loss, cancelled review or
unconfirmed audit closes use. A disabled or forgotten memory cannot be used.
Source changes invalidate reviews; source state is re-read before use.
Hosted disclosure, Project/Source memory scopes and model-origin profile
proposals remain unavailable.

A qualified local adapter may produce a genuine **ASSISTANT** answer. If no
qualified adapter is available, Kora retains a truthful **HOST Unavailable**
outcome, not a substitute answer. This implementation does not qualify or
enable a provider. The original question and actual answer or terminal outcome
follow conversation retention; selected memory bodies are not copied into
conversation history.

## Inspect context submitted for a retained answer

Select the exact successful retained **ASSISTANT** answer and choose
**What Kora used for this answer**. For this explicit profile-only operation,
the native inspector shows the ordered content-free memory references actually
included in the canonical envelope handed to the admitted local adapter.
It does not prove provider delivery, processing or reasoning. Merely reviewing
or selecting a memory does not create a submission record.

Only immutable memory identity, revision and device-profile identity are retained;
their bindings stay internal. No value, classification, source lineage or review
body is copied. The inspector checks current exact enabled metadata, not memory
values. Edited, disabled, forgotten, removed or foreign-profile references are
unavailable; a newer revision is never substituted. Unresolved integrity or private
authority checks close inspection instead of reconstructing a source.

This passive no-copy view grants no recall, use, source opening or retention
extension. Profile memory keeps its independent lifetime; deleting the answer's
conversation deletes its submission metadata, not the profile memory.
Older unsupported answers remain **Unknown / not recorded**. Mixed-context
answers remain outside this recorder. Failed, denied, expired, stale or cancelled
attempts cannot retain successful-answer submission metadata.

## Inspect, edit, disable and forget

Open a memory by its date and check the value and scope.

- **Turn off memory** keeps it saved but stops it being used. To use it again, edit, review and save it again.
- **Forget this memory...** permanently removes that memory from Kora. Check the warning, then choose **Forget memory** or **Cancel**. Forgetting doesn't remove messages or other copies.
- To change several memories in **This conversation**, choose **Select several**. Choose the action first; changing it clears the selection. Select each memory and choose **Review selected memories**. Check every value before choosing **Turn off selected memories** or **Forget selected memories**. Check the individual results: cancelling doesn't undo completed changes. This isn't how you select account memories for a question.

### Disable one memory with the keyboard

In **Memories...**, choose **This conversation** or **This Windows account**. Tab to the dated memory and press Enter to read it. Check the complete value and scope. Tab to **Turn off memory** and press Enter. Check the result before leaving. Reading a memory alone doesn't turn it off or approve using it.

Done, deletion and retention of the originating session do not delete
independently admitted Device-profile memories or transfer any session
permission. A new Active conversation and fresh private control are still
required. Proposed/reviewed but unadmitted values do not survive restart.
Session memories and their deletion behavior are unchanged.

If storage, audit or cancellation reports an uncertain outcome, inspect the
authoritative state before any fresh action. Do not assume rollback, retry
automatically or interpret a missing answer as successful use.
