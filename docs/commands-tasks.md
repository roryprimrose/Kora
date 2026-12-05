# Information, system, model and skill task commands

These commands follow the rules in [Voice and typed commands](commands.md): type them without the assistant name, or hold **Push to talk** and say them after your configured name. Phrases are exact; a similar sentence may not match.

## Information and task-control tasks

### Show the running version
- **what version are you running**
- **show your version**
- **what version is this**
- **tell me your version**
- **which version of Kora is this**

**Settings > Readiness > Question diagnostics > Review local version (native question)** offers an explicit
mouse/keyboard-only route using the same durable local version-query context.
It does not need voice consent, a microphone, a model or network access.
The native window names the original session/task/question, revision and
expiry. Choose **Show local version**, then **Submit answer** to read the
running version and private-storage disclosure. No choice is preselected.
**Save draft** records the current answer without submitting. **Review exact
record** is passive inspection, not approval or execution. **Cancel question**
is explicit; Close/Escape only closes presentation. Stale, expired or
privacy/ownership-unavailable targets cannot be answered.

**Settings > Readiness > Question diagnostics > Return to local-version question** returns to that same still-live original version wait after Close/Escape, restoring only its committed draft and current revision. Unsaved edits/review clear on close. The original five-minute expiry continues while hidden; return creates no new query/question/grant or dispatch and never extends activity.

An already-open exact card activates; Sessions selection cannot retarget it.

Storage/audit failure never reports a successful query. Recovery becomes Unavailable after expiry, privacy/ownership loss, changed authority, cancellation, original completion or restart: inspect read-only status and start a fresh review after resolving the blocker. Kora never automatically retries or rehydrates old work.
Explicit cancellation atomically commits the original task and question as Cancelled before dispatch. Unfinished intent-only work recovers as Interrupted; dispatched uncertain work remains Unknown, without replay. This bounded route does not
enable general effect approvals, change legacy grants or replace the ordinary
version phrases above. Desktop/screen-reader/speech acceptance is not yet
claimed from the automated tests.

### Show activity and the setup queue
- **what are you currently working on**
- **what are you doing**
- **what do you have left to do**
- **what are you working on**
- **what tasks are left**
- **show the task queue**
- **show setup status**
- **what is your status**

### Show current-task progress
- **what is the current task status**
- **what is the current task progress**
- **how far along is the current task**
- **show task progress**
- **show current task status**
- **how is the current task going**
- **what's the progress of the current task**
- **how much of the current task is done**
- **how is setup progressing**

Current-task status reports the active setup stage and any measured download
percentage, or the next setup item requiring action when nothing is running.
It does not invent a completion percentage when the operation provides only
stage updates.

### Cancel the active task
- **cancel task**
- **cancel current task**
- **stop**
- **cancel the current task**
- **stop the current task**
- **stop current task**
- **cancel the download**
- **stop generating**

While a local model request is generating or any response is being spoken, the
response window also shows a separate **Cancel task** button. It stops the
current model request or speech playback; press **Esc** for the same action
while the button is visible. **Dismiss** hides the response without cancelling
model work or stopping speech. **Stop speaking** is the explicit speech-only
command; spoken interruption requires an eligible original session and a
separately qualified input profile.

### Stop speech playback
- **stop speaking**
- **stop talking**
- **be quiet**
- **stop reading aloud**
- **stop the voice**

Ordinary response and preview playback keep **Stop speaking** available while
the speech provider reports active output, including after its operation returns.
If Stop fails, is cancelled or returns with playback still active, Kora reports
unconfirmed release rather than silence. Native and tray Stop remain available
for recovery; no new speech or automatic replay is started before release.

For a retained-answer reading, typed stop validates the original foreground
conversation and exact playback; native **Cancel reading** is also available.
Spoken stop uses the session and playback captured at explicit PTT activation,
never whichever session is selected later. The shipped Windows input profile
does not yet qualify capture during speech, so this spoken path remains
unavailable without opening capture or stopping playback. See
[exact-session interruption and recovery](voice-and-audio.md#exact-session-speech-interruption).

**Stop** cancels the active task; it does not mean stop speaking. Use one of
the speech-playback phrases to stop the voice instead.

### Answer a running-turn check-in

- **keep going**
- **keep going for 10 minutes** (whole minutes 1-60)
- **keep going until done**
- **stop this turn**

These answer the single check-in shown when an ordinary turn has run for the
[check-in interval](settings.md#check-ins-while-a-turn-runs). Voice needs the
assistant-name prefix; Kora reads back the exact turn first. With no waiting
check-in, or more than one, the reply is refused and every turn keeps running.

### Disable listening for this run

- **stop listening**
- **disable listening**

The current assistant-name prefix is optional for typed/already activated input. These exact phrases reserve a privacy-reducing stop before pending answers/approvals and use the same action as native/tray Disable listening ([stop action](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).
Native release is awaited; uncertain release is explicit. No task is cancelled or decision approved. Saved consent is retained. A new deliberate PTT gesture can capture one command after confirmed release and current gates; native Enable listening restores readiness separately ([stop semantics and evidence](voice-and-audio.md#exact-stop-listening)).

## Windows session task

### Stop all submitted work

- **stop all work**

Review the complete host-produced set across sessions and separately confirm
through the original input channel. Pending originals are withdrawn; running
originals are cancelled and physically joined with retained terminal readback.
Already admitted finite compatibility reads finish and join, rather than being
reported as cancelled. Cancel or stale authority before acceptance requests no
stop. Partial or unconfirmed outcomes remain explicit.

Kora stays open, preserving unsent text, editors, history and grants. Existing
per-conversation cancellation holds still require fresh Resume; stopped work is
never replayed. Model suggestions and reusable grants cannot authorize Stop All.

### Lock Windows
- **lock the machine**
- **lock my computer**
- **lock windows**
- **lock this computer**
- **lock my PC**
- **lock my screen**
- **lock this workstation**

Voluntary lock uses the [same exact bundled gate](skill-and-task-execution-design.md#script-preserving-fixed-action-bridge) as fixed shutdown/restart.
Its installed contained runtime is unqualified, so direct commands and model-proposed Lock open source inspection and report unavailable without calling a legacy native handler. A missing exact host owner also reports unavailable.
When independently qualified, the implementation requires the exact package grant and current Windows authority, joins private resources and reports request acceptance rather than claiming physical lock completion.
This intentionally replaces immediate direct Lock and the separate named model-action approval: intent alone is not permission. Direct typed, activated voice, native UI and model proposals reach the same exact review. Existing named Session/Always preferences cannot authorize it or become exact grants. Fresh script grants still require native controls; that answer preserves a voice request's original channel and call restrictions. Applicable exact grants retain their Once/Session/Always rules. No standalone native-only implementation is enabled.

## Protected power-proposal tasks

### Propose a computer shutdown
- **shut down the computer**
- **shut down this machine**
- **power off the computer**
- **turn off my computer**
- **shut down my PC**
- **power down this computer**

### Propose a computer restart
- **restart the computer**
- **reboot this machine**
- **restart windows**
- **reboot my computer**
- **restart my PC**
- **reboot the computer**

### Cancel a pending power proposal
- **cancel shutdown**
- **cancel that shutdown**
- **cancel computer restart**
- **cancel that reboot**
- **don't shut down the computer**
- **abort shutdown**
- **cancel the reboot**
- **abort restart**

### Show pending power-proposal status
- **what power action is pending**
- **are you about to restart the computer**
- **is a shutdown pending**
- **is a restart pending**
- **show pending power action**

Shutdown and Windows restart open the [exact bundled source review](skill-and-task-execution-design.md#script-preserving-fixed-action-bridge) and report unavailable until the contained runtime is independently qualified. No power operation is sent to Windows.
The implemented boundary requires a package grant, separate original-channel confirmation, a visible cancellable 30-second countdown, physical resource joins and current one-use authority. Named model-action preferences cannot replace these decisions.

## Grant-management tasks

Use **Settings > Approvals > Permission grants...** for
[exact operation grants](settings.md#permission-grants). The legacy named-action
list/edit commands and model grant-change flow are retired; they confer no
authority ([command catalogue](../src/Kora.Core/Commands/BuiltInCommandCatalog.cs)).

## Model execution settings

These exact commands read or change the same device-local choices shown on the
Settings **Models** tab. They work without invoking a model and are available
through typed input or activated voice.

### Show enabled model locations
- **which models are enabled**
- **show model settings**
- **show model configuration**
- **what models can you use**
- **are local models enabled**
- **are hosted models enabled**

### Enable local model execution
- **enable local models**
- **turn on local models**
- **use local models**
- **allow local models**

### Disable local model execution
- **disable local models**
- **turn off local models**
- **stop using local models**
- **block local models**

Disabling local models cancels an in-flight Ollama request. Built-in commands
continue to work.

### Enable hosted model execution
- **enable hosted models**
- **turn on hosted models**
- **use hosted models**
- **allow hosted models**
- **enable cloud models**

### Disable hosted model execution
- **disable hosted models**
- **turn off hosted models**
- **stop using hosted models**
- **block hosted models**
- **disable cloud models**

Hosted execution is disabled by default. Copilot has an explicitly admitted
[live-evaluation setup](copilot-requests.md); this is not production qualification.
Claude is available after you [sign in to Claude](claude-requests.md#sign-in-to-claude).
Enabling hosted models records permission; it neither signs in nor sends a
request, and it does not provide a cloud fallback.

## Run skills and artifacts

### Edit an owned instruction or literal prompt without a model

Type `instructions editor` or `prompts editor`, or say the same control prefixed
with the current assistant name. Both focus the same native editor with explicit
Instruction/Prompt kind selection. `list`, `create <id>`, `edit <id>`,
`inspect <id>`, `validate`, `compare`, `rebase`, `save`, `copy <new-id>`, `reload`, `discard`, `delete`, `activate`, `disable`, `stop-use` and `cancel`
are the exact controls after either plural kind name. Only create/edit/inspect/copy
accept one canonical file ID; other controls target the open original.
Instructions additionally support `instructions rename <new-id>` and
`instructions recover-rename`. These use the same clean inspected owned source,
complete identity/source/reference review and separate native confirmation for
typed/current-name activated entry. No prompt/profile-original rename, overwrite
or activation transfer is included; see
[owned Instruction rename and recovery](instruction-editor.md#rename-one-owned-instruction).
`instructions validate` / `prompts validate` observes the currently open same-kind supported owned draft/new draft using exact Save preparation, including BOM/native-marker overhead and observed structural/namespace checks. It never opens/switches sources, saves or enables.
The bounded body-free result is historical structural compatibility, not harmlessness, current disk integrity or approval. Source/private/input changes retire it; Save separately revalidates and exactly confirms. No store I/O/reload, revision-preference write/hold, model/network or reference execution is added. See [draft validation](instruction-editor.md#validate-the-open-draft-without-saving).
`instructions rebase` / `prompts rebase` explicitly observes latest for an already open supported same-kind source and reviews complete old/latest/raw bodies. Confirmation rereads the exact observed revision and adopts only that baseline in memory, preserving the raw draft; it neither merges nor saves/enables.
Cancel preserves the prior baseline/draft ([source-preserving Rebase](instruction-editor.md#rebase-the-open-draft-without-saving)).
`instructions restore` (or current-name activated `Kora, instructions restore`) reviews the complete current source versus the previous complete source from the last confirmed changed Save in that same open private owned native-v1 Instruction editor.
A separate normal native Save confirmation creates and reads back a NEW disabled revision. Dirty Save/Discard/Cancel is separate; detected source changes retire restore, never authorize historical overwrite.
No persistent history, profile-original restore, old grants or activation return ([complete interaction and volatile limits](instruction-editor.md#restore-the-last-confirmed-save-in-this-editor)).
**Disable reviewed use** / `instructions disable` or `prompts stop-use` separately confirms the clean inspected canonical native v1 owned source/kind/digest/native revision. It durably withdraws new selections without writing/deleting/unregistering the source.
Disabled files stay inspectable/editable. Dirty drafts remain intact with an explicit Save/Reload prerequisite; current-name activated controls focus the same native confirmation, never voice-only approval.
Already captured reasoning keeps immutable content; pending unadmitted questions/action choices expire without dispatch or retargeting. Mandatory access/privacy/action/egress checks remain. Reload/restart/restored bytes cannot re-enable use: require fresh exact review. Failed audit/state readback reports held/unavailable recovery, not success or rollback.
No paths or body dictation are accepted. Save/Delete and separate exact-use review
remain native; detected conflicts offer Reload/Overwrite/Cancel. See
[native editor and limits](instruction-editor.md).
`copy <new-id>` reviews a same-kind supported native v1 owned original and its current draft, then creates a separate disabled owned file without overwriting. The original source/draft stay open and untouched; independently inspect/review the destination before explicit use. Profile-original editing and profile forks remain unavailable.
`instructions list` / `prompts list` also exposes the selected kind's owned metadata search and observed-use filters in that same native editor. There is no typed/voice search grammar: use the native query/filter controls after List, or the existing exact `inspect <id>` route.
Filters/search/page changes are in-memory and preserve the open original/draft. Row inspection refuses stale snapshot/digest/native identity instead of following a same-name replacement. Observed catalogue use state is not current disk freshness; explicit Refresh/reselect is the recovery path. See [inventory limits and controls](instruction-editor.md#search-observed-owned-metadata).

### Explicitly select a saved revision

Enabled native owned-v2 prompts open the private required-input form through exact typed/current-name activated selection. Values use the displayed fields or **Speak input**, never inline commands. The open form accepts `prompt form preview`, `prompt form target <exact Active session name>`, `prompt form review`, then separately `prompt form confirm` or `prompt form cancel` ([grammar](../src/Kora.Core/Commands/PromptFormVoiceCommand.cs)).

Use the current assistant-name prefix for activated voice, for example `Kora, prompt form target Research`. Names match exactly, including case and punctuation; missing or duplicate Active names refuse without fallback. Voice preview/review reads the complete expanded USER request through the speech/privacy policy; forbidden or incomplete playback refuses the spoken route. Review includes the exact target, expansion digest and retention warning. Command confirmation must use the same channel within 60 seconds; native controls remain available ([controller](../src/Kora/PromptParameterController.cs)).

Preview alone submits nothing. Confirmation repeats the existing source/target freshness checks, retains only the expanded USER body and preserves ActivatedVoice in conversation/audit; it grants no model/tool qualification or authentication. Protected calls refuse this route. See [explicit prompt submission](instruction-editor.md#submit-an-expanded-request-to-one-exact-session) and [submission owner](../src/Kora.Application/Definitions/PromptConversationSubmission.cs).

Prompt-template artifacts retain their existing required-input and exact-session
review workflow. Selecting a non-prompt artifact, including `/lock`, `/restart`,
`/shutdown`, instruction or agent entries, immediately reports **Model request
unavailable. Nothing was sent.** Selection never starts legacy inference,
source preparation or action approval
([selection guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).

**Type a slash command**

Type `/` in a chat's message box to see a list of every available bundled and
disk-backed artifact. Continue typing to filter by command name, or type a
kind such as `/skill `, `/prompt `, `/instruction `, or `/agent `. Select an item
with the pointer, or Tab to it and press Enter, to put its command in the message box.

An unknown,
incomplete, or wrong-kind slash command shows an error and is not sent to the
model as an ordinary question.

**Say an artifact command**

Use the configured assistant name for existing activated artifact selection;
non-prompt selection is unavailable, not an action execution route.
Voice artifact requests without
the activation name are rejected in the same way as other free-form voice
requests.

**Where disk artifacts are loaded from**

In **Settings > Artifacts**, choose the content type to see and edit its complete discovery directory list. Add an absolute folder path, or select a location and use **Remove selected** to stop discovering that location without deleting its files ([Settings controls](../src/Kora/SettingsWindow.axaml#L1327)).
The initial list includes Kora's roaming `Skills`, `Instructions`, `Prompts` and `Agents` folders, personal `.copilot/skills` and `.agents/skills`, and the supported VS Code and VS Code Insiders prompt/profile locations. Editor profile roots retain their bounded two-level search; other added instruction, prompt and agent folders are not recursive ([default locations](../src/Kora.Core/Configuration/ArtifactDirectorySettings.cs), [discovery](../src/Kora.Windows/ArtifactDiscovery/WindowsDiskArtifactDiscovery.cs)).
The complete list is bounded to 32 directories per kind, including defaults; MCP retains its separate 16-file limit. Existing saved additions are combined with defaults without writing until you change a setting. Removed defaults remain removed after restart, including an empty list. Embedded definitions are not directory entries and remain available ([preferences](../src/Kora.Application/Configuration/LocalArtifactDirectoryPreferences.cs)).
These settings are separate from the read-only shared skill source
registrations below; registering a shared source does not add it to the model
artifact catalogue.

Disk skills use `SKILL.md`; prompts use `*.prompt.md`; instructions use
`*.instructions.md`; agents use `*.agent.md`. Default and additional
directories use the same bounded UTF-8, YAML frontmatter, traversal, naming,
digest, and catalogue-conflict rules. Skills marked `user-invocable: false` do
not appear. Conflicting command names, IDs, or spoken names fail closed instead
of choosing one source silently. Kora watches configured locations
and automatically publishes a complete valid replacement catalogue after
changes. Invalid or partially written content reports reload failure; retained
historical catalogue data does not keep managed owned instructions/prompts usable.
New/changed managed revisions require separate current-run exact review and native
freshness before explicit selection; old bytes do not restore withdrawn use.
Managed prompts are literal saved user-request content, not system guidance.
No restart is needed. Discovery of an agent artifact neither starts an autonomous
runtime nor restores the retired non-prompt model selection route
([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).

Removing a directory immediately retires disk catalogue entries while the remaining sources reload. If that reload fails, removed content is not kept available through the historical catalogue. Saving a Kora-owned copy does not re-add a removed discovery location. Re-add a removed directory before recovering any interrupted definition transaction there ([reload handling](../src/Kora/ArtifactCatalogueReloadService.cs), [transaction recovery admission](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.Transactions.cs)).

Changed prompt-template sources retain their existing current-revision review.
The retired non-prompt proposal route creates no named action grants; exact
skill/task invocation remains separately admitted
([fixed package gate](../src/Kora/BundledFixedActionController.cs)).

**MCP server configuration files**

Choose `McpServerConfiguration` in **Settings > Artifacts** to add an absolute
JSON file rather than a directory. Kora also inspects its roaming
`Mcp\mcp.json`, VS Code/VS Code Insiders `User\mcp.json`, and Claude Desktop
`claude_desktop_config.json` when present. Supported files contain exactly one
`servers` or `mcpServers` object. Each entry must declare either a non-empty
stdio `command` or an HTTP/HTTPS `url`.

The settings page shows only the server name, transport, source file name, and
whether it is included at application level. It never displays or sends
commands, arguments, URLs, headers, environment values, or credentials to a
model. Include/exclude is audited and fail-closed, but does not connect to a
server or authorize any capability.

**MCP model operation:** enter the original task and use ordinary **Submit**.
The admitted Settings-selected Ollama or Claude turn may propose one exact MCP
operation. Reuse a current explicit server/account choice or make the native
source choice before any call. Existing exact-operation and result-use reviews,
grants, audited Approve all and availability checks remain mandatory. Direct
Invoke/Read/Preview actions remain separate; the MCP-only model-submit buttons
are removed ([complete interaction](mcp-transport.md#mcp-through-ordinary-submit)).

Cancel or dismiss the discovered-tool selector to end either the model-assisted
or model-free MCP request as cancelled. The connection is closed without asking
for arguments, invoking a tool or calling a model. No tool result or assistant
answer is produced. Changed source, session or approval authority still fails
closed rather than being hidden as a successful cancellation or rollback.

With that exact conversation in the foreground and explicit choices already
made, typed or activated-voice `use selected mcp tool <task>` retains its legacy
separately reviewed local-only operation. `stop mcp` requests cancellation of
that explicit operation; ordinary Submit uses the running-conversation controls.
Commands never choose a default server, account or session
([legacy owner](../src/Kora.Application/Hosting/SessionConversationService.Mcp.cs)).

The shipped HTTPS account/transport broker remains **unavailable until
qualified**. There is no anonymous or ambient-credential fallback or default
integration. Ordinary Submit does not promote old results or enable missing
profiles; app inclusion still does not connect or authorize execution
([MCP availability and separate stdio path](mcp-transport.md)).

### Search admitted skill package metadata

In **Settings > Custom content > Skill packages...**, type a native metadata query, choose **All / Runtime unavailable / Runtime available**, then click **Search**. Search covers bundled declared names, IDs and descriptions only, across the admitted catalogue (at most eight packages). Runtime availability is not instruction compatibility; every current bundled package remains invocation-unavailable ([bundled controls](../src/Kora/SkillPackagesView.axaml.cs), [bounded catalogue](../src/Kora.Core/Skills/SkillPackageCatalogue.cs)).

In **Shared profile sources (read only)**, first explicitly **List selected source**, then use **Search** with **All / Instruction-compatible / Instruction-incompatible**. Matching covers admitted declared name, metadata-qualified source ID/name/version identity when the name is valid, and valid declared description, across at most 32 snapshots from that exact source. Missing metadata is not guessed; files/roots, path-fallback IDs, SKILL.md bodies, manifests and helpers are not searched ([query policy](../src/Kora.Application/Skills/SkillCatalogueSearch.cs)).

Queries are literal ordinal-ignore-case substrings: spaces are significant, with no trimming, wildcards, ranges or Unicode normalization. The bound is 256 UTF-16 units / 512 strict UTF-8 bytes; malformed Unicode, controls, directional/format characters and line/paragraph separators are explicitly rejected. Rejection empties results/selection rather than falling back to All. Typing or changing the filter only edits the draft; click Search to apply it. **Clear** restores empty/All without opening another result ([shared query validation](../src/Kora.Core/Context/LiteralMetadataQuery.cs), [native search](../src/Kora/SharedSkillSourcesView.axaml.cs)).

All includes incompatible/unavailable rows. Shared compatibility is structural instruction-only, not harmlessness, trust, runtime qualification or invocation availability. Search/filter never performs a read, recheck, registration change or withdrawal. An exact surviving selection can remain open; exclusion clears private source/identity panes with an explanation and requires explicit result selection. Initial open/list still selects the first package; refresh/source replacement/withdrawal/failure/privacy/ownership/call change/close clears navigation and retires late callbacks. Queries are not saved or indexed, and no model/tool/typed/voice search route is added ([controllers](../src/Kora/SharedSkillSourcesWindowController.cs), [native behavior tests](../tests/Kora.Windows.IntegrationTests/SkillMetadataSearchWindowTests.cs)).

### Inspect shared profile skills locally

Open **Settings > Custom content > Skill packages...**, then **Shared profile sources (read only)**.
Choose **Choose and register profile root (read only)** and select an exact
bounded local directory below your Windows profile, such as `.agents\skills`.
Kora resolves the profile through Windows Known Folder APIs, not environment
variables or a typed/model-supplied profile override. It never scans the whole
profile. Select a registered root and choose **List selected source**.

Review every compatible or unavailable package with its source ID/file,
declared name/version, exact SHA-256 byte digest, immutable inert SKILL.md text,
tool references, additional uninspected entries and reasons.
**Recheck selected revision** labels a changed live revision stale without
changing the displayed old snapshot; list again for a new review.

To stop Kora reading one source, select its registered metadata and choose
**Withdraw local read consent**. Review and confirm the exact source ID,
profile-relative root and directory identity in the native **Unregister source**
confirmation. This removes only Kora's registration and local inspection
snapshots, not your shared files. Existing volatile shared-skill reviews,
enablement and pending reference-read consent are retired before saving the
withdrawal, even if its final receipt is unconfirmed. No execution or grants
are created or transferred; other source registrations remain intact. Even a missing original folder can
be unregistered without reading or restoring it. A changed registration list
requires refreshing and confirming again. Re-registering the path requires a
fresh folder selection and receives a new source ID; old snapshots do not
regain consent. Refreshing or restoring saved registration metadata cannot
revive old reviews. After fresh registration, separately consent to any declared
reference reads, review the complete revision and enable it again. A reference
read already in progress is still joined; its late result cannot restore use.

The narrow reader requires flat YAML `name`, `version` (for example `1.0.0`)
and `description`. Unsupported metadata/YAML, scripts or extra package files,
executable/unknown fenced code and unresolved references remain unavailable,
not silently omitted. Invalid UTF-8 is unavailable without lossy conversion.
Limits are four roots, 32 packages/256 entries/four directory levels per source,
64 KiB per SKILL.md and 1 MiB instruction bytes per source. Links/reparse points,
hard links, path escapes and removed/replaced/busy sources fail closed.

Registration persists only root consent and directory identity in device-local
atomic preferences. Corrupt/unknown saved registrations block discovery; restore
a verified registration file or the original source explicitly. No silent reset,
repair or rebinding occurs. Closing privacy cancels reads and clears the view.
Withdrawal cancels in-flight inspection/recheck and clears text/hex snapshots
immediately; late results cannot redisplay a removed source. A write, read-back,
audit or admission failure does not prove rollback: the removal may already be
saved. Read authority and the view remain closed after an unconfirmed mutation
until **Refresh registrations** freshly observes valid saved state (or the
host's audit/session evidence boundary is recovered). No successful receipt is
claimed on failure.
For the attempted source, refreshing does not revive its old identity in the
current host: retry unregistering any remaining saved metadata, then select the
folder afresh to obtain a new source ID if you want to grant local reading again.

Registration and inspection alone grant no invocation, egress, approval or bundled trust.
Kora never writes the shared source, fetches references, installs dependencies or executes its scripts.
This is not a harmlessness or complete dependency-inventory certification
([inspection contract](../src/Kora.Core/Skills/SharedSkillSnapshot.cs)).

### Reviewed instruction-only shared skill invocation

Owned packages use the separate exact `owned skill` command family. Additive native v2 authoring uses `owned skill tool web-page-get` (or `owned skill tool none` for unchanged v1), and invocation adds `owned skill url: <absolute-url>` and `owned skill review-tool` before separate enablement/preview/confirmation. These commands do not publish, approve a web action or bypass native confirmations by themselves; see [the complete owned operation](owned-skill-authoring.md#author-and-use-one-host-webpageget-skill).

Native v6 adds `owned skill tool read-only-mcp` with literal declaration fields
`owned skill mcp-server: <sha256>`, `owned skill mcp-source-revision: <sha256>`,
`owned skill mcp-tool: <exact-name>` and `owned skill mcp-schema-digest: <sha256>`.
Save/Reopen remain disabled. In an open v6 Use window, `owned skill mcp-options`
lists existing permitted choices; `owned skill mcp-server: <displayed-server-id>`,
`owned skill mcp-account: <displayed-account-id>` and
`owned skill mcp-arguments: <json>` select exact original inputs before the
existing review-tool/enable/review-use/invoke sequence. Nothing automatically
connects or installs; separate native account/schema/read-only mapping/egress
and result-use approvals remain mandatory.
[Complete owned MCP operation](owned-skill-authoring.md#author-and-use-one-exact-read-only-mcp-skill).

The separate `owned skill workflow` family supports the [complete native ordered observation operation](owned-skill-authoring.md#author-and-run-an-ordered-host-observation-workflow): `create <id> <version>`, literal `name:`, `description:`, `definition:`, `validate`, `save`, `list`, `reopen <id> <version>`, `targets`, `next-targets`, `target <session-id>`, and literal `request:`.
Then use `review <id> <version>`, separately `enable`, explicitly `invoke`, independent `approve-step`/`deny-step` while an exact native step review is pending, `status`, `cancel`, or `close`.
Native Save still has two distinct confirmations. Only the six original read-only observations are admitted, without a model, implicit steps, scripts, external effects or partial success ([exact command grammar](../src/Kora.Application/Skills/ObservationWorkflowCommand.cs)).

For a compatible single-file skill with no declared tools, select **Review selected instruction-only use**.
Review its complete inert instructions, source and version, then separately choose **Enable exact reviewed revision**.
Refresh and explicitly select one existing Active conversation, enter your original request, choose **Review exact invocation** and confirm the exact skill/request/target.
Only a retained answer or a truthful unavailable/failure/cancelled outcome completes use
([native controller](../src/Kora/SharedSkillInvocationController.cs), [workflow](../src/Kora.Application/Skills/SharedSkillInvocationWorkflow.cs)).

Typed and current-name activated voice can perform the same review, enablement and confirmation:

```text
Kora, review shared skill concise-review
Kora, shared skill enable
Kora, shared skill targets
Kora, shared skill target <exact displayed Active conversation ID>
Kora, shared skill request <original prose>
Kora, shared skill review invocation
Kora, shared skill confirm invocation
Kora, shared skill close
```

Use **shared skill next targets** for the next bounded metadata page.
The exact case-sensitive skill name resolves only within the explicitly listed native source; use `name from source <displayed source ID>` when source qualification is needed.
No fuzzy match, model selection, reserved alias registration or implicit conversation creation is admitted.
Initial root registration and discovery remain native-only
([command parser](../src/Kora.Application/Skills/SharedSkillInvocationCommand.cs), [source selection](../src/Kora/SharedSkillSourcesView.Invocation.cs)).

Enablement is memory-only, exact-revision, single-use and expires after two minutes.
Close, privacy/control/call/ownership changes, changed registration or stale source revoke the review; restored old bytes do not revive an observed revoked review.
The complete serialized context must fit the existing 32768-byte envelope; nothing is truncated.
The unchanged original request is retained separately from typed untrusted local-only skill evidence; all tools and hosted fallback are denied.
Unqualified local providers truthfully report unavailable, without installation, network fallback or replay
([review lifetime](../src/Kora.Application/Skills/SharedSkillUseReview.cs), [workflow](../src/Kora.Application/Skills/SharedSkillInvocationWorkflow.cs), [host regression tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.SharedSkills.cs)).

### Invoke an instruction-only skill by readable name

Enter `use skill <exact declared readable name>`, optionally prefixed with the current assistant name when typing. Activated voice requires the current-name prefix, for example `Kora, use skill concise-review`. This reserved namespace does not fall through to built-in actions, another source or a model when lookup fails ([parser](../src/Kora.Application/Skills/NamedSkillCommand.cs)).

[Customization metadata discovery](tools-and-built-in-skills.md) remains a separate reviewed operation. Command-like text in a skill name or discovery request does not invoke the other operation or enable a skill. Both routes refuse to replace a pending question or approval; the original question remains visible.

The named-use supporting tab in the expanded workbench initially reads no files and does not open another Kora window ([view](../src/Kora/NamedSkillInvocationView.cs)). Choose **Inspect saved and registered skill files locally (read consent)** to explicitly inspect the bounded owned inventory and every already registered shared source using their existing readers.
This reads complete package files, not reference bodies or unrelated context. Initial shared-root registration remains a separate native operation ([inspection](../src/Kora.Application/Skills/NamedSkillCatalogue.cs)).

Every exact-name match appears as a numbered source-qualified choice, including unavailable kinds or excluded sources. No row is selected automatically, even for a unique match. Choose the readable row and **Review exactly the selected source choice**, or enter `skill choice <displayed number>`.
A number is bound internally to the exact choice set captured when that input arrived; replacement inspection cannot retarget queued input ([choice binding](../src/Kora/NamedSkillInvocationController.cs)).

Names are case-sensitive ordinal text, at most 128 UTF-16 units, without trimming, fuzzy matching or Unicode normalization. Invalid Unicode, control/format characters and line separators are rejected. Owned versions and shared sources never shadow one another.
Tool skills, scripts, executable/native bundled skills and Markdown-reference skills remain on their existing separate routes; selecting an unavailable row never falls back ([candidates](../src/Kora.Application/Skills/NamedSkillCandidates.cs)).

After source selection, review all inert instructions, separately **Enable exact reviewed revision once**, refresh existing Active conversations and explicitly choose one native target. Enter the unchanged original user task, choose **Review exact invocation**, inspect the preview and separately **Confirm exact invocation once**.
Task text is never parsed as another command. A raw source GUID, session GUID or path is not required ([complete controller](../src/Kora/NamedSkillInvocationController.cs)).

The original typed/voice channel survives native choice, task entry and confirmation. Source identity/bytes, read consent, app inclusion, ownership, privacy, call policy and exact Active target remain mandatory. Choices expire after two minutes; canonical source reviews keep their separate one-use expiry.
Changes require fresh inspection/review, never latest-name retargeting ([owned binding](../src/Kora.Application/Skills/NamedSkillChoice.cs)).

Only a genuine retained canonical local-model answer or truthful typed unavailable/failure/cancellation terminal completes use. Lookup/inspection errors invalidate the whole lookup rather than reporting successful empty results; a valid no-match lookup explicitly clarifies.
**Stop, join and close named skill use** or `skill close` cancels and joins actual work. No automatic enablement, grants, hosted fallback or live-provider qualification is added ([native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NamedSkills.cs)).

Hiding/minimizing the workbench or leaving this review clears its source/confirmation body and retires an unconfirmed choice. Inspect and review again after returning. An already separately confirmed invocation remains owned through physical completion; its actual retained answer stays in the exact original conversation and is not republished into the restored old review. Hiding is not Stop ([hosted regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NamedSkillWorkbench.cs)).

### Reviewed one-tool shared skill invocation

This is a separate operation from instruction-only use. It supports a registered, single-file declarative `SKILL.md` that declares only `allowed-tools: network.get_web_page`. Scripts, additional files, unresolved references and other tool declarations remain unavailable. Kora does not supply a new bundled page skill; choose and review your own compatible source explicitly ([host workflow](../src/Kora.Application/Skills/ReviewedToolSkillInvocationWorkflow.cs)).

In the shared-source inspector, select **Review selected one-tool use**. Refresh existing Active conversations and select exactly one target. Enter the unchanged original request, the first explicit public page URL and optionally a distinct second URL. Choose **Review exact target and tool revision**, inspect the finite sources and budgets, separately enable that revision, then **Review exact invocation** and confirm. Loading instructions or enabling a revision is not page permission ([review controller](../src/Kora/SharedSkillInvocationController.ToolSkills.cs)).

Typed input and current-name activated voice use the distinct `tool skill` commands:

```text
Kora, review tool skill <exact listed declarative skill name>
Kora, tool skill targets
Kora, tool skill target <exact displayed Active conversation ID>
Kora, tool skill address https://example.com/
Kora, tool skill second address https://example.net/
Kora, tool skill request <unchanged original prose>
Kora, tool skill review tool revision
Kora, tool skill enable
Kora, tool skill review invocation
Kora, tool skill confirm invocation
Kora, tool skill close
```

Omit the second-address command for existing one-source use; **tool skill clear second address** removes it. Use **tool skill next targets** for the next metadata page. Typed/current-name activated voice share the exact route; changing input, either URL, target or channel requires fresh review and enablement. Registration and source discovery remain native-only ([routing](../src/Kora.Application/Skills/SharedSkillInvocationCommand.cs), [input revocation](../src/Kora/SharedSkillInvocationController.cs)).

The host admits one call per explicit destination, at most two calls and three serial model rounds. Each call needs a current exact-destination permission grant. A matching This session/Always grant is reused; otherwise review and approve Once, This session or Always, or cancel in the native approval window. A skill or model cannot approve it. Both actual inert page observations are required before a two-source comparison can succeed in the original conversation ([finite scope](../src/Kora.Core/Network/LocalWebPageScope.cs), [canonical action reuse](../src/Kora.Application/Network/LocalWebPageWorkflow.cs)).

The preview shows inclusive cumulative input/output UTF-8 byte limits, the per-page inert result limit and the 15-second turn deadline. There are no extra destinations, third calls or hidden retries. Missing/failed sources produce no comparison answer; expired or revoked terminal authority can leave the exact retained request unconfirmed for inspection. **Stop and close reviewed use** cancels and joins actual owned work; cancellation requested is not immediate resource completion ([retained consumer](../src/Kora.Application/Hosting/SessionConversationService.ToolSkills.cs), [lifecycle](../src/Kora/SharedSkillInvocationController.cs)).

The exact source/revision/digest, original channel, target and enablement must stay current. The review expires after two minutes and is single-use; privacy, ownership, source or target changes revoke it. The existing model byte limits and 15-second turn deadline apply. No script, MCP, agent or hosted disclosure is admitted. An unqualified local model remains explicitly unavailable; no automatic fallback or replay is attempted ([retention boundary](../src/Kora.Application/Hosting/SessionConversationService.ToolSkills.cs)).

**What “run” means**

Kora sends the current request and the exact selected bundled instructions
only to the configured local model. The artifact is source- and
version-qualified, and it remains selected if Kora asks a clarification
question.

Selecting an artifact does **not** run its embedded PowerShell, approve a
protected operation, create a grant, or mean an action succeeded. If the model
proposes a registered action, Kora still applies the ordinary host validation,
approval, privacy, audit, and execution rules. The current embedded
session-control scripts remain inspection-only.
