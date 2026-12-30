# Review a suggested memory

Use this only for an actual saved model answer that proposes a small fact or
preference. **This build cannot generate new model answers**; manual
[memory management](profile-memory.md) remains available.
The proposal is not saved until you separately accept and admit it.

## Voice review and decisions

Select one Active conversation in Sessions and read its answers. Say the configured activation name followed by **review memory suggestion**. This targets only the latest retained ASSISTANT answer on the displayed page, never an answer found by name or on another page.

Inspect the complete value and source on screen. The spoken readback names the conversation, latest-answer source, classification and Session scope; it never speaks the memory value, original user text or answer. Separately say **accept memory suggestion**, then **save memory suggestion**. Accept alone saves nothing; save admits this exact Session-only memory without granting use, tools or hosted disclosure.

Say **reject memory suggestion** to reject before saving, including after acceptance, or **cancel memory suggestion** to withdraw without a rejection decision. With Automatic voice replies enabled, the readback opens one reply for the exact next accept/save phrase or cancel. To reject instead, let that reply close and separately say the activation name followed by **reject memory suggestion**. Generic yes never confirms.

Without automatic replies, use the activation name for each separate step. Changed selection, page, latest answer, proposal, privacy, control or voice ownership retires the review. A missing selection or genuine proposal refuses; speech-disabled or protected-call policy cannot bypass the readback. Native controls remain available.

## Request and inspect

There is **no automatic learning**. Ask for one memory proposal explicitly, for example: "Propose a short-answer response preference for this session." A qualified model may return one inert object; ordinary answers are never converted.

```json
{"version":1,"class":"responsePreference","value":"Prefer short answers."}
```

The only supported classes are `explicitFact`, `responsePreference`, `workflowPreference` and `decision`. Unknown/duplicate fields, scope selectors, batches, malformed text and oversized values are rejected without saving a memory body. Values are bounded to 512 characters and 1024 UTF-8 bytes; both the complete object and the existing serialized candidate must fit 2048 UTF-8 bytes.

In an Active conversation, explicitly select **Review what Kora suggests remembering...** on the actual retained ASSISTANT answer. The private review shows the complete original USER, exact ASSISTANT answer, execution/turn lineage, original channel, value, classification and exact session scope. Verify the value is explicitly yours and contains no inferred traits, credentials, secrets, health details, transient tasks or unsupported model claims. Reject inappropriate content; classification is not proof of truth.

## Accept, admit or reject

1. **Accept exact session candidate** only after inspecting the complete source and value. Acceptance remains volatile, pending and unused.
2. Separately select **Admit accepted session memory** to save this exact session-only memory through the existing admission, audit and durable transaction. This does not use memory, grant tools, invoke a model or approve hosted disclosure.
3. **Reject candidate** records rejection without saving a body, including after acceptance but before admission. This separate original-user action withdraws the accepted candidate's review receipt and closes the proposal; it cannot then be admitted or used. **Cancel without saving** instead withdraws the unadmitted review without a rejection decision. Neither action can undo an already committed admission.

Review expires after 60 seconds. Refresh, reselection, source withdrawal, privacy/control changes, session lifecycle changes and closure retire the old review. Each consequential action requires fresh original-user input and rechecks the exact retained source; stale or replayed approval is not reusable. If you're unsure whether the memory was saved, check **More session actions > What Kora uses to answer > Memories... > This conversation** and **More session actions > Logs and audit > Session audit**. Don't assume the save was undone or repeat it automatically.

Starting a model-memory proposal action also retires open Session and Device-profile memory-use reviews. Replacement use reviews remain closed until the source and transaction work finishes, including cancellation or failure.
Afterwards, explicitly review the selected memories and question again before separate confirmation; old consent never resumes.

**Cancel without saving** also retires a review whose source read is still pending. The source operation remains owned until it joins; its late result cannot restore the review or enable Accept/Admit. A new review requires a separate deliberate action.

## Boundaries and availability

In the Workbench, open **More session actions > What Kora uses to answer > Memories...**. Switching between **This conversation** and **This Windows account** discards any unsaved
model-memory review, including an accepted candidate, and disables its decisions.
Explicitly review the retained answer again before separately accepting and
admitting it; model proposals remain Session-only regardless of the selector.
Existing admitted memories are not moved, forgotten or used by changing scope.

The candidate remains lower-trust MODEL data. Its durable lineage points to the actual source request, task, original channel and session generation; inspection includes full retained model-turn provenance. Existing session memory policy, retention/deletion and manual memory management remain authoritative. No device-profile, project, source-scope promotion, background learning, automatic recall or hosted egress is added.

This review does not enable an unavailable provider. Without a genuinely admitted retained ASSISTANT answer the operation remains unavailable; deterministic platform fakes prove implementation, not provider qualification.
