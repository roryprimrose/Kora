# Device-profile memory

Device-profile memory is optional, explicit local application data for later
conversations on the same Windows profile. It is not model learning, automatic
recall, a provider memory feature or a settings file.

You can create, inspect, edit and forget memories without AI. **Using them for
an AI answer is unavailable in this build**. Saving a memory does not make
Kora recall it automatically or enable a model.

## Create, review and admit

1. Open **Sessions > Memories** and select an **Active** conversation.
2. Check **Device profile**. Unchecked means the existing Session scope.
   Changing scope clears selections, drafts and reviews; it does not move data.
3. Choose **ResponsePreference**, **WorkflowPreference**, **ExplicitFact** or
   **Decision**, and enter one small exact value. For example:
   **ResponsePreference**, `Prefer short explicit examples`.
4. Select **Propose new memory in chosen scope**. The candidate is volatile;
   proposing does not save it, accept it or use it.
5. Select the proposed row and **Inspect**. Read the entire value,
   classification and **DeviceProfile** scope. Accept its review only if all
   three are correct.
6. Separately select **Admit**. Only this step commits the reviewed value to
   Kora's authoritative private durable store with its original user lineage.

Values are bounded to 512 UTF-16 code units, 1,024 UTF-8 bytes and 2,048 bytes
for the complete serialized candidate. Oversize values are rejected, not
truncated. Never enter credentials, secrets, health information, inferred
traits, transient tasks or model claims. Those classifications are forbidden;
choosing a permitted label is not proof that a value contains no secrets.

## Keep one reviewed Session memory for later sessions

The [native copy review](../src/Kora/MemoryProfile/SessionsViewModel.SessionMemoryCopy.cs) completes a separate scope-change operation, not a move or automatic promotion:

1. Select the original **Active** conversation. Leave **Device profile** unchecked, explicitly **List**, select ONE enabled admitted Session memory, and **Inspect exact memory**.
2. Select **Keep for later sessions in this device profile**. Read the complete current source value, original classification and lineage, and the independent scope/lifetime disclosure.
3. Choose a **fresh classification** for this copy. No classification is preselected or inherited. Treat the original as lower-trust candidate content; the same forbidden-content and size rules above apply.
4. Select **Propose NEW unadmitted profile copy**. Read the complete new candidate, classification and DeviceProfile scope. This creates a fresh identity and lineage, not a durable value or permission.
5. Select **Accept complete copy review**, then separately **Admit NEW profile memory**, or **Cancel scope copy**. Acceptance alone saves no value.
6. Check **Device profile**, explicitly **List**, select the new row and **Inspect**. The new record can be reopened after restart. Its later one-shot local use still requires the separate review and confirmation below.

Keyboard activation of **Keep**, **Propose** or **Accept** returns focus to the
beginning of the complete private review, never to an affirmative decision.
Admission, cancellation and held/error outcomes focus the adjacent read-only
scope-copy status. A stale source yields the held/error outcome, not its old
review. Changed selection, lost private control or a hidden or inactive original
surface prevents a late focus handoff. Returning after native deactivation or
ancestor visibility loss does not renew that handoff; the actual outcome remains
readable in the adjacent status without moving your current focus. Focus does not
accept, save, list or inspect a different memory; readback still requires step 6.

The [source-bound service](../src/Kora.Application/Memory/DeviceProfile/MemoryManagementService.SessionCopy.cs) re-reads the exact original before proposing, reviewing and admitting; the [canonical transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Memory.cs) compares it again at the actual destination operation.
Changed, edited, disabled, forgotten, deleted or replaced sources cannot authorize the pending copy. Selection/scope changes, privacy/control loss, cancellation, restart and the sixty-second review expiry retire pending work. Start a fresh review rather than retrying a held result.

Proposing, accepting, rejecting or admitting a copy retires open Session and Device-profile memory-use reviews. Replacement use reviews stay closed until the actual source and transaction work joins, including cancellation or failure.
A new complete memory-use review and separate confirmation are required afterwards; inspecting the source alone does not change it or retire unrelated use consent ([shared boundary](../src/Kora.Application/Memory/ModelProposals/MemoryManagementService.ModelProposals.cs)).

The original Session memory is unchanged. No grant, receipt, review or retention deadline is copied. Once independently admitted, the new Device-profile memory follows its own lifetime: forgetting the original or deleting its session does **not** delete the profile copy. Disable or forget the new record separately.
Nothing automatically reads a model, recalls memory, sends content or activates a tool. Model Session proposals cannot copy or promote a memory.

### Copy by typed command or activated voice

The [selected-memory command route](../src/Kora.Application/ViewModels/MainViewModel.MemoryProfileCopyVoice.cs) uses the same source-bound sixty-second copy review:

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
start a fresh list and inspection
([selected snapshot owner](../src/Kora.Application/ViewModels/MainViewModel.MemorySelectedVoice.cs),
[copy review](../src/Kora.Application/Memory/DeviceProfile/SessionMemoryCopyReview.cs)).

## Explicitly use in a later conversation

1. Select another **Active** conversation on this same Windows profile.
2. In **Memories**, check **Device profile** and explicitly **List**.
   Listing returns metadata, not values.
3. Select one to sixteen enabled, admitted memories in the optional
   memory-assisted conversation list. Enter the exact question.
4. **Review** the complete selected values, classifications, scope and question.
   Review alone does not call a provider.
5. Separately **Confirm** one local-only, tool-free answer, or **Cancel**.
   Confirmation is single-use and the review expires after two minutes.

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
**Context submitted for this answer**. For this explicit profile-only operation,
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

All management works without inference. Explicitly list, select and inspect
the exact current revision before acting:

- **Edit** retains the memory identity and creation time, immediately redacts
  the old durable value and clears its review. The replacement remains volatile
  until new inspection, review and separate admission. After restart, an
  interrupted edit has no candidate or review authority; edit again.
- **Disable** retains the admitted value but closes use. Re-enabling requires
  edit, inspect, review and separate admission.
- **Forget** clears the body and receipt and retains a content-free,
  non-reusable identity tombstone. It is not a promise of forensic erasure.
- Exact individual actions are supported; existing session batch operations
  remain Session-only.

### Disable one memory with the keyboard

In **Sessions > Memories**, choose the Session or Device-profile scope and
explicitly **List**. Tab into the content-free inventory and use the arrow
keys to select one enabled memory. Select **Inspect exact memory** with Enter.
Focus moves to the read-only **Exact memory inspection or retained mutation
result** field, at the beginning of the complete value, classification, source
scope and lineage. Use normal text navigation to read the entire result.
Reading or pressing Enter in that field does not disable or admit anything.

Shift+Tab passes **Forget exact memory** to **Disable admitted memory**.
Deliberately press Enter on **Disable admitted memory**. Focus returns to the
same read-only field with the authoritative result: check the exact memory
identity, scope, new revision and **Disabled** retention state. Disabled keeps
the admitted value but closes use; it does not renew retention, consent or
permissions. Explicit List and Inspect after restart can read that retained
state. Re-enabling still requires edit, inspect, review and separate admission.
Changing selection, scope, private control or native surface during the
operation retires the pending focus handoff, not the transaction's outcome.
If an outcome is uncertain, inspect retained state rather than retrying.

Done, deletion and retention of the originating session do not delete
independently admitted Device-profile memories or transfer any session
permission. A new Active conversation and fresh private control are still
required. Proposed/reviewed but unadmitted values do not survive restart.
Session memories and their deletion behavior are unchanged.

If storage, audit or cancellation reports an uncertain outcome, inspect the
authoritative state before any fresh action. Do not assume rollback, retry
automatically or interpret a missing answer as successful use.
