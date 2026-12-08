# Instructions, skills, agents and MCP servers

Open **Tray > Kora Customizations** immediately below **Sessions**, type `show customizations`, or use the current
assistant-name prefix with activated voice, such as `Kora, show skills`.
The same native window serves all these routes.

## Answer an item decision by voice

When a decision is open, say the current assistant name followed by one displayed
button label, such as **Discard my changes**, **Rename**, **Continue** or
**Update from saved file**. Kora reads the item's name, the action and its
consequences without reading the draft, diff or private source path.
Generic "yes" and numbered answers do not choose a button. Spoken answers expire
after two minutes and stop working if the item, input, privacy or ownership changes.
The buttons remain available.

An unsaved-text or restore preview decision does not approve a write. Complete
the separate Save confirmation to write the reviewed file. A voice answer to that
final confirmation is recorded as a voice decision, even when the review began
with a click.

The authoring reviews also accept **Interpret editor intent**, **Send for local
authoring**, **Use proposed draft** or **Cancel**, only while that exact choice is
displayed. Activate voice separately for each answer. The summary describes the
action, not your recognized request, editor metadata, draft, explanation or
proposal. A voice answer to a click-started disclosure sends the local model
request as a voice-origin request. It does not approve any later decision.

**Choose a task:** [browse](#browse-by-type-and-source), [edit or add](#edit-or-add),
[disable or enable use](#disable-or-enable-kora-use), [delete one owned definition](#delete-one-owned-single-file-definition),
[run a built-in skill](#run-a-built-in-skill), edit [instructions and prompts](instruction-editor.md), or open the dedicated
[skill](owned-skill-authoring.md) or [agent](agent-profile-authoring.md) editor.

## Delete one owned single-file definition

1. In **Instructions**, **Prompts** or **Agents**, inspect one supported saved entry from the **Kora** group. The exact source path distinguishes it from personal originals and same-name entries.
2. Choose **⋯ > Delete**. Review the complete saved source, kind, exact path and consequences, then choose **Continue deletion**.
3. Separately choose **Delete exact owned file**. Only the unchanged reviewed file is deleted; its directory and unrelated definitions are not removed. There is no cascade, archive, grant deletion or automatic rollback.

The [shared deletion owner](../src/Kora.Application/Definitions/CustomizationManagementService.Deletion.cs) holds the exact source against future use before mutation and reloads the catalogue afterward. Old reviews cannot authorize restored or replacement bytes. Already admitted captured work is not physically cancelled; independent history, grants and audit retain their own lifetimes.

Unsaved editor text and its frozen baseline remain visible after deletion, even when that raw text is too large or invalid to save. Deletion reviews only the valid saved source. Save cannot silently recreate that missing baseline. To recover the draft, explicitly choose a distinct **New artifact ID**, then **▾ > Save as copy** beside **Save**, and complete the normal separate Save review. The deleted ID and its case aliases are refused before any discard/rebase review, including after a recovery copy. Copying retains the raw text, including before the recovery copy's separate Save; separate Save still requires strict UTF-8 text without NUL and at most 64 KiB including any BOM. Closing a dirty editor still requires Save/Discard/Cancel ([controller](../src/Kora/CustomizationWindowController.Deletion.cs)).

After inspecting the source, typed `delete selected owned definition` or its current-name activated-voice equivalent opens the same two reviews. The command itself never confirms deletion. For a voice-opened review, Kora speaks the kind, name, scope, location, file count, byte size and effect, never the file content. The complete source stays on screen.

After each summary, separately say the current assistant name followed by **Continue deletion**, then **Delete exact owned file** at the next review. **Cancel customization review** cancels the displayed stage. Generic “yes”, a missing or changed name, forbidden speech, or changed source, draft, privacy or ownership cannot confirm. The buttons remain available. No model is called ([exact routing](../src/Kora.Application/Definitions/CustomizationCommand.cs)).

The [native owner](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.Deletion.cs) revalidates the host-owned kind root, canonical filename, native file/directory identity, complete reviewed revision/bytes, ownership and current admission. Changed/missing/replaced files, aliases, links, withdrawn roots, unavailable catalogues and pending recovery fail closed. Reviews expire after two minutes; edits, selection attempts, privacy, ownership or control changes invalidate them.

If deletion committed but readback, audit, admission or presentation is unconfirmed, the result explicitly requires inspection, not retry or an assumption of rollback. A failed catalogue reload is disclosed separately from the completed deletion. Personal originals, bundled sources, skills/packages, MCP entries, directories and arbitrary paths are excluded ([deterministic regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.Deletion.cs)).

## Run a built-in skill

Choose **Skills**, then select a skill in the **Built-in** group. The editor pane
shows **Run** and **Run again in the last session**:

- **Run** shows what the skill will do and asks for your permission before it
  runs, in a new session.
- **Run again in the last session** runs it again in the session it last ran in.
  It's available after a run.

The built-in skills need PowerShell. If PowerShell isn't ready, the editor pane
says so; choose **Open Settings > Readiness** to set it up there. Typed or spoken
`open skill packages` opens the Skills type in Customizations.
## Definition roles

Instructions guide an answer; prompts are reusable requests; skills provide
reusable task guidance; agents add a role and limits. MCP servers describe
external tool connections. Reading or saving any of these never runs it.
Manual editing works without AI; model-generated proposals and recommendations
require an independently qualified local runtime, not merely an installed provider
([host admission](../src/Kora.Application/Dependencies/ModelTurnHost.cs)).

The dedicated [agent authoring operation](agent-profile-authoring.md#describe-and-review-a-new-tool-free-agent)
also supports reviewed description-to-v1-source proposals when an admitted local model is available.
It stages the complete source in the existing agent editor, then requires separate native create-only Save.
It does not invoke or enable an agent; unavailable local readiness has no fallback
([operation owner](../src/Kora/AgentProfileEditorController.Proposal.cs)).

## Browse by type and source

Categories appear in this order: **Instructions**, **Skills**, **Agents**,
**MCP Servers**, then **Prompts**. Instructions is selected when the window first
opens; an explicit artifact-type command selects its requested category.
Each type has three source groups:

- **Built-in**: bundled binary resources. Inspect their complete files; originals
  are read-only. Current bundled skills require protected executable implementations
  and cannot be faithfully copied into the supported declarative adaptation subset
  ([manifest contract](../src/Kora.Core/Skills/SkillPackageManifest.cs)).
- **Kora**: definitions beneath Kora's roaming-profile data directory.
- **User**: supported Copilot skill folders and VS Code/VS Code Insiders user
  profile sources. The source path distinguishes identical names and profiles.

Each item has a switch on the right; see [disable or enable Kora use](#disable-or-enable-kora-use).
An item that can't be used shows the reason instead of a switch. Select the item
itself to inspect it in the editor.

Below the list, **Locations** shows the folders (or, for **MCP Servers**, the
configuration files) Kora searches for the selected type. Choose **Add directory**
to pick a folder in the standard Windows folder picker, or **Add file** to pick an
MCP configuration `.json` file. Point at a row to show its icons: the pencil picks a
different folder or file to replace it, and remove stops Kora looking there without
deleting files. Paths are never typed, so only existing locations can be chosen;
cancelling the picker changes nothing, and choosing a location that's already
listed is reported without changing the list. Changing a location lists the items
again ([locations view](../src/Kora/ContentLocationsView.axaml),
[picker](../src/Kora/ContentLocationPicker.cs)).

Kora also searches up to three folders deep inside each location, skipping `.git`
and `node_modules`. A skill's folder ends the search on that branch, because its
sub-folders hold the skill's own files. A folder link (symbolic link or junction)
is followed to the real folder it points to, and items found there show that real
path. Kora follows a link only when the real folder is on a local fixed drive,
outside Windows and program folders, and owned by you, Administrators or SYSTEM;
any other link is listed with the reason Kora didn't follow it
([folder rules](../src/Kora.Windows/ArtifactDiscovery/DefinitionFolders.cs)).
A file Kora can't read the format of, such as a skill whose frontmatter uses
multi-line values, isn't used; the other items still work.

Use **Filter artifacts** to narrow the selected category as you type. Matching is
case-insensitive across names, source paths and source groups, and typing
**Disabled** finds items that are switched off; surrounding whitespace is ignored. The count shows matching
and total artifacts for that category. **Clear** restores its full list, and the
filter stays in place when you switch categories without discarding editor text
([native filter](../src/Kora/CustomizationWindow.cs)).

Filtering uses already-listed metadata, not artifact bodies or MCP tool schemas;
it never reads a definition, connects to a server or invokes a tool
([filter regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.Filter.cs)).

In **MCP Servers**, the same input additionally filters built-in Kora tools and external capabilities from an explicitly admitted discovery snapshot.
**All capabilities / Tools / Resources / Prompts** narrows those rows; the count shows matching/total artifacts and capabilities separately. **Clear** restores the current category without discarding editor text or selected items ([shared catalogue](../src/Kora/CustomizationWindow.Tools.cs)).

Capability matching uses names, exact item identities and displayed source/group labels, not schemas or content. Without an admitted capability snapshot, ordinary artifact filtering/counts remain unchanged.
A hidden selected row is not silently replaced; private closure removes the snapshot and blocks late repopulation ([consumer regression](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.Tools.cs)).

Select one capability and **Review selected server capabilities** to review server/category/item consideration choices. A category's **Enable all / Disable all** applies to every item, including filter-hidden rows, and sets the default for new entries.
Saving requires separate confirmation; filtering never saves or supplies permission ([capability management](mcp-transport.md#choose-which-capabilities-kora-may-consider)).

Built-in groups can
be empty for a type. Selecting an artifact reads its complete bounded file set as
plain source; it does not execute scripts, invoke agents or connect MCP servers.
Binary, oversized, unsafe-path or unsupported packages report an error rather
than silently omitting components.

Selecting a Kora MCP entry first asks consent to show that exact entry in private HTTPS fields. Say the current assistant name followed by **Show selected HTTPS entry** to consent, or use the native button ([source-read workflow](../src/Kora/CustomizationWindowController.Mcp.cs)).
Only HTTPS endpoint entry stays native. After filling the fields, voice can complete the separate Save reviews; see [MCP setup](#set-up-one-kora-https-mcp-server) for the exact phrases and disabled/excluded result.
User/profile and additional MCP files remain metadata-only here.
Unsupported or sensitive selected-entry fields are not shown or silently removed ([source-read workflow](../src/Kora/CustomizationWindowController.Mcp.cs)).

## Create a Kora skill adaptation

1. Select **Skills > User** and one exact supported personal-profile skill. Confirm **Read exact shared skill** to inspect its complete bounded source locally. Cancel reads no source. This consent lasts only for this inspection/adaptation lifetime; it authorizes neither source writes nor model disclosure.
2. Enter a different canonical lowercase **New artifact ID**, then choose **Create Kora adaptation**. For Skills, **▾ > Save as copy** uses this same operation. The host chooses the Kora-owned destination; this is only an in-memory draft.
3. Optionally edit the draft's plain guidance, description or version. Keep its exact destination name and fixed attribution. Original author credits in the guidance remain intact.
4. Choose **Save**. Review the COMPLETE original source, COMPLETE proposed source, attribution and exact destination. Continue to the separate confirmation, then choose **Save new skill**. The new skill is switched on.
5. The host creates the new single file without overwriting an existing destination, reads it back and reopens that exact revision with its switch on. It inherits no tools, grants, source-read consent or execution authority. Re-select the Kora entry later to inspect it again. Saving does not run it.

These are the [native lifecycle](../src/Kora/CustomizationWindowController.SkillAdaptation.cs) and [existing publication owner](../src/Kora.Application/Definitions/CustomizationManagementService.SkillAdaptation.cs), not import or description-based generation. No model is needed or called during inspection, copying or saving.

The existing writer holds the inspected source file against writes/replacement during staging and creation, and rechecks its complete package inventory immediately before the atomic create-no-overwrite rename ([boundary regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/WindowsCustomizationStoreTests.SkillAdaptation.cs)).

The supported source is exactly one strict UTF-8 `SKILL.md` with the existing v1 scalar `name`, three-part `version`, `description` and plain inert guidance. Source folder and declared name must match. Required tools/references, scripts, companions, unknown metadata (including unsupported attribution fields), active markup and unsupported code fences are refused, never omitted to make the copy appear compatible ([validation](../src/Kora.Core/Customizations/DeclarativeSkillAdaptation.cs)).

The complete review expires after two minutes. Source/access, reload, draft, destination, input, privacy, ownership or call changes invalidate it; re-inspect and review instead of silently adopting newer source bytes. Cancellation claims no saved result. If publication/readback is uncertain, do not retry Save: inspect the exact destination and its recovery state first. Original files are never changed by this operation ([regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.SkillAdaptation.cs)).

After inspecting the source, typed `create kora adaptation <new-id>` and `save skill adaptation`, or their current-name activated-voice equivalents, open the same reviews. Commands never confirm publication themselves ([command parser](../src/Kora.Application/Definitions/CustomizationCommand.cs)).

For voice-opened publication, Kora speaks a content-free summary at each stage while the full source stays on screen. Separately say the current assistant name followed by **Continue to separate save confirmation**, then **Save new skill** at the next review. **Cancel customization review** cancels. The buttons and currentness checks are unchanged.

For a Kora-owned instruction or prompt, `Kora, instructions save` or `Kora, prompts save` opens the complete Save review and speaks its kind, name, scope, location, size and effect. Separately say the current name followed by **Save** to save the unchanged draft. Saving does not run it and leaves its switch unchanged. File contents are never spoken. Voice writes retain their voice audit origin, including when the review is completed with a button.

## Discover which selected customizations may help

Type `discover customizations <your question>` or use the current assistant-name activated-voice prefix. With no question, enter it in the private native window. This is a separate metadata-only operation, not the complete-file editing or authoring route below ([original routes](../src/Kora.Application/ViewModels/MainViewModel.CustomizationDiscovery.cs), [native window](../src/Kora/CustomizationDiscoveryWindow.cs)).

1. **Refresh supported source choices** lists the supported Kora roaming and User profile skill, agent and instruction choices without reading definition bodies or MCP configuration. Nothing is selected automatically. Private source-path labels distinguish choices but are never shared with the model.
2. Deliberately select one to six exact entries across the kinds and one existing Active conversation. Enter or review your original question. No conversation is created, resumed or inferred.
3. **Read selected primary metadata and preview exact shared fields** reads only those primary definitions, not skill-package components. Review the original question and the complete bounded metadata reply: opaque per-snapshot `ref`, `kind`, readable `name`, bounded `description`, safe `sourceCategory`, `compatible`, `enabled` and `availability`.
4. **Share only this reviewed metadata for ONE local answer** submits the unchanged question through the canonical conversation route. The local model can call only `customizations.list` and `customizations.get` over the frozen selection, then produce a genuine recommendation. The original question and genuine answer or truthful terminal outcome are retained in the selected conversation; host-added scope text records how many reviewed entries were actually served.

These steps share one [reviewed snapshot owner](../src/Kora.Application/Tools/CustomizationDiscoverySnapshot.cs), [read-only native metadata projection](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.Metadata.cs) and [canonical retained submission](../src/Kora.Application/Hosting/SessionConversationService.CustomizationDiscovery.cs). Choosing sources or reviewing metadata never enables a definition, loads instructions, grants authority, registers effects or invokes a recommendation.

While the discovery window is open, use the current assistant name followed by
`discovery refresh sources`, `discovery choose <number>[,<number>...]` (one to six
distinct displayed source numbers), `discovery skill mode`, `discovery agent mode`,
`discovery targets`, `discovery next targets`, `discovery target <number>`, or
`discovery review`. Nothing is guessed or selected automatically. The spoken review
states the metadata-sharing scope and retention, never the question, metadata bodies
or answer. Separately say `discovery confirm` to authorize that one local answer.
An automatic reply, when enabled, accepts that exact phrase or `discovery close`;
generic yes is not confirmation. Native controls remain available.

For a selected skill, `discovery read skill` uses the existing exact-label spoken
source-read consent below. Then use `discovery enable skill` and
`discovery review invocation`. After its content-free readback, separately say
`discovery confirm invocation` to run one local zero-tool turn and retain the
answer or terminal in the original conversation. `discovery close` cancels and
joins owned work. Every admitted capture addressed to the current window renews
its two-minute idle authority; other capture loss, expiry, privacy, call or owner
changes retire it. This does not extend the original metadata/skill selection's
separate two-minute expiry. Forbidden speech or unavailable consent refuses the
spoken route; voice steps retain their activated-voice channel.

`compatible` means supported metadata parsing, **not executable compatibility**. `enabled` reflects current admitted catalogue/use control for the exact observed digest; a missing, held, disabled or unmatched candidate is not reported as enabled. `availability: NotObserved` explicitly means executable readiness was not established ([projection](../src/Kora.Application/Tools/CustomizationDiscoveryService.cs)).

The snapshot expires after two minutes and is single-use. Input, selection, session, privacy, ownership, source or use-control changes require a fresh choice/review. Invalid, missing, changed, interrupted or revoked sources report failure rather than an empty/current or last-good catalogue. Cancel/close retires disclosure immediately; model work remains owned until actual termination, and late answers cannot publish ([freshness owner](../src/Kora.Application/Tools/CustomizationDiscoverySnapshot.cs), [retention lifecycle](../src/Kora.Application/Hosting/SessionConversationService.Execution.cs)).

The limits are six selected entries, 128 UTF-8 bytes per readable name, 256 UTF-8 bytes per description, 1,024-byte complete callback input, 4,096-byte complete callback reply and 8,192 cumulative reply bytes. Paging stays inside the selected snapshot; `get` accepts only its opaque refs. Unknown fields, queries, paths, forged refs and invalid pages are rejected; oversized fields/results are not truncated ([wire contract](../src/Kora.Core/Tools/CustomizationDiscoveryTools.cs), [input policy](../src/Kora.Core/Tools/CapabilityInputPolicy.cs)).

The operation is **LocalOnly** and requires the existing qualified local model profile; unavailable readiness remains unavailable, without a service fallback. Ordinary turns do not automatically share this metadata. Built-in definitions, additional registered roots outside the supported chooser, prompts, MCP configuration/accounts, source bodies, scripts/hooks, commands/environment, unsaved buffers, history/memory, automatic instruction loading and hosted disclosure are excluded ([model policy](../src/Kora.Application/Hosting/SessionConversationService.CustomizationDiscovery.cs)).

### Complete a task with one model-selected registered skill

Use the same `discover customizations <original task>` typed or current-name activated-voice route.
Select only one to six explicitly registered, included single-file skill sources, choose one existing Active conversation,
and select **Select one registered single-file zero-tool skill for this unchanged task (not use consent)**.
Do not also select agent recommendation ([native owner](../src/Kora/CustomizationDiscoveryController.cs)).

For this registered-skill selection, **Hear selected skill metadata read scope and answer consent by voice** is the alternative to the native metadata-read control. It names the exact selected sources and reads back the metadata/source-identity scope before any selected-source read. Answer with the complete offered label; cancellation or changed selection authorizes no read. It does not consent to sharing metadata, complete guidance, enablement or invocation ([controller](../src/Kora/CustomizationDiscoveryController.cs), [exact-label answers](../src/Kora.Core/Interaction/QuestionVoiceAnswer.cs)).

1. **Read selected primary metadata and preview exact shared fields** separately consents to native metadata and file-identity inspection. Review the unchanged original task, exact target and bounded metadata subset. No skill guidance enters the selector.
2. **Share only this reviewed metadata for ONE local answer** authorizes the local selection phase only. The model may return one strict opaque `skillRef` actually served from that subset. Its retained proposal is not a skill-produced answer, enablement or use consent.
3. After the selector has terminated and joined, choose **Authorize exact selected skill source read and revision review**. Review the complete inert guidance, unchanged task, original channel, exact original Active target, LocalOnly destination and budgets. Unsupported tool/input/reference/script profiles are refused, never downgraded.
   Alternatively, **Hear exact selected skill read scope and answer consent by voice** reads back the selected source label and exact single-file scope. Say the complete **Read skill source \<label\>** or **Cancel reading skill source \<label\>** answer. Generic yes, numbers and added commands are refused; no source content is spoken. The accepted answer's actual channel authorizes only this inspection, not enablement or invocation ([consent owner](../src/Kora/QuestionWindowController.SkillReadConsent.cs), [exact read owner](../src/Kora.Application/Skills/SharedSkillInvocationWorkflow.cs)).
4. Separately choose **Enable only this reviewed skill revision once**, then **Review frozen original task invocation**.
5. Separately choose **Confirm exact selected skill for the unchanged original task**. The existing shared-skill executor runs one local zero-tool turn and retains its actual answer or truthful terminal in that original conversation. Inspect the result in this window or Sessions ([selection](../src/Kora.Application/Tools/CustomizationDiscoverySnapshot.cs), [shared executor](../src/Kora.Application/Skills/SharedSkillInvocationWorkflow.cs)).

Changing the task, selected subset or target retires the selection and every later review. The two-minute original selection expiry is not renewed by reading or enabling.
Registration, native file/package identity, exact bytes, inclusion, original channel, privacy, ownership and target generation are revalidated across use and terminal retention.
Cancel/close retires authority immediately and joins owned work; late selector or executor output cannot become success.
No automatic catalogue, task rewrite, model path/command/grant, hosted disclosure or unrelated composer update is added
([source binding](../src/Kora.Windows/Skills/WindowsProfileSkillReader.Selection.cs), [proposal fence](../src/Kora.Application/Skills/ProposedSharedSkillUse.cs)).

### Review and run one model-recommended local agent

Before reviewing metadata, select **Ask for one agent recommendation (never invocation consent)**.
The same bounded local metadata request may recommend exactly one enabled registered
Agent from the entries actually returned to it. A recommendation runs nothing and
is labelled as a proposal, not an answer from that agent.
Eligible User agents from VS Code, VS Code Insiders and configured agent roots
use the same exact file-and-bytes binding as Kora agents. Different catalogue
category labels do not make the same reviewed source unavailable.

1. Select **Review customization recommendation**. This opens the existing private agent review in the exact original conversation. The strict whole-answer opaque `agentRef` is only an inert hint into the current registered catalogue; rendered prose, paths and claimed approvals are not accepted ([proposal resolution](../src/Kora.Application/Tools/CustomizationDiscoverySnapshot.cs)).
2. Deliberately choose one **current source-qualified Agent**. Nothing is selected automatically, including when names collide. Readable name, actual host-owned source binding and current use state are shown; executable availability is not inferred. A missing, changed, disabled or unbound source refuses without latest/by-name fallback ([source resolver](../src/Kora.Application/Agents/NamedAgentResolver.cs)).
3. Enter a **NEW original task** in the empty request field. The metadata question is shown separately as historical context, never copied into invocation input. Native entry is a new local-UI request even when discovery began by voice; exact `agent request <new task>` preserves that new request's actual typed/activated channel. Existing protected-call exceptions remain unchanged ([native owner](../src/Kora/AgentRunController.ModelProposal.cs)).
4. Select **Read source and review exact invocation**. Only this separate source-read consent reads the chosen profile. Review the complete inert
   profile, source, fresh unchanged task, conversation, local destination, tools and
   cumulative budgets. Only local v1 instruction-only profiles with `tools: none`
   and `references: none` are eligible for this route.
5. Separately confirm that exact invocation. The existing bounded agent workflow
   runs once and retains its genuine answer or truthful terminal in the original
   conversation. The native agent review displays that actual result. Stop/close
   joins owned execution; cancellation-ignoring work cannot publish a late answer.

The recommendation expires with its two-minute metadata review. Source, use control,
catalogue, session, privacy, ownership or call changes retire it; task/source-choice edits retire any in-flight read or invocation review. A new complete review is required before confirmation.
Neither a retained recommendation nor profile guidance grants authority.
The parent recommendation has finished before the agent review opens: no fabricated
tool reply or parent continuation is sent, and no private profile or child answer
is transmitted to a hosted model. Hosted parents, tools, referenced profiles,
automatic invocation, nested agent chains and provider fallback remain unavailable. Arbitrary ordinary or retained prose answers do not gain review buttons or executable meaning. No extra model tool, source activation, grant, source writer, context/egress consent or retained authorization token is introduced ([canonical bounded consumer](../src/Kora.Application/Agents/BoundedAgentWorkflow.cs)).

## Edit or add

Use `show me example instruction` or `edit example skill`, or select an exact
source in the window. Ambiguous names require native source selection.

Choose a new lowercase ID and **Kora** or **User** destination, then **Add**.
`add an instruction named example` prepares that same new draft. An unnamed
`add a skill` opens the creation controls; choose its ID before adding.
For Instructions, **Add** supports Kora destinations only; User originals use the separately reviewed registration below ([destination policy](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.cs)).

### Edit one registered personal instruction original

Select one exact **User / Instructions** row, then **Review original registration**. Before source content is read, the native review discloses the exact personal file, bounded reading and supported editing scope. Registration lasts only for this Customizations window, not across restarts; previous read-only registrations are not edit consent ([registration workflow](../src/Kora/CustomizationWindowController.InstructionOriginal.cs)).

Only an existing canonical lowercase `*.instructions.md` in a personal Code or Code - Insiders User prompts/profile-prompts location is supported. This increment admits strict UTF-8 native `kora-format: 1`, at most 65,536 file bytes including a retained BOM, and the existing bounded scalar header. Unsupported metadata, scope/globs, hooks, other formats and unsafe/nonlocal targets are refused, never silently rewritten ([native binding](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.InstructionOriginal.cs), [format](../src/Kora.Core/ArtifactInvocation/ArtifactFileDocument.ProfileCopy.cs)).

After registering, edit the complete exact source in the existing editor. **Save** separately displays the source-qualified shared original and complete original/proposed source, including BOM/byte metadata. **Save disabled** confirms that precise mutation, not a fork: other applications and external sync use the same original ([save owner](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.InstructionOriginal.cs)).

With that exact **User / Instructions** source selected, say **Kora, register this instruction original**, using your current assistant name. Kora reads only that pending file within the same byte and header limits, then asks the admitted local model for a short overview. It does not read the instruction aloud ([bounded overview read](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.InstructionOriginal.cs)).

The spoken review includes the overview, filename and folder, and explains that other applications and external sync share the file. Say **Kora, Register and enable exact original** to register it and turn it on with one confirmation. If the local model cannot provide an overview in its own words, nothing is registered; use the native review or choose an available local model in Settings ([voice registration](../src/Kora/CustomizationWindowController.InstructionOriginal.cs)).

Say **Kora, save this instruction original** or **Kora, withdraw this instruction registration** for a separate overview and readback. Reply **Kora, Save** or **Kora, Withdraw and clear**, respectively, or **Kora, Cancel customization review**. Save changes the shared original and keeps its switch unchanged; withdrawal clears this window's draft without deleting files ([save review](../src/Kora/CustomizationWindowController.SpokenReviews.cs), [withdrawal](../src/Kora/CustomizationWindowController.InstructionOriginal.cs)).

Each spoken decision needs its completed readback, exact current source and current assistant name. Generic yes, changed content, expired reviews, forbidden speech, privacy, owner or call changes cannot authorize it. Native registration and save buttons retain their existing reviews ([reply admission](../src/Kora.Application/ViewModels/MainViewModel.CustomizationHostedVoice.cs), [original capture](../src/Kora.Application/ViewModels/MainViewModel.Customizations.cs)).

BOM, proposed line endings, supported metadata/attribution, owner/group/DACL, ordinary file attributes and creation time are preserved. Named streams or unsupported native attributes are refused rather than dropped. Changed bytes stay off until the item's switch is turned on again ([native preservation](../src/Kora.Windows/ArtifactDiscovery/WindowsOwnedDefinitionFileAccess.InstructionOriginal.cs), [use review](../src/Kora.Application/Definitions/CustomizationManagementService.cs)).

Conflicts retain the previous base and dirty draft. **Compare external** offers **Keep draft**, **Rebase complete draft**, **Discard and reload**, and **Cancel**. Rebase adopts only the exact reviewed external base, keeping the complete draft unchanged without merging or saving it. Another external change requires another comparison; replacement of the native original requires renewed registration first ([conflict workflow](../src/Kora/CustomizationWindowController.InstructionOriginal.cs)).

Single-file publication uses the existing optimistic conflict policy, not content compare-and-swap. Native identity and exact bytes are compared after staging immediately before atomic replacement relative to the pinned directory. A same-name replacement can still race that last comparison. Uncertain publication remains held and requires explicit registration/inspection; there is no rollback claim or automatic retry ([policy](../Design/Definition_Management.md#editing-ownership-and-confirmation), [writer](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.InstructionOriginal.cs)).

**Withdraw original registration** clears this window's source/draft and revokes pending access/writes without deleting originals or independent Kora copies. Close/privacy/ownership retirement also retires the registration. For a compatible original you do not want to edit in place, [**▾ > Save as copy**](instruction-editor.md#create-a-disabled-kora-copy-of-a-personal-instruction) makes an independent Kora copy; unsupported content is not automatically adapted ([retirement](../src/Kora/CustomizationWindowController.cs)).

This bounded original editor adds no agent/skill/prompt/package writer, filesystem tool, model-selected path, external editor launch, inherited grant or runtime qualification. Typed commands and activated voice reach the same exact-source operations ([entry routes](../src/Kora/CustomizationWindowController.cs), [authority boundary](../Design/Security_Data_Flows.md#application-integrity-and-no-self-modification)).

### Complete draft review

Edit the source directly. Skills can also **Add file**, **Rename file**, and
**Remove file**, including bounded relative components such as
`references\notes.md`. The primary file cannot be removed or renamed.
Standalone instructions, agents, prompts and selected MCP entries have one
editable source. MCP edits preserve unrelated entries and configuration bytes.
Component filenames support case-only renames. A file cannot also be another
component's directory; conflicting file sets are rejected before publication.

**Save** shows the complete original/proposed file sets and exact
destination. Confirmation writes and reads back the files. The item keeps its
switch: one that was on stays on, and the saved content becomes its known version.
An MCP server stays off until you include it again. Saving never grants
permissions, starts a process, authenticates or makes a connection.

User edits change the originals used by other applications. Multi-file writes
are **recoverable, not atomic**: VS Code or Copilot can observe intermediate
files. Interrupted writes retain a private local recovery transaction. Use
**Review recovery**, inspect original/current/proposed complete sets, then
separately confirm the exact staged save. Unexpected external edits block
recovery; they are not overwritten. Keep the recovery record until the conflict
is reconciled. Recovery drafts cannot be independently edited or retargeted.

Changed sources require Reload and renewed review. Dirty navigation or closing
offers **Save / Discard / Cancel**. Privacy/ownership withdrawal closes private
presentation and suppresses late results, without autosaving draft text.

## Discuss or generate a proposal

### Author one reusable prompt request

In **Customizations > Prompts**, choose **Kora**, enter a new ID and select **Add**, or reopen one existing Kora prompt. New prompt templates use native v2; generation never upgrades existing metadata or edits profile originals ([template](../src/Kora.Core/Customizations/CustomizationLayout.cs), [validation](../src/Kora.Application/Definitions/PromptTemplateAuthoring.cs)).

Save checks the exact source again after staging, immediately before publication. An edit or replacement during staging keeps your draft and withholds the write. If an attempt requires recovery, inspect the exact source and **Review recovery** before another Save; cancellation is not a promise of rollback. The final comparison remains optimistic, not a lock against concurrent content edits.

1. Describe the repeatable **request**, not a skill workflow or system instruction, in the request field. Enter the required literal names in the separate host-owned field, for example `topic,audience`, in their intended first-use order. Empty means no inputs; otherwise declare at most eight distinct native names without spaces, defaults or expressions.
2. Select **Ask Kora (review local disclosure)**. Review the exact description, complete current source, destination and declared literals. Only **Send for local authoring** authorizes this local, tool-free model disclosure. Choose that button or say the current assistant name followed by **Send for local authoring**. The existing typed or activated-voice refinement route reaches the same draft and separate reviews.
3. Inspect **Review proposed draft**: the exact complete template/source and required literals. Model output may replace only the request body; metadata, format, attribution, filename and BOM stay host-owned. Missing, additional, malformed or oversized literals/proposals are rejected without stripping or truncation.
4. Choose **Use proposed draft**, or say the current assistant name followed by **Use proposed draft**. This changes memory only. Separately select **Save**, inspect the complete original/proposed source and destination, then **Save disabled**. Cancellation retains the draft; changed sources and occupied new destinations require explicit recovery, not an automatic overwrite.
5. A saved prompt keeps its switch; while it's on, Kora uses it when you ask. Select `/prompt <id>`, enter every required literal, inspect **Preview complete expanded USER REQUEST**, and separately review/confirm submission to one explicitly chosen Active session ([existing use operation](instruction-editor.md#prepare-required-native-prompt-inputs)).

The [host validator](../src/Kora.Application/Definitions/PromptTemplateAuthoring.cs) uses the existing native parser: names start with a lowercase ASCII letter and contain only lowercase letters, digits or hyphens, at most 64 characters. Each value is nonblank and bounded to 512 UTF-16 units / 2,048 UTF-8 bytes; the expanded request is bounded to 4,096 / 16,384. Substitution visits original markers once: marker-looking input stays literal. No reads, secrets, defaults, expressions, recursive expansion, tools, automatic activation or submission are added.

**Cancel prompt authoring**, edits to the description/declaration/draft, changed input/source/catalogue/provider, privacy/channel/call/ownership loss, close or the two-minute proposal lifetime retire pending work. Late output cannot replace the draft; cancellation retains model ownership until actual termination. Unknown capabilities and unavailable local models report refusal without hosted fallback. Production model qualification remains unavailable; deterministic implementation tests do not enable a provider ([lifecycle](../src/Kora/CustomizationWindowController.cs), [complete-operation regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.PromptAuthoring.cs)).

This also applies while the final source check is pending after the model has finished. The host checks cancellation, the proposal lifetime, private input and the exact authoring session again before returning the proposal. A source check completing late cannot restore a retired review; start a fresh reviewed request.

### Refine other definitions

Enter a request in **Describe or discuss a change with Kora**, then choose
**Ask Kora (review local disclosure)**. The typed or activated-voice equivalent is
`refine this artifact <your request>`. Typed input uses the current editable
draft; voice binds the foreground draft at activation, not whichever editor is
open when recognition finishes.

First review the exact request and complete draft that would go to the admitted
local model. This is a separate explicit authoring disclosure even when runtime
use is disabled. No tools or hosted-provider fallback are allowed. If local-model
admission is unavailable or rejected, the operation reports that outcome and
keeps the draft.

Choose **Send for local authoring**, or activate voice and say the current
assistant name followed by that exact label. At the proposal review, separately
choose or say **Use proposed draft** in the same way. **Cancel** cancels only the
current review; generic "yes" does not confirm it.

Review the explanation and complete proposed files. **Use proposed draft** only
changes the in-memory draft; **Save** and runtime enablement remain
separate. Editing the draft/request while a review or generation is pending
retires that proposal. There is no automatic generation, save, execution or
editor-body dictation binding.

### Speak naturally to the foreground editor

With one editable artifact foreground, hold **Hold to speak** in that editor,
say your request, and release. You can also focus the button and hold
Space or Enter. The control uses Kora's shared push-to-talk consent, microphone,
privacy and ownership checks; it does not enable ambient listening.
For example, say
**make this instruction more concise** or **explain this skill's error handling**.
The editor displays **Voice context** with the type, source and name. An editor
open in the background does not claim general speech.

First, **Review editor voice routing disclosure** shows the exact recognized
request and minimal editor metadata for local, tool-free intent interpretation.
No artifact files or session conversations are supplied at this stage.
Choose **Interpret editor intent**, or activate voice again and say the current
assistant name followed by **Interpret editor intent**. This one answer belongs
only to the displayed routing decision and expires with it. An unrelated capture,
changed item, privacy, ownership or call policy cannot renew the original request.
An uncertain or unrelated request opens **Choose voice target**: explicitly
choose refinement/discussion of this artifact, or **Cancel**. For another
artifact, a session or a New request, cancel and use its explicit route; Kora
never forwards a rejected editor utterance automatically.

You can answer this exact clarification with its buttons, or select **Answer by
voice** and say **Refine this artifact**, **Discuss this artifact**, or
**Cancel** (the displayed option number also works). This is one bounded local
reply, not another general command; an unmatched reply cancels without forwarding
it. The question expires after 75 seconds and never extends the original
request's deadline. Capture must close completely before the original operation
continues. If voice is unavailable, use the native choices.

After routing, the request appears in **Describe or discuss a change with Kora**.
The separate complete-draft disclosure shows the captured component and
resolved edit/discussion mode as well as every supplied file. That same scope
reaches authoring without rewriting your request, so **this file** keeps its
component and choosing discussion remains discussion even for edit-worded
speech. The proposed-draft review above still applies. Discussion cannot change files.
The spoken clarification is not approval of disclosure, a proposal, Save or
enablement: those separate native reviews remain required. "Yes" or "save" is
not an answer to this clarification.

Focus/presentation, component/source, request/draft or host/privacy/call changes
retire the original target. Returning to it does not revive old speech or late
model output. A stale, cancelled, unavailable or failed editor operation never
answers another question or starts a session. Existing dedicated question
replies and literal dictation keep their own exclusive input ownership.
Explicit supported local/session commands keep their ordinary routes.

This uses the selected admitted speech and local-model capabilities; it does not
enable ambient wake, qualify a provider, add hosted fallback or dictate into the
source body. If capture or inference is unavailable, use native text. Built-ins
require an explicitly chosen Kora copy before authoring; pending recovery must
be reconciled first.

## Set up one Kora HTTPS MCP server

In **Customizations > MCP Servers**, choose **Kora**, enter a new lowercase ID and select **Add**.
Alternatively type `add an MCP server named example`, or use the current assistant-name activated prefix.
To edit an existing entry, select its exact Kora source or use `edit example MCP server`; an exact source-qualified ID is also accepted.
Ambiguous names require native source selection ([shared routing](../src/Kora/CustomizationWindowController.cs)).

1. For an existing entry, separately consent to **Show selected HTTPS entry**. This discloses only the selected supported entry into the private native editor, never to a model.
2. Enter the exact non-loopback HTTPS endpoint without user-info, whitespace, query or fragment (maximum 2,048 characters).
   Private IP literals are rejected, but Save does not resolve DNS or qualify connectivity.
   Optionally select **Include explicit type: http**. There are no command, environment, header, credential, account or authentication controls.
3. Select **Save**. Review the destination, exact entry name/identity, complete original and proposed entry, replacement diff and independent exclusion. **Continue to separate Save confirmation** is not Save consent.
4. Separately select **Save disabled and excluded**. Only verified atomic publication and exact readback report success.
   The entry is catalogued but disabled and independently excluded; no connection, discovery, account, tool or model operation occurs
   ([native operation](../src/Kora/CustomizationWindowController.Mcp.cs), [audited save](../src/Kora.Application/Definitions/CustomizationManagementService.cs)).

The host chooses only its roaming `Mcp\mcp.json`, never a supplied path. A missing managed file is created with a `servers` object.
Existing `servers` or `mcpServers` JSON/JSONC is writable only with that sole root property;
compatible BOM/comments/format and unrelated entry bytes remain unchanged.
The selected entry must contain only `url` and optional `"type":"http"`.
Other root fields or unsupported/sensitive selected fields report an error without disclosure, truncation or downgrade.
Personal-profile/additional files and importing/copying servers are not supported
([bounded parser](../src/Kora.Core/Customizations/McpDefinitionDocument.cs), [scoped writer](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.Mcp.cs)).

**Cancel** before final confirmation writes neither configuration nor use-control preferences.
Changed source, occupied destination, missing/replaced parent, path alias or unsafe file identity requires fresh inspection/review.
Comparison is optimistic, not content compare-and-swap; another application's last-instant same-name change can race atomic replacement.
An unconfirmed write stays excluded: inspect the actual current entry, retain/compare the draft and start a fresh review.
Kora does not claim rollback or automatically retry ([publication checks](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.Mcp.cs)).

Save does not reinclude a removed customization root. Separate existing current-source inclusion, discovery and use reviews are still required;
disabling/re-enabling cannot revive an earlier review or grant.
Authentication, delegated-account and connector qualification remain unavailable.
After filling the native fields, say **Kora, save this MCP server** (using the current assistant name). Kora speaks only the entry name and endpoint host, with the disabled/excluded effect and no connection, account or tool approval. Say **Kora, Continue to separate Save confirmation**, then after the second readback **Kora, Save disabled and excluded**.
Each stage needs its exact separate reply; generic "yes" does not save. **Kora, Cancel customization review** cancels. Changed fields/source, privacy, owner or call state retire the review; forbidden speech refuses spoken confirmation. Native buttons remain available ([spoken review](../src/Kora/CustomizationWindowController.SpokenReviews.cs), [MCP stages](../src/Kora/CustomizationWindowController.Mcp.cs)).

**Ask Kora**, foreground model-interpreted refinement and endpoint disclosure to a model are unavailable for this native-field editor
([authoring boundary](../src/Kora.Application/Definitions/CustomizationAuthoringService.cs),
[MCP qualification](../Design/Commands_Tools_And_Skills.md#first-https-read-only-execution-profile)).

## Disable or enable Kora use

When an item's switch is on, Kora uses it whenever you ask for it, by name,
from the list or by voice. This includes Kora's own instructions and prompts; there
is no separate review before using them. Asking is your permission for that use. Turn the switch
off to stop Kora using it, including a built-in. The choice persists in
device-local Kora preferences across restarts without changing definition
content or another application's settings. Actions an item takes that need
their own approval, such as MCP tool calls, web pages or scripts, still ask.

If an item's file changes outside Kora after you turned it on or saved it in
Kora, the list shows **Changed outside Kora** under its name. The item is still
used when you ask for it; inspect it to see what changed. Turning it off and on,
or saving it in Kora, makes the current content its known version.

Disabled artifacts remain inspectable and editable but are excluded from
ordinary Kora model context, options, capabilities and invocation. Pending
use reviews retire. Explicitly reviewed local authoring is the exception above;
it does not re-enable runtime use.
Disabling and re-enabling does not revive an earlier MCP connection, tool or
invocation review; start a new workflow.

Turning the switch on is your confirmation for the item's current source and
removes only Kora's exclusion; no separate review opens. For file-backed catalogue
entries it records that primary revision on this computer. New or externally changed entries need a fresh review;
restoring an observed retired version does not restore its previous permission.
It does not bypass source registration, skill compatibility, agent runtime qualification, MCP inclusion,
authentication or other existing admission. Newly edited User sources are not
automatically registered for Kora runtime use. An allowed artifact can therefore
still be unavailable; the window displays that distinction.

Typed `disable example agent` or `enable example MCP server` selects the same
item and opens a source-qualified review before changing it. Files are retained
when disabled. For MCP servers, which servers and capabilities Kora may consider
is chosen separately with **Review selected server capabilities**.

Windows may roam definition content, not these local reviews. See
[Data storage and roaming profiles](data-storage.md) before editing on multiple
computers.
