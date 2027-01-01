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

Kora blocks new use while deleting the item and refreshes the list afterwards. Restored or replacement files need a fresh review. Deleting the item doesn't stop work already underway or delete its history, permissions or security records.

Unsaved editor text and its frozen baseline remain visible after deletion, even when that raw text is too large or invalid to save. Deletion reviews only the valid saved source. Save cannot silently recreate that missing baseline. To recover the draft, explicitly choose a distinct **New artifact ID**, then **▾ > Save as copy** beside **Save**, and complete the normal separate Save review. The deleted ID and its case aliases are refused before any discard/rebase review, including after a recovery copy. Copying retains the raw text, including before the recovery copy's separate Save; separate Save still requires strict UTF-8 text without NUL and at most 64 KiB including any BOM. Closing a dirty editor still requires Save/Discard/Cancel.

After inspecting the source, typed `delete selected owned definition` or its current-name activated-voice equivalent opens the same two reviews. The command itself never confirms deletion. For a voice-opened review, Kora speaks the kind, name, scope, location, file count, byte size and effect, never the file content. The complete source stays on screen.

After each summary, separately say the current assistant name followed by **Continue deletion**, then **Delete exact owned file** at the next review. **Cancel customization review** cancels the displayed stage. Generic “yes”, a missing or changed name, forbidden speech, or changed source, draft, privacy or ownership cannot confirm. The buttons remain available. No model is called.

The native owner revalidates the host-owned kind root, canonical filename, native file/directory identity, complete reviewed revision/bytes, ownership and current admission. Changed/missing/replaced files, aliases, links, withdrawn roots, unavailable catalogues and pending recovery fail closed. Reviews expire after two minutes; edits, selection attempts, privacy, ownership or control changes invalidate them.

If deletion committed but readback, audit, admission or presentation is unconfirmed, inspect the file before doing anything else. Don't assume it was restored. A failed catalogue reload is reported separately. This owned-file command excludes personal originals, bundled sources, skills/packages, MCP entries, directories and arbitrary paths. [User instructions have their own registration and deletion review](#delete-a-user-instruction).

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
require an independently qualified local runtime, not merely an installed provider.

The dedicated [agent authoring operation](agent-profile-authoring.md#describe-and-review-a-new-tool-free-agent)
also supports reviewed description-to-v1-source proposals when an admitted local model is available.
It stages the complete source in the existing agent editor, then requires separate native create-only Save.
It does not invoke or enable an agent; unavailable local readiness has no fallback.

## Browse by type and source

Categories appear in this order: **Instructions**, **Skills**, **Agents**,
**MCP Servers**, then **Prompts**. Instructions is selected when the window first
opens; an explicit artifact-type command selects its requested category.
Each type has three source groups:

- **Built-in**: bundled binary resources. Inspect their complete files; originals
  are read-only. Current bundled skills require protected executable implementations
  and cannot be faithfully copied into the supported declarative adaptation subset.
- **Kora**: definitions beneath Kora's roaming-profile data directory.
- **User**: supported Copilot skill folders and VS Code/VS Code Insiders user
  profile sources. The source path distinguishes identical names and profiles.

To read the rule for sensitive data, open **Customizations > Instructions > Built-in**
and select **Keep secrets out of scripts and definitions**. It's on by default and
read-only. It tells the model to use named parameters, not secret values, and
to stop if there's no approved way to supply a secret securely. It doesn't
provide a secure input method or check generated code. Review scripts before
running them. Never paste secrets into chat or command arguments.
If you turn it off, Kora stops sending this guidance with new requests to Claude,
Copilot and on-device models, so the model may put secret values in scripts or
definitions it writes for you. Kora's other protections, permissions and reviews
don't change. Turn it back on at any time.

Every listed item has a switch on the right; see [disable or enable Kora use](#disable-or-enable-kora-use).
Items and locations Kora can't use right now, such as a file in an unsupported
format or a folder Kora can't read, aren't listed or counted. Saved locations and
switches are kept, so the items appear again once Kora can read them. Select an
item itself to open it beside the list.

### Read or edit the selected item

The selected item opens in the same document panel as conversation Details.

- The top line shows the item's name, its state and its main action. Other
  actions are in **…**. Actions you can't use right now aren't shown.
- A read-only item says why on one line. Where Kora can make an editable copy,
  **Create Kora adaptation** is shown next to it.
- An item with several files shows a tab for each file. For an item you can
  edit, use the tab menu or **…** to **Add file**, **Rename file** or **Remove
  file**. An item with one file has no tabs.
- Press Ctrl+F to find text; the Find bar opens at the top right. Press Ctrl+G
  to go to a line. Press Esc to close either.
- **Save** and the file size appear only while you're editing.
- When a review or recovery must happen first, it appears as a banner above the
  text. Other reviews are in **…**.
- For an item you can edit, **Ask Kora** is a one-line box at the bottom that
  grows as you type. It isn't shown for read-only items.
- Choose the panel button in the title bar to show or hide **Details** for the
  selected item: where it comes from, its registration, its reviews and Ask Kora.
- In a narrow window the list collapses and Details replaces the document.
  Press F6 to move between panes.

### Manage User folders

Choose a type, then select the **Manage folders** cog beside **User**. It works
even when the group is empty or collapsed. **+** creates an item instead.

- Choose **Add folder** and type the full path of an existing local folder,
  or choose **Browse** and then **Use folder**. **Change** opens the Windows folder
  picker at the current folder. If it can’t open that folder, enter a replacement
  path or choose **Browse**. Choose **Apply** to save or **Cancel** to discard the edit.
- Choose **Remove**, then **Confirm removal** to stop looking there. This
  doesn't delete any files. **Restore default folders** adds missing defaults
  without removing folders you added.
- For **MCP Servers**, use **Manage configuration files** and **Add file** for
  additional `.json` files. Automatically detected editor files aren't editable
  here. [Knowledge sources](knowledge-sources.md) has its own copy process.

Each change takes effect separately. Choose **Close**, press Escape or click
outside the overlay to return to your list. Finish or cancel any edit first.

If a group shows an unavailable folder or file count, choose it to see which
paths need attention. Check the path and access in Windows, then choose
**Refresh**. You can also change or remove a User path. Kora's own location
is fixed. Other readable locations still work.

Kora also searches up to three folders deep inside each location, skipping `.git`
and `node_modules`. A skill's folder ends the search on that branch, because its
sub-folders hold the skill's own files. A folder link (symbolic link or junction)
is followed to the real folder it points to, and items found there show that real
path. Kora follows a link only when the real folder is on a local fixed drive,
outside Windows and program folders, and owned by you, Administrators or SYSTEM;
Kora doesn't follow any other link or list what's behind it.
A file Kora can't read the format of, such as a skill whose frontmatter uses
multi-line values, isn't listed or used; the other items still work.

Use **Filter artifacts** to narrow the selected category as you type. Matching is
case-insensitive across names, source paths and source groups, and typing
**Disabled** finds items that are switched off; surrounding whitespace is ignored.
If the category has any artifacts, the count shows how many match out of the
total. **Clear** restores its full list, and the
filter stays in place when you switch categories without discarding editor text.

If the list couldn't load, check the source locations and choose **Refresh**.
An empty category has no listed artifacts yet. Enter a new ID and choose **Add**
to create one. Select an artifact to see its editor.

Filtering uses already-listed metadata, not artifact bodies or MCP tool schemas;
it never reads a definition, connects to a server or invokes a tool.

In **MCP Servers**, the same input additionally filters built-in Kora tools and external capabilities from an explicitly admitted discovery snapshot.
**All capabilities / Tools / Resources / Prompts** narrows those rows; the count shows matching/total artifacts and capabilities separately. **Clear** restores the current category without discarding editor text or selected items.

Capability matching uses names, exact item identities and displayed source/group labels, not schemas or content. Without an admitted capability snapshot, ordinary artifact filtering/counts remain unchanged.
A hidden selected row is not silently replaced; private closure removes the snapshot and blocks late repopulation.

Choose **Edit selections** under a server, or select a capability and choose **Review selected server capabilities**.
Each group shows **All**, **Some** or **None** selected across the full list, even when you filter it.
The server switch turns all groups off or restores your selections. It doesn't grant permission to run them.
See [MCP selections](mcp-transport.md#choose-which-capabilities-kora-may-consider) for new items and servers without a current list.

Built-in groups can
be empty for a type. Selecting an artifact reads its complete bounded file set as
plain source; it does not execute scripts, invoke agents or connect MCP servers.
Binary, oversized, unsafe-path or unsupported packages report an error rather
than silently omitting components.

Selecting a Kora MCP entry first asks consent to show that exact entry in private HTTPS fields. Say the current assistant name followed by **Show selected HTTPS entry** to consent, or use the native button.
Only HTTPS endpoint entry stays native. After filling the fields, voice can complete the separate Save reviews; see [MCP setup](#set-up-one-kora-https-mcp-server) for the exact phrases and disabled/excluded result.
User/profile and additional MCP files remain metadata-only here.
Unsupported or sensitive selected-entry fields are not shown or silently removed.

## Create a Kora skill adaptation

1. Select **Skills > User** and one exact supported personal-profile skill. Confirm **Read exact shared skill** to inspect its complete bounded source locally. Cancel reads no source. This consent lasts only for this inspection/adaptation lifetime; it authorizes neither source writes nor model disclosure.
2. Enter a different canonical lowercase **New artifact ID**, then choose **Create Kora adaptation**. For Skills, **▾ > Save as copy** uses this same operation. The host chooses the Kora-owned destination; this is only an in-memory draft.
3. Optionally edit the draft's plain guidance, description or version. Keep its exact destination name and fixed attribution. Original author credits in the guidance remain intact.
4. Choose **Save**. Review the COMPLETE original source, COMPLETE proposed source, attribution and exact destination. Continue to the separate confirmation, then choose **Save new skill**. The new skill is switched on.
5. The host creates the new single file without overwriting an existing destination, reads it back and reopens that exact revision with its switch on. It inherits no tools, grants, source-read consent or execution authority. Re-select the Kora entry later to inspect it again. Saving does not run it.

Inspecting, copying and saving don't import or generate an item. They don't use a model.

The existing writer holds the inspected source file against writes/replacement during staging and creation, and rechecks its complete package inventory immediately before the atomic create-no-overwrite rename.

The supported source is exactly one strict UTF-8 `SKILL.md` with the existing v1 scalar `name`, three-part `version`, `description` and plain inert guidance. Source folder and declared name must match. Required tools/references, scripts, companions, unknown metadata (including unsupported attribution fields), active markup and unsupported code fences are refused, never omitted to make the copy appear compatible.

The complete review expires after two minutes. Source/access, reload, draft, destination, input, privacy, ownership or call changes invalidate it; re-inspect and review instead of silently adopting newer source bytes. Cancellation claims no saved result. If publication/readback is uncertain, do not retry Save: inspect the exact destination and its recovery state first. Original files are never changed by this operation.

After inspecting the source, typed `create kora adaptation <new-id>` and `save skill adaptation`, or their current-name activated-voice equivalents, open the same reviews. Commands never confirm publication themselves.

For voice-opened publication, Kora speaks a content-free summary at each stage while the full source stays on screen. Separately say the current assistant name followed by **Continue to separate save confirmation**, then **Save new skill** at the next review. **Cancel customization review** cancels. The buttons and currentness checks are unchanged.

For a Kora-owned instruction or prompt, `Kora, instructions save` or `Kora, prompts save` opens the complete Save review and speaks its kind, name, scope, location, size and effect. Separately say the current name followed by **Save** to save the unchanged draft. Saving does not run it and leaves its switch unchanged. File contents are never spoken. Voice writes retain their voice audit origin, including when the review is completed with a button.

## Discover which selected customizations may help

Type `discover customizations <your question>` or use the current assistant-name activated-voice prefix. In **Find a customization**, select one option: **Ask about the selected items**, **Suggest one agent** or **Choose one registered, single-file skill that uses no tools**. A suggestion doesn't enable or run anything.

1. **Refresh supported source choices** lists the supported Kora roaming and User profile skill, agent and instruction choices without reading definition bodies or MCP configuration. Nothing is selected automatically. Private source-path labels distinguish choices but are never shared with the model.
2. Deliberately select one to six exact entries across the kinds and one existing Active conversation. Enter or review your original question. No conversation is created, resumed or inferred.
3. **Read selected primary metadata and preview exact shared fields** reads only those primary definitions, not skill-package components. Review the original question and the complete bounded metadata reply: opaque per-snapshot `ref`, `kind`, readable `name`, bounded `description`, safe `sourceCategory`, `compatible`, `enabled` and `availability`.
4. **Share only this reviewed metadata for ONE local answer** submits the unchanged question through the canonical conversation route. The local model can call only `customizations.list` and `customizations.get` over the frozen selection, then produce a genuine recommendation. The original question and genuine answer or truthful terminal outcome are retained in the selected conversation; host-added scope text records how many reviewed entries were actually served.

Choosing sources or reading their details doesn't enable an item, load instructions, grant access or run a recommendation.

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

`compatible` means supported metadata parsing, **not executable compatibility**. `enabled` reflects current admitted catalogue/use control for the exact observed digest; a missing, held, disabled or unmatched candidate is not reported as enabled. `availability: NotObserved` explicitly means executable readiness was not established.

The snapshot expires after two minutes and is single-use. Input, selection, session, privacy, ownership, source or use-control changes require a fresh choice/review. Invalid, missing, changed, interrupted or revoked sources report failure rather than an empty/current or last-good catalogue. Cancel/close retires disclosure immediately; model work remains owned until actual termination, and late answers cannot publish.

The limits are six selected entries, 128 UTF-8 bytes per readable name, 256 UTF-8 bytes per description, 1,024-byte complete callback input, 4,096-byte complete callback reply and 8,192 cumulative reply bytes. Paging stays inside the selected snapshot; `get` accepts only its opaque refs. Unknown fields, queries, paths, forged refs and invalid pages are rejected; oversized fields/results are not truncated.

The operation is **LocalOnly** and requires the existing qualified local model profile; unavailable readiness remains unavailable, without a service fallback. Ordinary turns do not automatically share this metadata. Built-in definitions, additional registered roots outside the supported chooser, prompts, MCP configuration/accounts, source bodies, scripts/hooks, commands/environment, unsaved buffers, history/memory, automatic instruction loading and hosted disclosure are excluded.

### Complete a task with one model-selected registered skill

Use the same `discover customizations <original task>` typed or current-name activated-voice route.
Select only one to six explicitly registered, included single-file skill sources, choose one existing Active conversation,
and select **Choose one registered, single-file skill that uses no tools**. This doesn't approve using the skill.

For this registered-skill selection, **Hear selected skill metadata read scope and answer consent by voice** is the alternative to the native metadata-read control. It names the exact selected sources and reads back the metadata/source-identity scope before any selected-source read. Answer with the complete offered label; cancellation or changed selection authorizes no read. It does not consent to sharing metadata, complete guidance, enablement or invocation.

1. **Read selected primary metadata and preview exact shared fields** separately consents to native metadata and file-identity inspection. Review the unchanged original task, exact target and bounded metadata subset. No skill guidance enters the selector.
2. **Share only this reviewed metadata for ONE local answer** authorizes the local selection phase only. The model may return one strict opaque `skillRef` actually served from that subset. Its retained proposal is not a skill-produced answer, enablement or use consent.
3. After the selector has terminated and joined, choose **Authorize exact selected skill source read and revision review**. Review the complete inert guidance, unchanged task, original channel, exact original Active target, LocalOnly destination and budgets. Unsupported tool/input/reference/script profiles are refused, never downgraded.
   Alternatively, **Hear exact selected skill read scope and answer consent by voice** reads back the selected source label and exact single-file scope. Say the complete **Read skill source \<label\>** or **Cancel reading skill source \<label\>** answer. Generic yes, numbers and added commands are refused; no source content is spoken. The accepted answer's actual channel authorizes only this inspection, not enablement or invocation.
4. Separately choose **Enable only this reviewed skill revision once**, then **Review frozen original task invocation**.
5. Separately choose **Confirm exact selected skill for the unchanged original task**. The existing shared-skill executor runs one local zero-tool turn and retains its actual answer or truthful terminal in that original conversation. Inspect the result in this window or Sessions.

Changing the task, selected subset or target retires the selection and every later review. The two-minute original selection expiry is not renewed by reading or enabling.
Registration, native file/package identity, exact bytes, inclusion, original channel, privacy, ownership and target generation are revalidated across use and terminal retention.
Cancel/close retires authority immediately and joins owned work; late selector or executor output cannot become success.
No automatic catalogue, task rewrite, model path/command/grant, hosted disclosure or unrelated composer update is added.

### Review and run one model-recommended local agent

Before reviewing metadata, select **Suggest one agent**.
The same bounded local metadata request may recommend exactly one enabled registered
Agent from the entries actually returned to it. A recommendation runs nothing and
is labelled as a proposal, not an answer from that agent.
Eligible User agents from VS Code, VS Code Insiders and configured agent roots
use the same exact file-and-bytes binding as Kora agents. Different catalogue
category labels do not make the same reviewed source unavailable.

1. Select **Review customization recommendation**. This opens the existing private agent review in the exact original conversation. The strict whole-answer opaque `agentRef` is only an inert hint into the current registered catalogue; rendered prose, paths and claimed approvals are not accepted.
2. Deliberately choose one **current source-qualified Agent**. Nothing is selected automatically, including when names collide. Readable name, actual host-owned source binding and current use state are shown; executable availability is not inferred. A missing, changed, disabled or unbound source refuses without latest/by-name fallback.
3. Enter a **NEW original task** in the empty request field. The metadata question is shown separately as historical context, never copied into invocation input. Native entry is a new local-UI request even when discovery began by voice; exact `agent request <new task>` preserves that new request's actual typed/activated channel. Existing protected-call exceptions remain unchanged.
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
automatic invocation, nested agent chains and provider fallback remain unavailable. Arbitrary ordinary or retained prose answers do not gain review buttons or executable meaning. No extra model tool, source activation, grant, source writer, context/egress consent or retained authorization token is introduced.

## Edit or add

Use `show me example instruction` or `edit example skill`, or select an exact
source in the window. Ambiguous names require native source selection.

Choose a new lowercase ID and **Kora** or **User** destination, then **Add**.
`add an instruction named example` prepares that same new draft. An unnamed
`add a skill` opens the creation controls; choose its ID before adding.

### Add a User instruction

1. In **Customizations > Instructions**, choose **+** beside **User**. Enter a name using lowercase letters, numbers and hyphens, for example `meeting-notes`.
2. Check the folder shown with the name. If several folders are available, choose one. **Create** opens a draft without writing a file.
3. Edit the guidance, choose **Save**, check the full path and contents, then confirm **Save**. Other apps and sync services may use the new `meeting-notes.instructions.md` file.

You can use an existing local folder listed under **Instructions > User > Manage folders**, including a custom folder. The Code and Code - Insiders defaults use `User\prompts` and individual profile prompts folders. `User\instructions` works when configured. If no folder is available, use the **Manage folders** cog beside **User** to add one, then choose where to save. Kora won't create a missing folder, switch to another folder or overwrite a file. If the destination changes, your draft stays open.

### Edit one registered personal instruction original

Select the file under **Instructions > User**, then choose **⋯ > Review original registration**. Check its path and choose **Register exact original**. This lets Kora open that file for editing in this window. It doesn't approve a save or deletion.

Editing and deletion require a lowercase `*.instructions.md` file in a configured User instruction location. The file must use UTF-8, `kora-format: 1`, the supported header fields and at most 65,536 bytes including any byte order mark (BOM). Kora won't rewrite unsupported settings, hooks, linked files or nonlocal sources.

After registering, edit the text and choose **Save**. Check the path and both versions, then confirm **Save**. This changes the original that other applications may use, not a Kora copy.

With that exact **User / Instructions** source selected, say **Kora, register this instruction original**, using your current assistant name. Kora reads only that pending file within the same byte and header limits, then asks the admitted local model for a short overview. It does not read the instruction aloud.

The spoken review includes the overview, filename and folder, and explains that other applications and external sync share the file. Say **Kora, Register and enable exact original** to register it and turn it on with one confirmation. If the local model cannot provide an overview in its own words, nothing is registered; use the native review or choose an available local model in Settings.

Say **Kora, save this instruction original** or **Kora, withdraw this instruction registration** for a separate overview and readback. Reply **Kora, Save** or **Kora, Withdraw and clear**, respectively, or **Kora, Cancel customization review**. Save changes the shared original and keeps its switch unchanged; withdrawal clears this window's draft without deleting files.

Each spoken decision needs its completed readback, exact current source and current assistant name. Generic yes, changed content, expired reviews, forbidden speech, privacy, owner or call changes cannot authorize it. Native registration and save buttons retain their existing reviews.

BOM, proposed line endings, supported metadata/attribution, owner/group/DACL, ordinary file attributes and creation time are preserved. Named streams or unsupported native attributes are refused rather than dropped.

Conflicts retain the previous base and dirty draft. **Compare external** offers **Keep draft**, **Rebase complete draft**, **Discard and reload**, and **Cancel**. Rebase adopts only the exact reviewed external base, keeping the complete draft unchanged without merging or saving it. Another external change requires another comparison; replacement of the native original requires renewed registration first.

Single-file publication uses the existing optimistic conflict policy, not content compare-and-swap. Native identity and exact bytes are compared after staging immediately before atomic replacement relative to the pinned directory. A same-name replacement can still race that last comparison. Uncertain publication remains held and requires explicit registration/inspection; there is no rollback claim or automatic retry.

**Withdraw original registration** clears this window's source/draft and revokes pending access/writes without deleting originals or independent Kora copies. Close/privacy/ownership retirement also retires the registration. For a compatible original you do not want to edit in place, [**▾ > Save as copy**](instruction-editor.md#create-a-disabled-kora-copy-of-a-personal-instruction) makes an independent Kora copy; unsupported content is not automatically adapted.

This bounded original editor adds no agent/skill/prompt/package writer, filesystem tool, model-selected path, external editor launch, inherited grant or runtime qualification. Typed commands and activated voice reach the same exact-source operations.

### Delete a User instruction

[Register the exact original](#edit-one-registered-personal-instruction-original), then choose **⋯ > Delete**. Check the file path and saved text, choose **Continue deletion**, then **Delete instruction file**. **Cancel** keeps the file. Deletion is permanent: other apps may rely on this file and sync may remove it on other devices.

Only the unchanged file is deleted. Its folder, other files and independent Kora copies remain. Unsaved text stays in the editor; to keep it, use **Save as copy** with a different name. Removing a location or withdrawing registration never deletes the file.

### Complete draft review

Edit the source directly. Skills can also **Add file**, **Rename file**, and
**Remove file** from the file tab menu or **…**, including bounded relative components such as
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

In **Customizations > Prompts**, choose **Kora**, enter a new ID and select **Add**, or reopen one existing Kora prompt. New prompt templates use native v2; generation never upgrades existing metadata or edits profile originals.

Save checks the exact source again after staging, immediately before publication. An edit or replacement during staging keeps your draft and withholds the write. If an attempt requires recovery, inspect the exact source and **Review recovery** before another Save; cancellation is not a promise of rollback. The final comparison remains optimistic, not a lock against concurrent content edits.

1. Describe the repeatable **request**, not a skill workflow or system instruction, in the request field. Enter the required literal names in the separate host-owned field, for example `topic,audience`, in their intended first-use order. Empty means no inputs; otherwise declare at most eight distinct native names without spaces, defaults or expressions.
2. Select **Ask Kora (review local disclosure)**. Review the exact description, complete current source, destination and declared literals. Only **Send for local authoring** authorizes this local, tool-free model disclosure. Choose that button or say the current assistant name followed by **Send for local authoring**. The existing typed or activated-voice refinement route reaches the same draft and separate reviews.
3. Inspect **Review proposed draft**: the exact complete template/source and required literals. Model output may replace only the request body; metadata, format, attribution, filename and BOM stay host-owned. Missing, additional, malformed or oversized literals/proposals are rejected without stripping or truncation.
4. Choose **Use proposed draft**, or say the current assistant name followed by **Use proposed draft**. This changes memory only. Separately select **Save**, inspect the complete original/proposed source and destination, then **Save disabled**. Cancellation retains the draft; changed sources and occupied new destinations require explicit recovery, not an automatic overwrite.
5. A saved prompt keeps its switch; while it's on, Kora uses it when you ask. Select `/prompt <id>`, enter every required literal, inspect **Preview complete expanded USER REQUEST**, and separately review/confirm submission to one explicitly chosen Active session ([existing use operation](instruction-editor.md#prepare-required-native-prompt-inputs)).

The host validator uses the existing native parser: names start with a lowercase ASCII letter and contain only lowercase letters, digits or hyphens, at most 64 characters. Each value is nonblank and bounded to 512 UTF-16 units / 2,048 UTF-8 bytes; the expanded request is bounded to 4,096 / 16,384. Substitution visits original markers once: marker-looking input stays literal. No reads, secrets, defaults, expressions, recursive expansion, tools, automatic activation or submission are added.

**Cancel prompt authoring**, edits to the description/declaration/draft, changed input/source/catalogue/provider, privacy/channel/call/ownership loss, close or the two-minute proposal lifetime retire pending work. Late output cannot replace the draft; cancellation retains model ownership until actual termination. Unknown capabilities and unavailable local models report refusal without hosted fallback. Production model qualification remains unavailable; deterministic implementation tests do not enable a provider.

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
artifact or a session, cancel and use its explicit route; Kora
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
Ambiguous names require native source selection.

1. For an existing entry, separately consent to **Show selected HTTPS entry**. This discloses only the selected supported entry into the private native editor, never to a model.
2. Enter the exact non-loopback HTTPS endpoint without user-info, whitespace, query or fragment (maximum 2,048 characters).
   Private IP literals are rejected, but Save does not resolve DNS or qualify connectivity.
   Enter only the HTTPS address. Don't add a command, headers, account details or credentials.
3. Select **Save**. Review the destination, exact entry name/identity, complete original and proposed entry, replacement diff and independent exclusion. **Continue to separate Save confirmation** is not Save consent.
4. Separately select **Save disabled and excluded**. Only verified atomic publication and exact readback report success.
   The entry is catalogued but disabled and independently excluded; no connection, discovery, account, tool or model operation occurs.

To use the entry, turn on its source, include the server with **Review server switch**, then [check access and sign in if needed](mcp-transport.md#external-read-only-https-servers). Choose **Sign out** before removing a signed-in server to delete its saved sign-in from this device.

The host chooses only its roaming `Mcp\mcp.json`, never a supplied path. A missing managed file is created with a `servers` object.
Existing `servers` or `mcpServers` JSON/JSONC is writable only with that sole root property;
compatible BOM/comments/format and unrelated entry bytes remain unchanged.
The selected entry must contain only `url` and optional `"type":"http"`.
Other root fields or unsupported/sensitive selected fields report an error without disclosure, truncation or downgrade.
Personal-profile/additional files and importing/copying servers are not supported.

**Cancel** before final confirmation writes neither configuration nor use-control preferences.
Changed source, occupied destination, missing/replaced parent, path alias or unsafe file identity requires fresh inspection/review.
Comparison is optimistic, not content compare-and-swap; another application's last-instant same-name change can race atomic replacement.
An unconfirmed write stays excluded: inspect the actual current entry, retain/compare the draft and start a fresh review.
Kora does not claim rollback or automatically retry.

Save does not reinclude a removed customization root. Separate existing current-source inclusion, discovery and use reviews are still required;
disabling/re-enabling cannot revive an earlier review or grant.
Use the [server's access controls](mcp-transport.md#external-read-only-https-servers) separately. Voice can't sign you in or out.
After filling the native fields, say **Kora, save this MCP server** (using the current assistant name). Kora speaks only the entry name and endpoint host, with the disabled/excluded effect and no connection, account or tool approval. Say **Kora, Continue to separate Save confirmation**, then after the second readback **Kora, Save disabled and excluded**.
Each stage needs its exact separate reply; generic "yes" does not save. **Kora, Cancel customization review** cancels. Changed fields/source, privacy, owner or call state retire the review; forbidden speech refuses spoken confirmation. Native buttons remain available.

**Ask Kora**, foreground model-interpreted refinement and endpoint disclosure to a model are unavailable for this native-field editor.

## Disable or enable Kora use

Turn an item **On** to use it when you ask by name, from the list or by voice.
You don't need to grant permission just to select a prompt, instruction, skill or agent.
Kora still checks what it can read and run. An enabled item can have no saved permissions.

Turn it **Off** to stop new use, including for built-in items. Switching it off keeps saved permissions;
turning it back on doesn't resume an earlier request or approval. Only permissions that still match can apply.
Switches are saved on this device. They don't change the files or another application's settings.

Open a saved item's **More actions** menu and choose **Saved permissions**. For an MCP tool,
select the tool and choose **Saved permissions**. Removing a permission doesn't turn the item off.
See [Permission grants](settings.md#permission-grants) for what each permission covers.

Customizations updates the list and search counts when supported files are
added, changed or removed in locations Kora already checks. You don't need to
choose Refresh. Built-in items change only when Kora is updated.
Kora keeps the text in an open editor. If the saved file changes, compare with
the saved version where available, or select the item again to reopen it.
Changing a file doesn't run it, connect to an MCP server or grant permission.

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

An enabled item can still need a registered source, compatible software or a signed-in account.
If an executable skill or script changes, its previous permission can't approve the new version.
Restoring an old file doesn't restore a revoked permission.

Typed `disable example agent` or `enable example MCP server` changes the item's switch.
For MCP servers, turning on the source doesn't include the server automatically.
Use **Review server switch** to include a configured server before discovery.

Windows may roam definition content, not these local reviews. See
[Data storage and roaming profiles](data-storage.md) before editing on multiple
computers.
