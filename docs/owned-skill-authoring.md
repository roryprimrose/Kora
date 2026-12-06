# Create and use a declarative skill

A skill is reusable task guidance. This editor saves a new immutable version
that cannot be overwritten. It does not enable, select, advertise or invoke
the saved skill. You can create and inspect skills
without AI. **Using one for an answer is unavailable in this build**, because
no local model is approved.
The separate [native observation workflow](#author-and-run-an-ordered-host-observation-workflow) below uses no model and does not qualify or enable one.

Start with [a purpose](#create-a-new-skill-from-a-purpose) or [manual create and save](#complete-operation), then
[review a saved version for use](#review-and-invoke-one-saved-revision).
For a primary skill plus separate notes, use the [Markdown component package
operation](#author-a-markdown-component-package), not one combined guidance field.
The [file format](#native-v1-format) is needed only if you inspect the saved
files; the native editor prepares them for you.

The owned-skill editor opens inside the expanded Kora workbench. Complete source reviews,
publication confirmations, rename/deletion decisions and local model disclosures use its
supporting review tabs, not additional Kora windows ([editor](../src/Kora/OwnedSkillEditorView.cs),
[production binding](../src/Kora/App.OwnedSkillAuthoring.cs)).
Hiding, minimizing or leaving the editor retains the volatile draft but expires its pending
reviews; returning never saves or accepts them. **Close editor** offers Save, Discard or Cancel
for an unsaved draft, and Cancel keeps the workbench open
([hosted lifecycle regressions](../tests/Kora.Windows.IntegrationTests/OwnedSkillAuthoringNativeTests.Workbench.cs)).

Saved owned-skill use opens in a supporting review tab as well, including the
separate owned read-only MCP route ([use view](../src/Kora/OwnedSkillInvocationView.cs),
[MCP presentation](../src/Kora/OwnedSkillInvocationController.Mcp.cs)).
The authoring view stays in place; opening a supporting review is not leaving or
closing that editor. Hiding or changing review tabs retires unconfirmed use,
but does not stop an already confirmed admitted task. Late answers remain in their
exact original conversation, not the restored old review. Explicit **Cancel and close use**
still retires authority and joins actual resources
([hosted use regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.OwnedSkillWorkbench.cs)).

## Rename one complete owned native package

Rename changes a saved package's canonical ID, not its readable name, version or unsaved draft. It supports the current native v1/v2/v3/v4 two-file formats only, never a primary-only `SKILL.md` move or a shared/profile/reference-package mutation
([rename proposal](../src/Kora.Core/Skills/OwnedSkillRename.cs), [native writer](../src/Kora.Windows/Skills/WindowsOwnedDeclarativeSkillStore.Rename.cs)).
Native v5 Markdown packages are refused after primary-declaration inspection,
before reading reference bodies or opening rename reviews; their original complete trees remain unchanged.

1. Choose **List** in the owned skill editor, or type `owned skill list`. Save a dirty draft as a separate new immutable version, or explicitly discard it first; Rename never discards it.
2. Select the exact saved package, enter a distinct **New owned package ID**, then choose **Rename selected package**. Alternatively, type `owned skill rename example 1.0.0 renamed`. The same exact command with the current assistant-name prefix is available through eligible activated voice.
3. Review the complete original and proposed files, exact old/new destinations and revisions, unchanged version/readable name/guidance/declarations, and reference/authority consequences. Continue, then separately confirm **Rename only this complete package**. Cancel or **Escape** rejects either review without renaming; the editor and source remain intact.
4. After verified completion, choose **List**, select the new package and **Reopen**, or type `owned skill reopen renamed 1.0.0`. Native v4 uses its existing separate `owned skill workflow reopen renamed 1.0.0` editor.
   The new identity remains inactive and needs fresh independent use review, enablement and any action permission ([native operation](../src/Kora/OwnedSkillEditorController.Rename.cs), [review controls](../src/Kora/OwnedSkillEditorWindow.cs)).

Only the exact manifest ID changes; complete guidance bytes, version, readable name and supported declarations remain unchanged. Other packages and other versions are retained.
If you edit the open draft while the post-rename list refresh is running, your new text and its unsaved-draft prompt remain intact. An unconfirmed presentation does not undo the native rename; inspect the exact names before taking another action.
New simulated-fixture input during that refresh is also retained. After adopting the renamed source, enter a fresh fixture and separately review any simulation; Rename itself never runs or approves the example.
External references stay bound to the old identity and are not rewritten; old reviews cannot follow the new ID or revive when old bytes are restored ([use-authority regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.OwnedSkillRename.cs)).

Publication and old-source retirement are **recoverable steps, not an atomic transaction**. After an uncertain result, do not repeat Rename or overwrite either name.
**List** exposes retained pending renames; select one and choose **Recover selected rename**, or type `owned skill recover-rename example 1.0.0` using the original ID/version. Review both complete packages and separately confirm **Resume only retained rename**.
Both identities remain unavailable while intent is retained, including after restart; unrelated packages remain available ([recovery tests](../tests/Kora.Windows.IntegrationTests/Skills/OwnedSkillRenameTests.cs)).
**Delete** also refuses both affected identities until separately reviewed rename recovery completes. A completed renamed native v1/v2/v3/v4 source requires fresh full-source deletion review and independent confirmation; rename or simulation never approves deletion.
Pending renames still count toward the saved-version and total-byte limits. Resolve retained renames before adding packages when that reserved capacity is full; recovery refuses an already over-limit inventory rather than releasing a broken catalogue.

Changed source components, destination identity/bytes, parents or corrupt retained intent stop recovery without overwrite or deletion of substitutions. Keep both names and the private local intent for explicit inspection; no automatic rollback/retry is claimed.
If no pending intent remains after an unconfirmed terminal receipt, inspect both exact old/new names with List/Reopen rather than retrying.
Rename does not run a model/tool, register or enable a definition, import executable content, archive a package or mutate a profile original ([dedicated writer](../src/Kora.Windows/Skills/WindowsOwnedDeclarativeSkillStore.Rename.cs), [admission and audit](../src/Kora.Application/Skills/OwnedSkillRenameWorkflow.cs)).

## Author and run an ordered host observation workflow

Use the **Kora-owned observation workflow** view in the expanded workbench, typed commands below, or the same commands with the current assistant-name voice prefix ([hosted editor](../src/Kora/ObservationWorkflowView.cs)).
This native v4 package declares actual ordered actions, not executable guidance inferred from model text ([declaration](../src/Kora.Core/Skills/ObservationWorkflowDefinition.cs), [host owner](../src/Kora.Application/Skills/ObservationSkillWorkflow.cs)).

1. `owned skill workflow create inspection 1.0.0` opens a volatile draft. Set `owned skill workflow name: Inspect host readiness` and `owned skill workflow description: Read the version and recorded local runtime`.
2. Enter this complete literal definition in the native JSON field, or after `owned skill workflow definition: `:

```json
{"steps":[
  {"tool":"application.get_version","input":{}},
  {"tool":"readiness.get","input":{"offset":0,"count":6}},
  {"tool":"runtime.get_status","input":{"id":"local.inference"}}
]}
```

3. Choose **Validate**, then **Save**, or `owned skill workflow validate` and `owned skill workflow save`. Review both complete files and continue, then separately confirm **Save disabled revision**. For voice, use the two exact stage commands below. Saving keeps the immutable package disabled and runs no step ([save owner](../src/Kora.Application/Skills/OwnedSkillSaveWorkflow.cs)).
4. Choose **List** and select the saved source. **Reopen** or `owned skill workflow reopen inspection 1.0.0` reads that exact version without enabling it. Existing versions cannot be overwritten.
5. Choose **Targets** (`owned skill workflow targets`), select one displayed existing Active conversation, and enter the unchanged original request. Exact typed controls are `owned skill workflow target <session-id>` and `owned skill workflow request: <literal>`. **Next targets** pages without creating or resuming a session.
6. Choose **Review**, or `owned skill workflow review inspection 1.0.0`. Review the complete saved source, original request, exact Active target and all host bounds. Separately choose **Enable** (`owned skill workflow enable`); this temporary one-shot review expires after two minutes. Neither the declaration nor enablement approves any action.
7. Choose **Invoke** (`owned skill workflow invoke`). Each step opens **Approve exact observation step**, showing its exact action/input and original request/target. Approve only that step once, or Cancel. While that exact step review is pending, `owned skill workflow approve-step` or `owned skill workflow deny-step` accepts or declines it through the same gate.
8. Inspect the complete source-labelled result and typed state. `owned skill workflow status` reports whether owned work has joined. **Cancel** or `owned skill workflow cancel` closes further dispatch and joins actual work, including cancellation-ignoring source reads. It never claims physical termination merely from a cancellation request.

Package review, separate Save confirmation, each step approval and unsaved-draft discard use supporting review tabs in the same window. No action is approved by displaying its tab ([review owner](../src/Kora/ObservationWorkflowView.cs)).
With the matching review displayed, say the assistant name followed by its exact command. Each command completes only that stage after a short spoken readback ([confirmation route](../src/Kora/ObservationWorkflowController.cs)).

| Displayed review | Exact command |
| --- | --- |
| Review exact workflow package | `owned skill workflow continue-save` |
| Save disabled exact workflow | `owned skill workflow confirm-save` |
| Discard unsaved workflow draft | `owned skill workflow discard-draft` |

Save readback names the workflow, ID, version, step count and destination folder. It explains that the new revision stays disabled, cannot overwrite an existing version and runs nothing. Discard readback warns that the unsaved draft will be lost. Manifest, guidance and step inputs remain on screen and are never spoken ([readback owner](../src/Kora/ObservationWorkflowView.cs)).

Generic yes, another stage or a stale review cannot confirm. If speech is unavailable or forbidden, use the current on-screen buttons. A voice-started Save or Close can hand over only to the next exact confirmation capture at each stage; other capture, privacy, ownership or call changes retire it ([confirmation and capture admission](../src/Kora.Application/ViewModels/MainViewModel.OwnedSkillAuthoring.cs)).
Keyboard focus starts on the complete read-only review; Tab reaches its explicit decision buttons. **Cancel**, Escape, hiding/minimizing the owner or switching away from the review retires that decision; a clicked approval cannot outlive its original presentation ([lifetime tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ObservationWorkflows.cs)).
Leaving the editor retains the volatile draft, but retires pending validation/review/enablement. Already admitted work remains owned until it joins; an unseen next step cannot gain approval or publish a late result. Returning requires fresh review, not replay ([controller](../src/Kora/ObservationWorkflowController.cs)).
Focus returns to the original control only while its presentation remains visible and eligible. Declining the first step launches no observation; declining a later step never approves remaining steps or publishes partial success ([execution owner](../src/Kora.Application/Skills/ObservationSkillWorkflow.cs)).

The only admitted IDs are `capabilities.list`, `capabilities.get`, `application.get_version`, `readiness.get`, `runtime.list`, and `runtime.get_status`. Inputs and complete results use their existing [registry schemas](../src/Kora.Core/Tools/ReadOnlyCapabilityCatalog.cs).
Pages remain explicit; there is no automatic pagination or guessed continuation ([execution tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ObservationWorkflows.cs)).

The host assigns step numbers and enforces 1-6 steps, 8192 UTF-8 source bytes, 1024 bytes per input, 4096 total input bytes, 4096 bytes per result and 8192 complete labelled result bytes ([bounds](../src/Kora.Core/Skills/ObservationWorkflowDefinition.cs)).
Invocation has a 15-second total budget, including step reviews. Excess input is rejected, never truncated or silently dropped ([exact-threshold tests](../tests/Kora.Core.UnitTests/Skills/ObservationWorkflowDefinitionTests.cs)).
Excess output fails the entire workflow; earlier observations are not presented as partial success ([complete-result threshold tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ObservationWorkflows.cs)).

Source replacement/change/removal, dependency observation changes, held/changed session profiles, target changes, original channel loss, policy revocation, privacy/call/ownership loss, denial, expiry and cancellation close the next step and suppress a late complete result ([host tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ObservationWorkflows.cs)).
Failed or cancelled runs require fresh explicit review; no retry or alternate destination occurs ([native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ObservationWorkflows.cs)).

Results stay in this private workbench view. The selected conversation binds the reviewed operation; its history is neither read nor written ([native and hosted forbidden-effect tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ObservationWorkflows.cs)).
These actions read already-recorded host state, without setup probes, network, new tool registration, settings writes, arbitrary file access, scripts, references, branches, loops, models or hosted disclosure. Provider/tool-loop E/Q remains unavailable; native deterministic evidence does not enable it ([workflow owner](../src/Kora.Application/Skills/ObservationSkillWorkflow.cs)).

`owned skill workflow editor` opens this view in the same workbench. **Close** (`owned skill workflow close`) offers explicit discard for an unsaved volatile draft; cancel keeps it open. Nothing is autosaved ([editor lifecycle](../src/Kora/ObservationWorkflowController.cs)).
Exit/restart/handoff likewise cannot silently discard it. Save first to retain the package. Cancellation retires the original owner: Close/discard and open a fresh workflow before another operation. No draft is autosaved ([controller](../src/Kora/ObservationWorkflowController.cs)).

## Delete one saved owned source

### Confirm the displayed publication, deletion or rename review by voice

Both stages keep their on-screen buttons. With a review open, say the current assistant name and the exact command for that stage. Kora speaks the readable name, ID, version, destination, file count and effect before accepting it; manifest and guidance content are never spoken ([review owner](../src/Kora/OwnedSkillEditorView.cs)).

- Publish after **Save**:
  - First review, continue: `owned skill review publish daily-review 1.0.0`
  - Separate final confirmation: `owned skill confirm publish daily-review 1.0.0`
- Delete:
  - First review, continue: `owned skill review delete daily-review 1.0.0`
  - Separate final confirmation: `owned skill confirm delete daily-review 1.0.0`
- Rename:
  - First review, continue: `owned skill review rename example 1.0.0 renamed`
  - Separate final confirmation: `owned skill confirm rename example 1.0.0 renamed`

Only the displayed stage and exact identities are accepted. Generic yes, another identity, a final confirmation at the first stage, and a retired review do nothing. If speech is unavailable or forbidden, voice cannot confirm; use the current on-screen buttons. Call protection remains unchanged ([confirmation route](../src/Kora.Application/ViewModels/MainViewModel.OwnedSkillAuthoring.cs), [native confirmation](../src/Kora/OwnedSkillEditorController.SpokenConfirm.cs)).

For a voice-started operation, only the next exact confirmation capture can continue each stage. Another capture or loss of privacy, consent, ownership or original authority retires it; open the operation again and review the current source. Rename recovery keeps its separate on-screen reviews ([capture handover](../src/Kora.Application/Skills/OwnedSkillQuestionContinuation.cs)).

Use **List** in the owned skill editor, select one native v1/v2/v3/v4 saved version, then **Delete**; or type `owned skill delete daily-review 1.0.0`.
Activated voice uses the current assistant-name prefix and the same reviews, including the exact stage confirmations above. Unsaved edits first require the existing **Save / Discard / Cancel** choice ([controller](../src/Kora/OwnedSkillEditorController.cs)).

Review the exact owned destination, complete manifest and guidance (the complete JSON definition for a native v4 observation workflow), declared tool dependencies, references-none boundary and use impact.
Then separately confirm **Delete only this exact owned source**, or Cancel. The two-minute, single-operation review cannot be reused after source, draft, selection, catalogue, authority, ownership, privacy or channel changes ([review owner](../src/Kora.Application/Skills/OwnedSkillDeletionWorkflow.cs)).
**Escape** rejects either deletion review without confirming or deleting anything; the editor, draft and saved source remain intact.
Both reviews block editor input and return focus to that exact dialog. A choice
completes only after native closure, while the original editor remains visible
and eligible. Closing or hiding the owner, retiring its authority or cancelling
the operation rejects an accepted choice; none approves deletion or recovery.

Deletion removes only `manifest.yaml`, `instructions.md` and the now-empty exact version directory. The ID/root directories and unrelated versions remain.
Saved native v4 observation workflows use this same deletion operation, not a separate writer or the workflow editor's Close action. Deletion never runs their observation steps. Existing reviewed or enabled uses fail closed at their next exact-source revalidation; they cannot use deletion as approval or automatically follow another revision.
Bundled/shared/profile originals, reference packages, arbitrary paths and recursive tree deletion remain unavailable ([owned store](../src/Kora.Windows/Skills/WindowsOwnedDeclarativeSkillStore.Deletion.cs)).
Native v5 Markdown packages are rejected from this deletion operation after
primary declaration and inventory inspection, before reading reference bodies
or deleting any file. This does not grant component-read consent or package deletion.
If you choose **Save** for an unsaved edit before deletion, the new disabled
revision is separately reviewed and published first. Its reopened source is
revalidated within that save operation before each review and final publication;
deletion still requires its own two reviews.

Confirmed deletion requires absence readback. The editor clears its saved catalogue; use **List** again. Future source-dependent use revalidates the exact source and fails closed if missing or replaced.
Retained editor text keeps its deleted-source binding: editing it or changing its version does not make it a fresh unsaved source for simulation or refinement. Explicitly **Create** a new draft, or **Reopen** a present exact source, before model use; deletion does not silently discard the buffer.
Deletion cannot start while a simulated test owns work. Cancel the test and wait for its actual source/model work to join before separately reviewing deletion; a simulated result never approves deletion.
Deletion does not physically cancel immutable admitted tasks, erase independent grants/history/audit, transfer authority or enable anything. External dependents are not exhaustively inventoried ([use revalidation](../src/Kora.Application/Skills/OwnedSkillInvocationWorkflow.cs)).

Partial deletion, lost authority after an effect, unavailable audit or readback is **unconfirmed**, not rollback or success. Mutation is held: do not retry or recreate that exact source.
Inspect the remaining exact files and audit before manual recovery; restarting does not establish a successful deletion. The same store instance refuses republication of a retired ID/version; use a new version for new work ([native regressions](../tests/Kora.Windows.IntegrationTests/Skills/OwnedSkillDeletionTests.cs)).

## Create a new skill from a purpose

This bounded operation implements initial **native v1 literal, explicitly selected native v3 required-literal, or fixed-component native v5 primary** guidance generation through the [existing proposal owner](../src/Kora.Application/Skills/OwnedSkillGuidanceRefinementService.cs). Generation stays unavailable while the local runtime is unqualified; it never falls back, installs a model or claims qualification.

1. Type `create a skill that explains a deployment failure`, or say it with the current activation name, for example **Kora, create a skill that explains a deployment failure**.
2. The same editor retains the unchanged original purpose and assigns a new ID/version and owned destination. Supply only the missing bounded fields: `owned skill expected-input: User supplied failure text` and `owned skill expected-output: An explanation and next questions`. Enter **none** explicitly if no input is needed. Native fields are equivalent; input/output prose never declares required names.
3. Optionally replace the host's default readable name and description. For required inputs, explicitly select `owned skill inputs required-literal` and declare the exact names in guidance before generation, for example `owned skill guidance: ${input:topic} ${input:environment}`. The existing v3 parser admits at most eight distinct bounded names in first-use order; repeated markers share one name. Otherwise retain native v1. Choose **Generate initial guidance**, or `owned skill generate`. Review the unchanged purpose, exact input/output fields, selected format and **frozen required input names in first-use order**, then separately confirm **Generate local guidance proposal**. Before that admission, nothing is sent to a model.
4. Review the **complete generated manifest and guidance**, exact host-chosen owned destination, local runtime, tools none and references none. **Use proposal for next Save** stages only that exact source in memory. **Reject proposal** preserves the original fields and draft, with no save.
5. To refine the staged guidance, enter `owned skill critique: Make the generated steps clearer.` and use the existing **Refine** operation below. It compares against the generated guidance, not the initial placeholder. Original purpose/input/output and catalogue bindings remain attached; the model cannot change metadata or destination.
6. Choose **Validate**, then **Save**, review both complete files and the exact destination, and continue to the **separate native publication confirmation**. Only **Publish exact new version** saves the atomic no-overwrite package, **disabled**. Enablement and invocation remain independent exact-revision operations.
7. Reopen that exact saved ID/version, then separately review/enable/use it through [required-literal invocation](#required-literal-guidance-inputs). Select the Active target and original task, bind literal values or privately answer the declared questions, preview the complete expansion and separately confirm the canonical local tools-none invocation. Generating, adopting, saving or answering a question never approves Use.

For v1/v3, only the purpose, input/output fields and (for v3) host-parsed original-user-declared names enter one local tool-free turn. Output must be exactly one JSON `body` string and preserve those names in first-use order; missing, extra, reordered or malformed markers reject adoption ([proposal validation](../src/Kora.Application/Skills/OwnedSkillGuidanceRefinementService.cs)).

The model cannot infer names, alter the manifest/schema, ID/version or destination, or choose tools. Invented IDs, paths, tools, effects, dependencies or extra JSON fields are rejected, not stripped. Guidance remains untrusted data, never approval or executable metadata ([owned document](../src/Kora.Core/Skills/OwnedDeclarativeSkillDocument.cs)).

For explicitly selected v5, follow [fixed-component primary generation](#generate-primary-guidance-for-your-fixed-markdown-components) instead: its separate disclosure also includes the entire original-user-authored tree and host destination. V1/v3 disclosures remain reference-free.

Starting a new skill in an editor that previously saved or reopened a Markdown
package clears only the old volatile draft's component tree, pending component
edit, simulated fixture and its authority, and saved-source binding. An unsaved edit still requires explicit Save,
Discard or Cancel before that reset; Cancel preserves it. The previous immutable
package is unchanged. Initial generation starts with native v1 and references
none; it does not reuse the old package's content or enablement.

Complete serialized model input must fit **32768 bytes** and the complete two-file source **64 KiB**; there is no truncation. Missing fields, malformed output, provider failure, cancellation or late results do not save or enable anything. Draft/required-name/format/clarification/name/source/catalogue changes retire proposals; privacy, original channel and ownership must remain current throughout disclosure, generation, proposal review and Save. Occupied or ambiguous names require choosing another name or cancelling, never automatic overwrite. Cancellation retains originals and the volatile draft; the host owns an ignoring model until it joins ([proposal lifecycle](../src/Kora/OwnedSkillEditorController.Refinement.cs), [atomic store](../src/Kora.Windows/Skills/WindowsOwnedDeclarativeSkillStore.cs)).

## Complete operation

Use typed commands, current-name activated voice (for example, **Kora, owned
skill create daily-review 1.0.0**), or the native editor controls:

1. `owned skill create daily-review 1.0.0` opens a volatile new draft.
2. `owned skill name: Daily review` supplies its readable name.
3. `owned skill description: Review the day` supplies its description.
4. `owned skill guidance: Summarize the completed work and list open questions.`
   supplies literal guidance. Native editing supports multiline guidance.
   Commands in guidance remain text, not additional authoring commands.
5. `owned skill validate` validates the complete native two-file package.
6. `owned skill save` opens a complete review of **both files**, the exact fixed
   destination, local-only/tool-free/reference-free declaration and inactive state.
7. Continue to the **separate native publication confirmation**. Only **Publish
   exact new version** authorizes the directory publication. Voice/typed Save
   does not confirm that final write.
8. `owned skill list`, then select a saved version and use **Reopen**, or use
   `owned skill reopen daily-review 1.0.0`. Reopen reads the actual saved package;
   it does not select it for model use.

If you edit the draft while Reopen is reading the saved source or awaiting
declared-component read consent, that Reopen is retired. Your new text,
component edits and original source binding remain intact and unsaved; a late
read cannot replace them. Save or explicitly discard those edits before
reopening again. Cancelling or closing still waits for actual source reads
to finish, even if they ignore cancellation.

`owned skill editor` opens the controls without generating content.
`owned skill cancel` retires authoring authority and cancels pending review/I/O.
The controller retains ownership until the actual operation finishes, even if
an I/O provider ignores cancellation.

Save stays bound to the input that requested it, not just the input that opened
the editor. A later activated-voice Save must remain current through both native
reviews and publication; native confirmation cannot replace withdrawn voice
authority. The same rule applies when you explicitly choose **Save** for a dirty
draft before Create, Reopen or Delete. Withdrawal preserves the unsaved draft
and stops that continuation. An accepted generated/refined proposal also keeps
its original proposal authority; it does not authorize a later Save. Successful
write audit identifies the actual Save input channel. Saved packages remain
disabled and source identity, complete-byte review and readback are unchanged.

Closing, exit, restart and handoff review a dirty draft with **Save**, **Discard**
and **Cancel**. Cancel keeps the draft open and blocks the requested departure.
Save still requires Validate and both native review stages. Privacy, call,
ownership or original-input retirement prevents saving; recovery does not renew
old voice or draft authority. A retired draft can only be explicitly discarded
or retained. After privacy recovers, `owned skill editor` can show that draft
under fresh private presentation eligibility for Discard/Cancel, never to renew
Save authority. Drafts are not autosaved.

Source reviews, generation/refinement reviews, simulated examples/results and
unsaved-draft choices are modal: finish or dismiss the current dialog before
editing the draft again. Attempts to return to the editor bring its exact
review forward instead. A clicked choice completes only after the dialog
closes; cancellation or expired eligibility cannot become confirmation during
that handoff. Save keeps its separate publication confirmation.
Escape dismisses only the current review after actual native closure; it never
confirms publication, starts inference or discards the editor's volatile draft.


## Generate primary guidance for your fixed Markdown components

Start with **create a skill that ...** and supply the original expected input/output. Before generation, explicitly select `owned skill format markdown-package`, retain **No tools**, and author/apply every component as described [below](#author-a-markdown-component-package). The model never chooses or reads files ([editor](../src/Kora/OwnedSkillEditorView.cs)).

1. Choose **Generate initial guidance** (`owned skill generate`). Review the unchanged purpose/input/output, exact complete native v5 manifest, old primary, all one-to-four component paths/literal bodies and host destination.
   Separately confirm **Generate local guidance proposal** for one local tools-NONE turn; no history, memory, attachments, source reads or hosted fallback are admitted ([disclosure](../src/Kora/OwnedSkillEditorController.Refinement.cs)).
2. Compare the full old/proposed primary and every unchanged component. Only the complete primary body may change. **Use proposal for next Save** adopts only in volatile memory; Reject leaves the draft unchanged ([review](../src/Kora/OwnedSkillEditorView.cs)).
   The [canonical validator](../src/Kora.Core/Skills/OwnedDeclarativeSkillDocument.cs) rejects undeclared/malformed links and executable markup; [body-only parsing](../src/Kora.Application/Definitions/DefinitionBodyProposal.cs) rejects extra JSON fields.
3. Optional **Refine** compares against that generated proposal while preserving its tree and original purpose/input/output bindings. General reopened-v5 refinement remains unavailable ([proposal owner](../src/Kora.Application/Skills/OwnedSkillGuidanceRefinementService.cs)).
   Component/path/body, format, purpose/input/output, metadata, source/catalogue/destination, channel/privacy/owner changes retire review; restoring identical text does not revive it ([stale/cancellation regressions](../tests/Kora.Windows.IntegrationTests/OwnedSkillAuthoringNativeTests.Refinement.cs)).
4. **Validate**, then **Save** require complete whole-tree review and independent exact publication confirmation. Publication is atomic, immutable, disabled and read back; no generation or adoption saves, activates or invokes anything ([publication owner](../src/Kora.Application/Skills/OwnedSkillSaveWorkflow.cs)).
5. After reopening and independently consenting to component reads, use the existing complete-package review, separate enablement, Active target/request preview and one-use LocalOnly tools-NONE invocation. The genuine answer or truthful HOST terminal belongs to the original conversation ([use workflow](../src/Kora.Application/Skills/OwnedSkillInvocationWorkflow.cs)).

Both the complete serialized authoring input and canonical complete-package invocation context must fit **32768 UTF-8 bytes**, without truncation. Existing per-component/depth/tree limits still apply. An unqualified provider remains unavailable; deterministic fixtures do not qualify or enable one ([proposal owner](../src/Kora.Application/Skills/OwnedSkillGuidanceRefinementService.cs)).

These are separate decisions, not inherited authority: disclosure, volatile adoption, Validate, disabled Save, reference-body admission, enablement and invocation ([complete interaction regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.OwnedSkillPackageGeneration.cs), [stale/cancellation regressions](../tests/Kora.Windows.IntegrationTests/OwnedSkillAuthoringNativeTests.Refinement.cs)).

## Author a Markdown component package

The [native v5 component editor](../src/Kora/OwnedSkillEditorWindow.cs) creates one
Kora-owned declarative skill with separate finite Markdown reference files.
It is not a script package, shared-profile editor or executable workflow.
Optional [initial primary generation](#generate-primary-guidance-for-your-fixed-markdown-components) is separate from manual editing and never chooses components. V3 input substitution remains separate; v5 guidance and reference text, including `${input:name}`, stay literal.

1. Create a new ID/version, name, description and primary guidance as above.
2. Select **Declared Markdown component package (native v5; literal; no tools)**,
   or enter `owned skill format markdown-package`. Select **No tools**.
3. Enter an exact package-relative path and its complete literal Markdown body
   in the component controls, then **Apply component**. For example:
   `owned skill reference references\guide.md: Review the original prose for clarity.`
   Add another with `owned skill reference rubric.md: Separate observations from assumptions.`
   The native body field supports multiline text; this does not read a source file.
4. Select a declared path to inspect/edit its own body. Apply it again to replace
   only that staged component. **Remove component**, or
   `owned skill remove-reference rubric.md`, explicitly removes that path from
   the next proposed tree. Unapplied component edits must be applied or removed
   before Validate; switching format cannot silently drop components.
5. **Validate**, then **Save**. Review the complete original and proposed trees,
   added/modified/removed paths, exact text/byte counts, source, destination and
   whole-package digest. Continue to the **separate native publication
   confirmation** and choose **Publish exact new version**. Every component
   is published together, disabled, with no overwrite, enablement or execution.
6. After restart, **List** shows saved versions without reading reference bodies.
   **Reopen** first shows the exact primary declaration. Separately authorize
   only those declared owned Markdown reads to inspect the complete saved tree.
   To edit it, choose a **new version**; the original remains immutable and is
   checked/pinned through publication. Changed or replaced source means reopen
   and review again, not overwrite or silently copy a newer tree.
7. For use, enter `owned skill use <id> <version>`. Review the primary files and
   declared relative paths; no reference bodies have been read yet. Choose
   **Authorize only the exact declared owned Markdown reads**, or
   `owned skill read-references`. Review the **complete primary and every
   reference**, then separately **Enable exact reviewed revision once**.
8. Select one existing Active conversation, supply the unchanged original task,
   preview the complete local invocation and separately confirm it as in the
   existing use operation. The original task and genuine answer or truthful
   unavailable/failure terminal are retained there. **Using one for an answer
   remains unavailable in this build** while the local runtime is unqualified;
   there is no hosted fallback, tool send or automatic retry.

Readable-name selection uses the same separate owned-component read consent and
complete reviewed consumer. Typed and current-name activated commands preserve
the original channel; final publication remains a distinct confirmation with an on-screen button or the exact stage command above
([authoring route](../src/Kora.Application/Skills/OwnedSkillAuthoringCommand.cs),
[reviewed use](../src/Kora.Application/Skills/OwnedSkillInvocationWorkflow.cs)).

Paths are one to four distinct lowercase ASCII Markdown names, optionally in
directories such as `references\guide.md`, with at most four segments. Each
segment is at most 64 characters, each whole path at most 240. Absolute/UNC/URL
paths, slash aliases, traversal, device names, reparse points, hardlinks,
streams, undeclared/missing entries and unsupported binary/executable content
are rejected. References cannot read further references or contain active
markup/URLs/executable fences. The primary may link only to its declared paths.
No automatic discovery, imports, scripts, hooks, assemblies, plugins, tool
implementations or model-selected paths are supported
([shared declaration](../src/Kora.Core/Skills/SharedSkillReferenceDeclaration.cs),
[owned format](../src/Kora.Core/Skills/OwnedDeclarativeSkillDocument.cs)).

Each reference is nonempty strict UTF-8, at most 16 KiB; the **entire** package,
including manifest and instructions, is at most 64 KiB. The saved catalogue
holds at most 32 immutable versions and 1 MiB across all complete stored
packages. List counts declared reference sizes without reading their bodies;
an oversized catalogue fails without returning a partial list.
The **complete serialized
input** also must fit 32768 bytes, including escaped metadata, primary, every
reference, policy and original task. These are aggregate limits, not independent
budgets to multiply. Nothing is truncated or omitted. v5 uses the same closed
eight-field manifest with `kora-skill-format: 5`, `tools: none` and an ordered
`references: references\guide.md, rubric.md` declaration. Unknown formats require
an explicit compatible migration; old v1/v2/v3 bytes are never reinterpreted
([canonical context](../src/Kora.Core/Skills/OwnedSkillGuidanceContext.cs)).

Saving is not proof of harmlessness or permission to use a component.
Source edits/replacement, component exclusion/revocation, ownership, privacy,
call/channel/task/session retirement or cancellation invalidate pending use.
Read/model resources are joined even when cancellation is ignored; late content
cannot revive authority. Unconfirmed publication retains the existing explicit
List/Reopen recovery and is **not a rollback** or an invitation to retry Save
([publication regressions](../tests/Kora.Windows.IntegrationTests/Skills/OwnedSkillMarkdownPublicationTests.cs),
[whole-operation regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.OwnedSkillMarkdown.cs)).

## Refine the current instruction-only guidance

The bounded refinement operation supports the current Kora-owned **declarative,
instruction-only draft**: native v1 literal guidance or native v3 required
literal inputs. Tool-declaring v2 skills, shared originals, scripts, fixtures and
general package generation are not supported. The bounded initial v1 operation above is separate. This does not complete the entire Builder.

1. Create a draft and supply its metadata and complete guidance as above. If you
   reopened an immutable version, first enter a **new version** in the native
   editor. The saved source is still checked; refinement never replaces it.
2. Enter the original critique in the native field, or use
   `owned skill critique: Make the steps clearer without changing the inputs.`
   Typed/current-name activated voice preserves the literal critique and its
   original channel eligibility.
3. Choose **Refine**, or `owned skill refine`. Explicitly confirm **Generate
   local guidance proposal** after reviewing the local disclosure.
4. Review the **complete current guidance** and **complete proposed guidance**.
   **Reject proposal** keeps the draft and critique unchanged. **Use proposal
   for next Save** stages only that exact replacement in memory; it does not
   edit the draft, validate it, save it, enable it or invoke a skill.
5. Choose **Validate**, then **Save**. Both existing complete two-file reviews
   remain mandatory, including the **separate native publication confirmation**.
   The manifest bytes, format, ID/version, metadata and v3 required input names
   stay unchanged. Publication creates a new immutable **disabled** package.
6. Use the separate saved-revision review, enablement and invocation below.
   Proposal approval and publication are not consent to use the skill.

Local guidance proposals use a host-selected native body-only JSON schema ([schemas](../src/Kora.Core/Dependencies/ModelOutputSchemas.cs)).
Decoded output still passes complete package and required-input validation before comparison. Schema-constrained generation grants no Save approval ([proposal validation](../src/Kora.Application/Skills/OwnedSkillGuidanceRefinementService.cs)).

Only the unchanged critique and complete current guidance go to the existing
admitted **local tools-none** model route. No history, memory, attachments,
reference execution, scripts, nested agents, hosted/bootstrap fallback or model
installation is added. An unqualified provider remains visibly unavailable.
Guidance and model output are inert untrusted content, never publication,
permission or tool authority. Structural validation does not establish semantic
harmlessness. The complete serialized input must fit **32768 bytes** and the
exact two-file package must fit **64 KiB**; nothing is truncated or stripped.
Native v1 input-looking text stays literal. Native v3 input names cannot be added,
removed or renamed by a proposal.

Draft/critique edits, cancellation, expiry (two minutes), changed/missing
reopened source, occupied target version, original channel loss, privacy or
ownership loss invalidate review. `owned skill cancel-refinement` or **Cancel
refinement** cancels only refinement, retaining the draft and critique. Late
output cannot become a review or Save; the host retains the actual model/resource
ownership until it joins. Rejection, cancellation, unavailable and malformed
output never autosave. Ordinary manual authoring and dirty-draft recovery keep
their existing separate authority.

## Simulate one tool-free example

Use the current editor's **native v1 literal, no-tools draft**, or explicitly **Reopen** one saved v1 revision. This subset does not support native v2 WebPageGet, native v3 required inputs, native v4 observation workflows, reference-bearing definitions, shared skills, mocked tool responses or arbitrary validators ([closed fixture rules](../src/Kora.Core/Skills/OwnedSkillFixture.cs)). Input-looking text and workflow-looking JSON in v1 guidance stay literal evidence; they are not bindings or executable steps.

1. Enter one ephemeral fixture in the editor's simulated fixture field, or use `owned skill fixture: <closed-json>`. For example:

   ```json
   {"input":"Say example only.","assertions":[{"kind":"equals","value":"example"},{"kind":"contains","value":"example"}]}
   ```

2. Choose **Test**, or `owned skill test`. Review the complete manifest, guidance, unchanged fixture and complete serialized local tools-none input. Expected assertions stay host-side, not in the model request.
3. Explicitly choose **Start SIMULATED test**, or say `owned skill start-test` with Kora's configured name prefix. The first voice request reads back the skill/version, exact fixture and simulated tools-none limits. Confirm only after the complete readback: say `owned skill start-test` separately, or choose **Start SIMULATED test**. A voice-started fixture or Test reads back automatically. When automatic replies are enabled and admitted, reply with the exact phrase without a name prefix; only that bounded reply capture can continue the original voice input. Other capture changes retire it. Readback failure never counts as confirmation; use the still-current native review, or open Test again. Only separate confirmation starts one separately admitted local inference; setup and **Validate** never do ([test review and readback](../src/Kora/OwnedSkillEditorController.Fixtures.cs), [reply admission](../src/Kora.Application/ViewModels/MainViewModel.ConfirmationReplies.cs)). No provider is qualified in this build, so the real operation reports unavailable; deterministic test adapters exercise the host flow, not runtime qualification.
4. If available, inspect the **SIMULATED / PASS** or **SIMULATED / FAIL** result, exact complete output in its own read-only field, and each host assertion result. Matching is case-sensitive ordinal, without trimming, normalization, regex or evaluation. Dismiss the volatile result; it is not saved as conversation facts.
5. **Cancel test** / `owned skill cancel-test` cancels only the example. Cancellation, closing and disposal retain ownership until actual source reads and model work join; late output is not disclosed. The draft stays intact. Completion, rejection or failure retires the test review; restoring source bytes does not renew it.

Press **Escape** from a read-only source field or another control in the simulation review to reject it before inference, or in the result window to dismiss the volatile result. Escape never chooses **Start SIMULATED test**, saves, enables or grants anything; the draft and fixture stay intact.

Generation/refinement and simulation share one busy editor slot. **Cancel test** does not close a generation/refinement review; **Cancel refinement** does not close a simulated-test review. A reviewed generated/refined native v1 proposal can be tested, but simulation neither consumes its separate Save approval nor publishes it ([editor ownership](../src/Kora/OwnedSkillEditorController.cs)).

The [workflow](../src/Kora.Application/Skills/OwnedSkillFixtureWorkflow.cs) accepts at most **8192 UTF-8 bytes** of complete fixture JSON, **4096 bytes** of input, **1–8 assertions**, and **1024 bytes** per nonempty assertion value. Only `input` and `assertions` exist; each assertion has exactly `kind` and `value`. Unknown/duplicate fields, unknown assertions, malformed/control text and oversized input/output are denied, never ignored or default-passed.

The complete model envelope must fit **32768 bytes**; output uses the existing model output bound. Nothing is truncated or automatically rewritten. Source, draft, fixture or saved-selection edits, original-channel/privacy/ownership loss, provider configuration changes, stale host generations and two-minute expiry invalidate the pending run/result ([editor owner](../src/Kora/OwnedSkillEditorController.Fixtures.cs)).

This is **SIMULATED structure/example behavior only**, not a real observation, proof of harmlessness, qualification, trust or permission. No actual tools, network, shell, files, MCP, grants, history, memory, attachments, hosted fallback or source expansion are authorized. Fixtures stay in memory, separate from the unchanged skill format. Both the draft and any reopened source must be native v1; native v5 declaration or complete reference packages are refused before source reads, review or inference, even if their primary text is inert. **Save**, **Enable**, **Use** and any independently admitted real trial retain their own reviews and normal permissions; passing a fixture does none of them.

### Refine a reopened native v6 MCP skill's literal guidance

This same **Refine** operation also supports one already owned, reopened native
v6 read-only MCP skill. Select a **new immutable version** natively and keep the
complete original manifest unchanged apart from that version. Server, tool,
source revision and schema digest remain exactly native-selected. The model
receives only the unchanged critique and complete literal guidance, with **tools
none**; declared MCP capability is not authoring permission.

An exact, still-held trusted runtime descriptor must already be available from
an independently admitted MCP operation. Authoring never connects, discovers,
refreshes, reads account-bound configuration or references, or invokes a tool
to make this prerequisite available. Missing or withdrawn proof is explicitly
unavailable; this build does not qualify an MCP provider or local model.

The descriptor is ephemeral and retains the original runtime expiry. Every
runtime validation attempt retires the previous observation before I/O; only
successful complete validation of an already approved, unused selected tool
can produce another observation. A captured authoring proposal cannot follow
that replacement. Source/control observation attempts, policy replacement,
account/transport withdrawal, cancellation, disposal or unknown state retire
it. This is observed host state, **not unobserved disk or remote freshness**.
Separate invocation still physically revalidates source, account, schema and
permission ([trusted policy](../src/Kora.Application/Mcp/McpReadOnlyPolicy.cs),
[runtime owner](../src/Kora.Application/Mcp/McpInvocation.cs)).

Review compares the complete unchanged new-version manifest and old/new
guidance, distinguishing the declared MCP capability from tools-none authoring.
Acceptance stages only volatile guidance. **Validate**, complete original/new
package comparison, separate publication confirmation and immutable readback
remain required. The original stays unchanged; the new version is disabled,
without inherited grants, enablement or invocation.

New arbitrary tool-bearing drafts and initial MCP generation remain refused,
as do v2 HTTP, v4 ordered workflows, v5 reference packages and unknown formats.
Native v4's ordered steps/inputs are not free prose and cannot be model-refined
through this operation.

## Review and invoke one saved revision

For an exact readable-name request spanning owned and registered shared instruction-only skills, use the [named invocation operation](commands-tasks.md#invoke-an-instruction-only-skill-by-readable-name).
It includes explicit local inspection, source disambiguation and complete canonical review/confirmation, not automatic selection or invocation. The direct ID/version route below remains available ([named host](../src/Kora/NamedSkillInvocationController.cs)).

Saving, listing and reopening never invoke a model. To use one saved package:

1. Select an exact saved ID/version and choose **Use**, or enter
   `owned skill use daily-review 1.0.0`. Review the complete manifest and
   guidance as inert, untrusted content, with **LocalOnly**, **tools none**
   and **references none** scope.
2. Separately choose **Enable exact reviewed revision once**, or
   `owned skill enable`. This creates only a volatile single use, expiring
   two minutes after review. The saved document remains inactive.
3. Choose **Refresh existing Active conversations** (`owned skill targets`).
   Select one displayed exact target, or use `owned skill target <session-id>`.
   `owned skill next-targets` pages the existing conversations; no session is
   created or resumed.
4. Enter the original request, or `owned skill request: <literal>`. Its exact
   whitespace and content are retained unchanged in that conversation.
5. Choose **Preview complete local invocation** (`owned skill review-use`).
   Review the target and complete serialized local context. Only host
   correlation identifiers are freshly stamped at admission; all policy,
   original request and both complete evidence files are shown.
6. Separately choose **Confirm exact invocation once** (`owned skill invoke`).
   The existing admitted local model route retains its answer, or a truthful
   unavailable/failed terminal, in that exact conversation. An unqualified
   provider stays unavailable; there is no hosted fallback or automatic retry.

The native v1 operation admits no tools, MCP, scripts, hooks, references or nested agents ([instruction-only consumer](../src/Kora.Application/Skills/OwnedSkillInvocationWorkflow.cs)).
Every owned package requires the current host use-exclusion policy, even when it declares no references. Excluding either primary file blocks direct exact-ID/version review and subsequent use; Markdown packages also check every declared component.
A pending review cannot override an exclusion or recover merely because it is removed: independently allow use, then begin a fresh exact-source review and separate enablement ([shared owned-use guard](../src/Kora.Application/Skills/OwnedSkillInvocationWorkflow.cs)).
A valid saved 64 KiB package may exceed the **32768-byte complete serialized
input** limit. Invocation then fails visibly before submission; no content is
truncated. The exact private non-reparse package directory, both file identities
and complete bytes are revalidated at review, admission, asynchronous model
boundaries and final disclosure.

`owned skill close-use` closes and retires use without changing the draft.
It remains available while an invocation is busy, including after typed
`owned skill invoke`. The same command with the current assistant-name prefix
is available through eligible activated voice. Like **Cancel and close use**,
it immediately clears the private use window, then waits for actual admitted
work to join; an ignoring provider does not turn a stop request into completion.
The unsaved editor draft and immutable saved package remain unchanged.
`owned skill cancel`, editor edits, closing, expiry, source changes, privacy,
ownership, channel or target loss retire authority and suppress late output.
Changing target/request after preparing an invocation requires a fresh source
review and enablement. Cancelling or closing retains ownership until actual
read/model work joins, even if cancellation is ignored. If retention is
unconfirmed, inspect that exact conversation before starting any fresh review;
an unconfirmed result is not a rollback.

## Author and use one exact read-only MCP skill

Native v6 declares **one existing included read-only MCP server/tool** and literal
inert guidance. It does not install a connector, acquire credentials, connect,
enable a provider, or grant any tool permission. Unknown account, schema or
read-only mapping remains unavailable; this is implementation only, not runtime
qualification.

1. Create a fresh ID/version in the owned editor, supply name, description and
   guidance, and select **One exact read-only MCP tool (native v6)** or
   `owned skill tool read-only-mcp`.
2. Enter the exact existing server ID, full source revision, case-sensitive tool
   name and schema digest in the labelled declaration fields. Exact commands are
   `owned skill mcp-server: <sha256>`,
   `owned skill mcp-source-revision: <sha256>`,
   `owned skill mcp-tool: <exact-name>` and
   `owned skill mcp-schema-digest: <sha256>`. Digests are 64 lowercase hexadecimal
   characters; a readable alias or endpoint is not a source identity.
3. Validate, review both complete files, and separately confirm Save. The exact
   immutable revision is **saved disabled**. List and Reopen that ID/version;
   reopening preserves every original byte and does not enable it.
4. Choose **Use**, or `owned skill use <id> <version>`. The host independently
   reads the exact private saved source. Refresh Active targets and choose one.
   Refresh included servers/accounts with `owned skill mcp-options`; neither list
   selects an item automatically. Select the existing permitted server/account
   natively, or use `owned skill mcp-server: <displayed-server-id>` and
   `owned skill mcp-account: <displayed-account-id>` in the open use window.
5. Enter the unchanged original request and exact JSON object arguments, using
   `owned skill request: <literal>` and `owned skill mcp-arguments: <json>`.
   Review the exact target/tool revision (`owned skill review-tool`), then
   separately Enable (`owned skill enable`). Review the complete invocation
   (`owned skill review-use`), then confirm once (`owned skill invoke`).
6. The native host separately reviews the current source/account connection,
   selects the real discovered read-only tool, reviews its actual schema and
   mapping, and obtains exact outgoing argument/egress permission. After the one
   exchange joins, result-use consent remains separate before local continuation.
   The window shows the actual inert result and truthful retained conversation
   terminal, not a fabricated answer or automatic retry.

The eleven-field v6 manifest adds `mcp-server`, `mcp-source-revision` and
`mcp-schema-digest` to the existing eight fields, with `kora-skill-format: 6`,
`tools: mcp.<exact-name>`, local runtime and references none. Guidance is literal:
input markers never bind arguments or confer authority. V1-v5 remain unchanged.
Generation, refinement, simulation, observation workflows, Markdown components
and automatic named invocation do not gain MCP support. The optional shared
result-question workflow is not exposed for owned v6.

Source, original channel, account, target, arguments and host admission must stay
current throughout. Editing a reviewed selection revokes confirmation and the
source review; start a fresh Use rather than renewing it. Stop/close cancels and
joins the owned operation; late output is fenced and never replayed. Native MCP
authentication/privacy/permission reviews remain mandatory even when original
commands use deliberately activated voice. No credential, install or automatic
connection effect occurs on Save, Reopen, revision review, enablement or
preparation. [Common host pipeline](../src/Kora.Application/Skills/ReviewedToolSkillInvocationWorkflow.Mcp.cs).

## Native v1 format

The host resolves the owned roaming application root. The fixed layout is
`Skills\<canonical-id>\<canonical-version>\manifest.yaml` and
`Skills\<canonical-id>\<canonical-version>\instructions.md`.
There are exactly two files, with no executable entry point or examples folder.

The complete manifest for the example is:

```yaml
kora-skill-format: 1
id: daily-review
version: 1.0.0
name: Daily review
description: Review the day
runtime: local
tools: none
references: none
```

All eight fields are required exactly once. Unknown or duplicate fields,
executable/dependency/hook metadata, v1 tools and references are rejected. This is
a closed plain-scalar format, not a general YAML object loader. Names and
descriptions use bounded one-line plain text, not quoting or YAML syntax.
The manifest has eight LF-terminated lines.

Both files require strict UTF-8 without BOMs or hidden format/control characters
(ordinary tabs/newlines in guidance are allowed). The aggregate exact file size
is at most 64 KiB, including metadata; the manifest is at most 4096 bytes.
The readable name is at most 128 characters and description at most 1024.
Guidance is nonempty literal text. It is not executed, imported, dereferenced or
sent to a provider by saving.

IDs are lowercase ASCII letters/digits/hyphens, start with a letter, have no
trailing or doubled hyphens and are at most 64 characters. Windows device names,
paths and private staging names are rejected. Versions have three canonical
decimal components, each at most four digits, with no leading zeros except `0`.
Every immutable version counts toward the 32-package catalogue limit.

## Author and use one host WebPageGet skill

Native v2 adds only a declaration of the existing host `network.get_web_page` capability. It does not add another web utility, tool implementation, permission parser, shared-source registration or network grant. Native v1 and its instruction-only use remain unchanged ([closed formats](../src/Kora.Core/Skills/OwnedDeclarativeSkillDocument.cs), [common reviewed consumer](../src/Kora.Application/Skills/ReviewedToolSkillInvocationWorkflow.cs)).

1. Create a new ID/version and supply name, description and literal guidance as above.
2. In **Host capability declaration**, select **Host WebPageGet only (native v2)**, or enter `owned skill tool web-page-get`. `owned skill tool none` selects v1. The selection is host-defined, not an arbitrary model-supplied tool ID.
3. Validate, Save, inspect both complete files and separately confirm publication. The immutable package is saved disabled; nothing runs. V2 has the same eight fields, with exactly `kora-skill-format: 2` and `tools: network.get_web_page`.
4. Use the exact saved ID/version. Inspect its complete manifest and instructions. Refresh/select one existing Active conversation; enter your original request and one explicit public HTTP/HTTPS URL in the native URL field or `owned skill url: https://example.com/`.
5. Choose **Review exact target and tool revision** (`owned skill review-tool`), then separately **Enable exact reviewed revision once**. Review/enablement is volatile, source-bound and at most two minutes; it does not grant web permission.
6. Preview with `owned skill review-use`. Review the Kora-owned source, target, original channel/request, exact URL, local-only evidence and bounds: at most one host WebPageGet action, two model rounds, 32768-byte complete input and the existing 15-second model deadline.
7. Separately confirm `owned skill invoke`. A tool proposal still opens the canonical native **Exact page approval**. Review the exact session/URL/effect and approve once, or deny. Neither saved content nor revision enablement can approve it.
8. After approval, the actual host tool returns bounded inert page evidence to the same local model turn. Only the model's genuine final answer (or truthful terminal) is retained with your original request in the selected conversation. There is no automatic retry, fallback, second destination or page-to-permission promotion.
9. Close/cancel to stop. Cancellation joins actual reads, tool and model work before release; late work cannot publish an answer after admission retires. Inspect an unconfirmed retained request before any fresh attempt.

These routes share the existing native and exact typed/current-name activated controls. Publication confirmation and per-action approval retain their native/authentication/channel exceptions. Changed target/request/URL after preview, draft/revision, ownership, privacy or call state retires pending authority; repeated confirmation cannot replay a use ([native controller](../src/Kora/OwnedSkillInvocationController.cs), [whole-operation regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.OwnedToolSkills.cs)).

The owned reader checks only the selected package's complete members, exact identities and exact bytes, without opening another package or shared root. Source freshness is checked again across asynchronous approval, resolution/tool execution and final publication. Unknown required fields, extra/uninspected files, references, scripts, executable closure, arbitrary effects/tools, hooks, MCP, hosted transfer, model-selected destinations and general YAML remain excluded ([owned store](../src/Kora.Windows/Skills/WindowsOwnedDeclarativeSkillStore.cs), [action admission](../src/Kora.Application/Network/LocalWebPageInvocation.cs)).

Deterministic fake provider/transport tests prove implementation only. Native/provider/hardware/installed enablement and RC qualification remain unqualified; unavailable local composition fails visibly without network/provider fallback ([native regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.OwnedToolSkills.cs), [I/E/Q policy](../Design/Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

## Required literal guidance inputs

Choose **Required literal guidance inputs (native v3; no tools)** in the editor,
or `owned skill inputs required-literal`, before Validate and Save. Write
`${input:topic}` in guidance to declare a required literal field. For example,
`Compare ${input:topic} with the original task.` declares `topic`. Native v3
requires at least one such field; `owned skill inputs none` restores literal
guidance. WebPageGet and required-input formats cannot be combined.

The v3 manifest uses `kora-skill-format: 3`, `tools: none`, `references: none`
and the additional exact scalar `inputs: required-literal`. All other fields and
the two-file publication/reopen operation are unchanged. Formats 1 and 2,
including any `${input:...}` text, stay literal: existing saved bytes are never
reinterpreted.

Native v4 ordered observations use their separate workflow review and action
approvals, not required literal fields or input questions. This v3 operation
does not admit Markdown-reference or MCP formats by compatibility fallback,
and no format change carries earlier review, enablement or question authority.

On Use, the same private input controls used for owned prompts collect every
declared field. Enter a value natively, or use typed/current-name activated
voice `owned skill input topic: <literal>`. Values preserve whitespace and
Unicode without normalization. Names use the existing required-literal contract:
at most eight distinct names, each 1–64 lowercase ASCII letters, digits or
hyphens, beginning with a letter. Repeated occurrences share one field.
Every value is nonblank, at most 512 UTF-16 units / 2048 strict UTF-8 bytes.
Expanded guidance is at most 4096 UTF-16 units / 16384 UTF-8 bytes, including
every repeated value. Invalid Unicode, missing/extra bindings, unknown
placeholders, defaults, expressions and dynamic file bindings are rejected.
Substitution is single-pass: `${input:other}` inside a supplied value stays
literal and is never expanded again.

After selecting the exact reviewed owned source, an Active target and the unchanged original task, choose **Preview complete local invocation** (direct ID/version) or **Review exact invocation** (readable-name selection).
Missing required values open one host-owned private text question at a time; supplied nonblank fields are preserved ([collection owner](../src/Kora.Application/Skills/OwnedSkillInvocationWorkflow.InputQuestions.cs)).

Type into that exact question's answer control and Submit for an original typed/native request. For an original activated-voice request, choose **Answer by voice** or **Hear then answer** on that exact question.
**Save draft** keeps bounded text, including an empty or whitespace-only edit, in this private question only. It does not answer the field or advance collection; a separate nonblank Submit is required. Drafts retain the original source/channel, question identity and expiry, and disappear when collection is retired.
Voice requires the existing ongoing microphone consent, enabled listening, qualified local ASR and current device/privacy/call readiness; unavailable voice stays unavailable.
No ambient capture or automatic rearming is added ([native question owner](../src/Kora/NativeQuestionHost.SkillInputs.cs), [existing voice admission](../src/Kora.Application/ViewModels/MainViewModel.QuestionVoice.cs)).

Answers are data only: they cannot Save, Enable, choose source/target or approve Use. Each answer is bound to the exact original channel, control intent/session generation, reviewed source bytes and identities, declared field, question revision, expiry and current private ownership.
Wrong, foreign, changed or late answers refuse the collection without command/session fallback. Cancel/close/expiry or editing fields during questions discards partial collection; existing manual entry remains available through a fresh review.
Changing the original request or target during collection also retires the
questions and preview. An accepted field answer cannot survive a subsequent
source/version, session-generation or privacy change; pending reply work stays
owned until it joins, with no late binding or automatic retry.
See the [volatile question policy](../src/Kora.Application/Skills/OwnedSkillInputQuestions.cs) and [native orchestration](../src/Kora/OwnedSkillInvocationController.InputQuestions.cs).

The complete bindings and single-pass expansion then appear in the existing preview, with the original task/source/target. **Confirm exact invocation once** remains a separate native confirmation.
No provider, tool, skill enablement, source write or conversation content is produced by answering questions. Questions and partial answers are not archived; only content-free control/audit evidence is retained.
The final Use still returns the canonical local answer or its truthful unavailable terminal ([canonical consumer](../src/Kora.Application/Skills/OwnedSkillInvocationWorkflow.cs)).

Preview shows the exact original manifest and guidance, input bindings and
expanded guidance, alongside the unchanged original task, current policy,
original channel and exact destination conversation. It uses the same canonical
owned-skill workflow for direct ID/version and readable-name selection. Separate
confirmation still invokes only the admitted local tool-free model and retains
its genuine answer in the original selected conversation. Inputs are private
volatile state, not a Prompt artifact or new permission. Only the original task
and final answer/terminal are conversation content; field values are not
separately saved or included in diagnostics, audit or activity metadata.

Changing a value after preview retires confirmation and requires fresh source
review and enablement. Source edits/deletion, privacy withdrawal, channel,
provider or session changes and cancellation retain existing fail-closed checks
and actual model joining. Closing clears fields and preview. Parameterized
guidance cannot be silently used through incompatible shared/agent guidance
references; their existing explicit-format rejection policy is unchanged.

## Publication and recovery

Only the exact validated generation can be reviewed and confirmed. Editing any
metadata or guidance invalidates Validate and pending review. The original
authoring authority is conjoined with current host admission through publication;
a later native click does not replace it.

Under a bounded private lease the Windows store stages and flushes the complete
two files in a uniquely owned private directory, validates their exact bytes,
and publishes the whole version directory with a no-replace native rename
relative to its pinned ID parent. Both files and their identities are read back
before a saved result is reported. Existing IDs/versions are never overwritten.
Choose a fresh version/ID or cancel on collision.

An interrupted stage is not a saved package. A failure after directory
publication is explicitly **unconfirmed**, not a rollback. Do not retry Save or
delete the destination. List/Reopen that exact ID/version to inspect the actual
saved state. If original authority also expired, explicitly close/discard the
volatile draft and open a fresh editor before List/Reopen; this does not delete
any published package. Saving never registers the root as a shared source and never grants
tools, model access, invocation, enablement or execution authority.

Windows briefly refuses the publishing rename while another program, such as
security scanning, still has one of the new files open. Kora then repeats the
same no-replace rename a few times within about a third of a second, rechecking
your authority and the staged files before each attempt. If Windows still
refuses, nothing is saved and Save reports the failure; you can Save again.
A cancelled or expired save never makes another attempt. Leftover private
staging from such a failure is removed by a later save of the same skill ID,
only after Kora verifies it is its own unpublished staging.

The owning design contracts are [Skill storage](../Design/Skill_Storage.md),
[Skill authoring](../Design/Skill_Authoring.md) and
[Definition management](../Design/Definition_Management.md).
