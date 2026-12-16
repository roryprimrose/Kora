# Author an owned agent profile

An agent profile describes a role, allowed tools and limits for one task.
This editor saves that description; it does not start an agent.
Manual authoring works without AI. Running the saved profile separately needs
a local model approved by the release, which is **unavailable in this build**.

Use **agent author** in private typed input, or say it with the current assistant
name while voice commands are eligible. This opens a native editor, not a model
request. Create an exact new lowercase owned ID using **agent author create example**.
The ID contains at most 64 ASCII letters, digits and hyphens; no paths or URLs.

The [editor](../src/Kora/AgentProfileEditorView.cs) now opens inside Kora's shared workbench. Complete save previews and separate confirmation/disclosure decisions use supporting native tabs, including in narrow layouts. Hiding or leaving retires the review and pending decisions while preserving the editable draft; return and explicitly review again before Save.

Closing a dirty editor still offers Save, Discard or Cancel. When you close the whole workbench, a confirmed discard resumes that original close rather than leaving another window behind. No save occurs merely from closing or restoring a view ([hosted regressions](../tests/Kora.Windows.IntegrationTests/AgentProfileHostedEditorTests.cs)).

Enter the complete source in the editor, or use **agent author source** followed by
the complete source. Kora keeps the original typed/activated-voice channel. If you started by voice,
later on-screen input does not bypass voice consent, call protection or expiry.

## Describe and review a new tool-free agent

Instead of supplying source, type **agent author draft example: Explain only the text I supply**.
The current assistant-name activated-voice prefix addresses the same complete operation.
For native-only entry, open **Tray > Kora Customizations**, choose **Agents** and **Kora**,
enter a new ID and description, then select **Add**. It hands that exact request to the same agent editor,
not the generic source writer ([native Add handoff](../src/Kora/CustomizationWindowController.cs)).
Alternatively create a new volatile draft, enter **Original agent description or refinement**, and select
**Ask Kora: review local authoring disclosure** in the same editor ([shared native owner](../src/Kora/AgentProfileEditorController.Proposal.cs)).

1. Review the exact description, complete current draft (empty initially), fixed local text-only limits and create-only destination.
   The destination is displayed but is not sent to the model. Select **Generate local agent proposal** or **Cancel**.
2. One admitted local tool-free authoring turn receives only that unchanged request and complete draft.
   Its only output fields are a single-line description and complete guidance body. Kora supplies the exact ID,
   v1 format, local text input/output, no references/tools, zero calls, one round, 16000 input bytes,
   2000 output bytes and a 15000ms deadline. The model cannot select a root, worker, dependency, grant or activation
   ([generator and strict proposal parser](../src/Kora.Application/Definitions/CustomizationAuthoringService.cs),
   [host-owned profile construction](../src/Kora.Core/Agents/OwnedAgentProfileDocument.cs)).
3. Compare the complete **BEFORE** and **AFTER** sources and exact destination.
   **Use proposed draft** stages the validated full source in this editor only; **Reject proposal** keeps the draft.
   Text is inert untrusted guidance, not a harmlessness guarantee. Nothing is saved, enabled, hosted or invoked
   ([proposal adoption](../src/Kora/AgentProfileEditorController.Proposal.cs)).
4. Edit the staged source directly, or enter another original refinement using the request field or
   **agent author describe Make the guidance shorter.**, then **agent author ask**.
   Each turn needs fresh disclosure and complete proposal acceptance. Existing tool-free v1 metadata and limits
   remain host-owned; manual v4 and the separate registered-source editor remain independent
   ([commands](../src/Kora.Application/Agents/AgentProfileAuthoringCommand.cs)).
5. Use **agent author save as new** and the separate save review and confirmation described below.
   The reviewed generated destination must still be the same absent destination; ordinary Save never substitutes a root,
   overwrites an occupied file or falls back to another proposal ([save owner](../src/Kora/AgentProfileEditorController.cs)).

**Cancel proposal or save review** cancels pending disclosure, generation or review without discarding independent manual edits.
Source/request/name edits, catalogue/control changes, privacy/call/ownership loss, original-channel expiry and the two-minute
authoring deadline retire pending work. Late output cannot replace a newer draft; cancellation-ignoring model work remains owned
until it actually joins. Description changes after adoption require a fresh proposal before saving that generated draft
([lifetime fences](../src/Kora/AgentProfileEditorController.Proposal.cs), [deadline and catalogue currency](../src/Kora.Application/Agents/AgentProfileProposalCurrency.cs)).

### Answer an open editor decision by voice

Use the current assistant name and the exact command for the displayed decision. Kora speaks the decision's purpose, agent ID, destination folder and effect, never the request, source or proposal text. Each reply belongs only to that current decision; it cannot answer another tab or renew expired input ([voice decision binding](../src/Kora.Application/ViewModels/MainViewModel.AgentAuthoringVoice.cs)).

- Local authoring disclosure: **agent author generate proposal**, or **agent author keep draft** to cancel
- Complete proposal comparison: **agent author use proposal** or **agent author reject proposal**
- Unsaved draft before creating or inspecting another agent: **agent author save draft**, **agent author discard draft** or **agent author keep draft**
- Existing original changed: **agent author reload original**, **agent author overwrite original** or **agent author keep draft**

Discard, Reload and Overwrite need a separate repetition of their exact command after the effect readback. Automatic voice replies opens one bounded reply when enabled. When disabled, use push-to-talk to repeat the exact command in the next capture, or use the on-screen buttons ([exact answer owner](../src/Kora.Application/ViewModels/MainViewModel.AgentAuthoringVoice.cs)).

Generic yes, another choice or changed privacy, ownership, call policy, source or dialog refuses the operation ([current decision checks](../src/Kora.Application/ViewModels/MainViewModel.AgentAuthoringVoice.cs)).

**agent author save draft** prepares the existing complete Save review and opens the separate **Save agent \<ID\>** question; it does not save by itself. Overwrite only prepares a new review against the observed original, not an immediate disk write. Native buttons and editor close/shutdown decisions are unchanged ([editor owner](../src/Kora/AgentProfileEditorController.cs), [spoken Save question](../src/Kora/QuestionWindowController.AgentSave.cs)).

An unqualified local model reports unavailable and retains eligible input; there is no hosted fallback.
No authoring text is added to conversation history, diagnostics or audit. Manual source authoring remains available without AI
([shared local authoring service](../src/Kora.Application/Definitions/CustomizationAuthoringService.cs)).

## Manual source and separate save

For example:

```markdown
---
name: example
description: Explain user text without external resources
kora-agent-format: 1
runtime: local
input: text
output: text
references: none
tools: none
maximum-calls: 0
maximum-rounds: 1
maximum-input-bytes: 16000
maximum-output-bytes: 2000
deadline-ms: 1000
---
Explain only the supplied text. Do not request external resources.
```

**agent author validate** checks the complete v1 or v4 format, UTF-8 size and budgets without writing, resolving references, enabling, selecting or running anything.
Manual v1 authoring requires `references: none` and accepts either `tools: none` with zero calls,
or a distinct subset of the six existing read-only observation IDs with a positive call budget.
For example, replace `tools: none` with `tools: application.get_version`,
`maximum-calls: 0` with `maximum-calls: 1`, and `maximum-rounds: 1` with `maximum-rounds: 2`
in the example above to describe a version-observation role without an artificial instruction dependency.
Host clamps still bound calls, rounds, bytes and deadline; declaring a tool grants no permission.
New conversational drafts remain tool-free v1. Refinement of an inspected existing
reference-free v1 original may retain its existing observation tools and call budget.
An observation-capable draft without that inspected original is refused before disclosure or a model call.
V4 authoring adds the combined owned-instruction/observation-tool declaration below; v2/v3 authoring, scripts and hooks remain unsupported ([owned document validation](../src/Kora.Core/Agents/OwnedAgentProfileDocument.cs)).

For a role that follows owned guidance and observes the application version in the same run:

```markdown
---
name: example
description: Explain the observed version using exact owned guidance
kora-agent-format: 4
runtime: local
input: text
output: text
references: disk.kora-profile.instruction.example
tools: application.get_version
maximum-calls: 1
maximum-rounds: 2
maximum-input-bytes: 32768
maximum-output-bytes: 4096
deadline-ms: 15000
---
Follow the separately reviewed guidance. Observe the version only if needed for the original request.
```

Replace the reference with your exact independently enabled Kora-owned instruction ID. Saving is an inert new original, not resolution consent or enablement.
Later [run review](tools-and-built-in-skills.md#run-one-reviewed-local-agent-profile) requires separate source resolution, complete guidance/tools/cumulative-budget review, and exact single-use invocation confirmation ([workflow](../src/Kora.Application/Agents/BoundedAgentWorkflow.cs)).

**agent author save as new** prepares a review showing the **complete proposed
source**, exact new destination and inert status. Review is not consent to write.
Use **Confirm Save as new...**, then the separate native **Save as new** confirmation,
or use the exact spoken Save question below. There is no affirmative default or generic
typed confirmation. **agent author cancel review** cancels it without writing.
Editing the source/name or changing privacy, call, ownership or original authority
invalidates the review ([save owner](../src/Kora/AgentProfileEditorController.cs)).

After reviewing the complete displayed source and destination, choose **Reviewed complete source: exact Save agent question**.
Kora speaks one action/version description naming the exact destination, UTF-8 byte count, BOM and changed fields, then opens one bounded local reply.
Say exactly **Save agent example** or **Cancel saving agent example**, using your reviewed ID instead of `example`.
Numbers, generic yes/approve, another ID and additional instructions do not confirm Save ([exact question](../src/Kora/QuestionWindowController.AgentSave.cs), [answer matching](../src/Kora.Core/Interaction/QuestionVoiceAnswer.cs)).

The spoken description covers all displayed metadata, body and attribution; it is not a reading of the source and does not replace complete display review.
The question expires after two minutes. Speech/privacy refusal, detected source risk, a protected call, hidden review or changed original admission prevents spoken Save; recover and prepare a fresh review, or use the unchanged native confirmation.
Voice confirmation is recorded as voice, never relabelled as a native click ([confirmation and audit](../src/Kora.Application/Agents/AgentProfileSaveWorkflow.cs)).

**Save as new** creates a new `.agent.md` file in its private agent directory. It never
replaces an existing file: choose a different ID or cancel if the name is taken.
This editor offers no delete or rename. If saving is uncertain,
inspect the saved originals before another operation; uncertainty is
**not success or rollback**, and Kora does not retry automatically.

**agent author list** refreshes owned originals. Select one and use **Reopen
selected original read-only**, or **agent author inspect example**. Saving does not
select, enable or invoke the profile, refresh executable discovery or grant tools,
providers, accounts or permissions. Later execution requires the existing separate
explicit source/invocation review and its own readiness and consent.

When another **agent author create** or **agent author draft** request (including Customizations **Agents / Kora / Add**) arrives with unsaved changes, resolve **Save / Discard / Cancel** for the current agent first.
The [editor](../src/Kora/AgentProfileEditorController.cs) retains its current ID, complete source and description during that decision.
**Save** reviews and separately confirms the current agent's original destination, not the requested new ID.
**Cancel**, cancelled Save confirmation or expired ownership retains the current draft; no new description enters authoring.
Only a completed, still-admitted decision creates the requested new volatile draft. That draft still needs its own validation, review and separate Save confirmation.

## Edit the same existing original

Use the owned inventory or **agent author inspect example**, then explicitly choose **Edit existing original**.
Edit the complete native v1 or v4 source in memory; the owned ID and destination cannot be changed.
For a reference-free native v1 original, including one with observation tools, enter an unchanged critique in
**Original agent description or refinement**, or use **agent author describe Make the guidance shorter.**
with exact typed input or the current assistant-name activated-voice prefix. Then use **agent author ask**
or **Ask Kora: review local authoring disclosure**. Review the complete current draft/request and local disclosure,
compare complete before/after source, and choose **Use proposed draft** or **Reject proposal**.
Only description and guidance change; the current draft's identity, metadata, limits and original destination stay host-owned.
The draft must keep the inspected original's exact tools and call budget.
For example, “Make the version-checking guidance shorter” can refine an agent
that already declares the version observation tool. The authoring model receives
no tools and does not run that observation. Review the complete before/after source,
then accept or reject the proposed draft. Acceptance does not save it.
Generation does not save. Independently use the existing-original save review and confirmation below.
The exact inspected directory/file/base is checked before disclosure, at model admission and continuations,
and before proposal adoption. Changed/replaced/deleted/unreadable originals retire output; Reload does not renew a pending proposal.
Source/request edits, original channel, expiry, privacy/call/catalogue/ownership loss still retire work and join the provider.
V4/reference-bearing originals remain manually editable only. Generic Customizations editing is separate
([native editor](../src/Kora/AgentProfileEditorController.cs)).

**Validate complete v1 or v4 source** writes nothing. **Review Save (new or existing original)** shows the
complete original and complete proposed source at the unchanged destination. Review is not consent.
Choose **Confirm Save existing original...**, then **Save existing original** in the separate native confirmation,
or open the exact spoken Save question after complete display review.
Save requires the same source-directory binding, file identity and exact reviewed base; successful completion verifies
the exact saved bytes. Reopen that same inventory original to read them
([review and audit](../src/Kora.Application/Agents/AgentProfileSaveWorkflow.cs),
[owned store](../src/Kora.Windows/ArtifactDiscovery/WindowsOwnedAgentProfileStore.cs)).

A changed, replaced or missing original does not silently overwrite or create a copy.
**Reload from disk (abandon draft)** reads the current original after the unsaved-draft decision;
**Overwrite with Kora changes** prepares another complete review of the observed base, requiring separate confirmation again;
**Cancel (keep draft)** retains the volatile draft. A further external change conflicts again.
Missing originals cannot be recreated through Update. The final filesystem comparison is optimistic, not compare-and-swap
([conflict policy](../Design/Definition_Management.md#editing-ownership-and-confirmation)).
Saved changes remain inert: Save does not resolve references, activate, select or invoke the profile, or grant new run authority.

Drafts stay in memory only, not in conversation composer storage or disk autosave.
Closing with changes offers **Save / Discard / Cancel**. Cancel keeps the editor
and app open; Save on close still needs native confirmation. Privacy closure clears the
private display and withdraws consent. Kora waits for outstanding storage work
to finish even if it ignores cancellation, before reporting release.
Diagnostics and security records do not
include your profile text or destination.
