# Architecture and Delivery Decision Register

Status: accepted decisions and unresolved choices. Dated implementation/proof
notes are evidence for their exact scope, not current availability; the
[roadmap](Implementation_Roadmap.md#current-delivery) owns delivery status.

Related: [MVP Scope](MVP_Scope.md), [Architecture](Architecture.md), [Acceptance Criteria](Acceptance_Criteria.md).

The [Implementation Status and Delivery Roadmap](Implementation_Roadmap.md)
is the source-backed delivery baseline. It separates accepted direction from
implemented behavior and required proof, and assigns dependencies/priority to
remaining work without closing the decisions below.

This register records accepted product/UX direction separately from unresolved technical choices and implementation evidence that can block or materially change delivery.
The named owner is a role until an individual is assigned.
A decision is not complete because an implementation was started; its evidence and affected documents must be updated together.
An Accepted direction status records the agreed behavior, not completed contracts, tested enforcement, or release readiness. Remaining schema/integration/proof work stays open until its acceptance evidence passes.

## Index user-provided knowledge in place - 2027-01-01

**Accepted direction, not availability.** "Knowledge sources should not be a copy. Kora should index them in place. Kora cannot copy them because they may be very large." Only user-provided roots are eligible. Register and index originals without retaining documents or extracted text. Existing saved copies stay under their [current update controls](#keep-registered-knowledge-sources-up-to-date---2026-12-31); no migration, automatic conversion or deletion. Users add indexed sources separately with fresh consent.

After the volatile foundation, the index may retain protected local search terms and file locations only; remove derived entries on access loss, turn-off or removal. Offer a per-folder choice to keep the index current on this PC while Kora runs. Each conversation request still confirms its search scope.

"Knowledge is to be made available to hosted models as well. This is up to the permissions and tools being enabled." Both on-device and explicitly admitted hosted models are eventual consumers of the same host-owned retrieval. This does not waive the existing source-specific excerpt/destination review or physical-send admission, grant a tool, or let registration authorize model use. No automatic corpus injection or hosted fallback.

See the [staged contract and open engineering gates](File_And_Folder_Ingestion.md#in-place-knowledge-indexing) and [current help](../docs/knowledge-sources.md).

## Windows lock stops only voice - 2027-01-01

**Accepted.** Locking Windows isn't a Kora privacy control. Whoever can unlock
the Windows session owns its windows. On lock, disconnect or an unknown session
state, Kora closes microphone capture, clears buffered audio and stops speech.
It leaves every window, its content, unsent text and pending work as they were.
**Always show** and an open Workbench therefore stay visible across lock
(product owner, 2027-01-01).

A normal unlock restores previously enabled listening and push-to-talk without
Show Kora. Disconnected and unknown sessions still need **Enable listening**.
Desktop-owner loss, audit failure and explicit privacy actions keep their
existing closure. Presented sessions, open details and unsent text stay
readable while Windows isn't unlocked; new input, voice, tools and new
pop-up output wait for unlock.

## One document panel for session Details and Customizations - 2026-12-31

**Accepted.** Session Details and the Customizations (components) document
view use one shared document panel, as originally intended. It has an
optional file list and file tabs. There is one implementation; neither surface
keeps its own copy of the reader or editor controls.

- **Header.** One line with the item name, its state labels, one main action
  and a **…** menu. Actions that can't be used are hidden, not disabled.
- **Customizations.** A read-only item shows one plain-English line saying why,
  plus **Create Kora adaptation** where supported. A single-file item has no file
  list. A multi-file item uses file tabs; **Add file**, **Rename file** and
  **Remove file** are in the tab menu or **…**, and only for editable items.
- **Find and Go to line.** Find stays hidden until Ctrl+F, then opens as a bar
  at the top right of the document. Ctrl+G opens Go to line. Esc closes either.
  The document has no box around it.
- **Save and size.** Save and the byte count show only while editing. They
  don't show for an item that isn't being edited, even near the size limit
  (product owner, 2026-12-31).
- **Reviews.** A required review or recovery shows as a banner above the
  document. Optional reviews are in **…**. Review, approval, disclosure and
  copy authority are unchanged; moving a control doesn't approve anything.
- **Ask Kora.** Hidden for read-only items. For editable items it's a one-line
  box at the bottom that grows as you type. The existing local disclosure
  review is unchanged.
- **Narrow windows.** Below 1000 units the list collapses and Details replaces
  the document. F6 moves between the visible panes.
- **Details button.** In Customizations, the title-bar panel button shows and
  hides a Details pane on the right for the selected item: source, registration,
  reviews and Ask Kora. In sessions it stays hide-only, because reopening a
  private session document needs its exact link or `show details` to check
  access again.

Privacy, ownership, unsaved-draft, review and audit behavior are unchanged.
See [the shared document panel](UI_Workspace_And_Windows.md#shared-document-panel---2026-12-31).

## Keep registered knowledge sources up to date - 2026-12-31

**Accepted.** Show the knowledge source inventory when its private management
page opens and keep it up to date. Existing and new enabled registrations
tell Kora which local folders to follow; maintaining a private copy is not a separate user task.
Respond to changes, including new and removed files, inside the same physical
root and registered subfolder scope without a new review for each change.

Use bounded directory notifications as hints, not as file or read authority.
Keep the existing access, format and capture limits, private storage, answer
revocation, independent retention, and explicit consent for use in an answer.
Pause automatic work when the private host is unavailable or a protected call
is active. A failed update keeps the old copy on disk but unavailable for use;
show the reason and recovery. Turning a source off or removing it stops
automatic updates. Never follow a replacement root or alter the originals.
See [the refresh contract](File_And_Folder_Ingestion.md#source-identity-snapshot-and-refresh)
and [the user guide](../docs/knowledge-sources.md#keep-a-source-up-to-date).

## Manage historical conversations and stop on Mark done - 2026-12-29

**Accepted.** A deliberate native **Mark done** stops the exact current answer
and cancels the captured waiting messages in that session without another
prompt. Keep their text and truthful cancellation history. Restore never sends
them. Do not apply that stop to browsing, commands, Restore, Delete or retention.
Keep the independent clear and deletion reviews.

This supersedes the earlier timeout restriction for explicit session management.
[Verified historical turns](Security_Data_Flows.md#native-history-retry-boundaries)
do not require a retry before Done, Restore or reviewed deletion, including in
reopened sessions. This is not evidence of task success or permission to execute.
See [the interaction contract](Interaction_And_Sessions.md) and
[native lifecycle regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NativeRetry.cs).

## Explicit Done and Restore after verified timeouts - 2026-12-27

**Superseded for explicit session management by the [December 29 decision](#manage-historical-conversations-and-stop-on-mark-done---2026-12-29).** Do not require a retry to mark a session Done or restore it
when the original timed-out request has a verified record that all its work
ended and no consequential action was dispatched. This applies only to
explicit lifecycle changes, not new requests, retry, deletion or retention.
Keep the original timeout, Unknown outcome and audit. Do not replay the
request, revive permissions or abandon other work. Missing evidence,
including older timeouts without a complete record, still blocks the change.

See the [proof boundary](Security_Data_Flows.md#native-history-retry-boundaries)
and [SQLite lifecycle regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NativeRetry.cs).

## Keep unsent text through Done and Restore - 2026-12-27

**Accepted.** Ordinary unsent text is not a reason to block or confirm **Mark
done** or **Restore session**. Keep the exact text with its conversation.
Done is read-only. Restore makes the text editable again without sending it,
replaying work or reviving permissions. Other conversations, including any
automatically selected replacement, keep their own input.

The [close and exit rule](#unsent-text-survives-closing-kora---2026-12-03)
still applies while Done. Changing lifecycle does not save text early. Existing
privacy, retention, deletion, uncertain-send and live-work protections and
original-channel reviews still apply. See the [interaction contract](Interaction_And_Sessions.md#session-local-unsent-input-and-legacy-compatibility---2026-10-21)
and [route regressions](../tests/Kora.Windows.IntegrationTests/SessionComposerLifecycleTests.cs).

## Short ordinary delete question - 2026-12-27

The product owner found the ordinary delete question too verbose ("They just
want the session gone") and chose the barest form, with no unsent-message
warning.

- A delete review opened from a session's **Delete session** icon or
  **Delete session...** menu shows only `Delete "name"? You can't undo this.`
  with **Cancel** (initially focused) and **Delete**. Escape cancels. It shows
  no inventory, retention text or unsent-message warning.
- End-user Help ([Sessions](../docs/sessions-window.md#what-deleting-a-session-removes-and-keeps))
  discloses what deletion removes, independent retention, exports, provider
  copies and the lack of forensic erasure.
- The exact typed/voice `review session disposition` review, spoken readback,
  typed confirmation and the separate stop-and-delete review are unchanged.
  Exact target revalidation, single-use preview and audit are unchanged.

[Interaction and sessions](Interaction_And_Sessions.md) owns the contract;
[SessionsViewModel.SessionLifecycle](../src/Kora/SessionsViewModel.SessionLifecycle.cs)
selects the ordinary presentation.

## Scheduled sessions and missed replies - 2026-12-27

**Accepted direction, not a claim of availability or qualification.** Under [product admission](MVP_Scope.md#feature-admission), let users schedule permissioned conversations and recover missed output from any session. For example, schedule a daily 3 am build report, then ask "What did I miss?" and "Why did they fail?" without creating a second chat.

Only the host can claim a due occurrence once, establish session authority, protect output while locked and route a reply back to the right work. The build query itself belongs to an admitted tool, skill or MCP integration under the [placement rule](Extensibility.md#placement-rule). This does not reinstate timer utilities or the retired fixed-job queue.

The smallest useful path is to review and save one prompt, time and model, start an independent session, and recover the actual result or reason it could not run. Recurrence uses the same [scheduled session contract](Work_Management.md#scheduled-sessions) and [unattended authority](Security_Data_Flows.md#scheduled-session-authority).

Acceptance requires both [session-owned attention](Proactive_Interaction.md#session-owned-attention) and [implicit handoff](Interaction_And_Sessions.md#transient-management-interactions): prove no duplicate dispatch, locked disclosure, inferred acknowledgement, grant transfer or extra visible management chat. A saved schedule, a timer callback or successful speech alone proves none of these.

## Interrupted-run recovery is automatic - 2026-12-17

The product owner requested automated recovery "without the user even having to
know about it" and chose no fence for any unverifiable earlier effect, including
an unconfirmed setup installer.

- After an interrupted run, every build starts normally once it owns the
  instance mutexes. The restricted Settings recovery mode, its notice and its
  pauses on listening, requests, tools, setup, handoff and retention are removed.
- The earlier owner is classified, its validated marker is replaced with a fresh
  one, and one typed `instance.recovery` audit records `Succeeded` only when a
  Debug record proves a dead owner with no outstanding external work; otherwise
  the outcome is `Unknown`. Normal no-replay task recovery then records
  Interrupted/Unknown work. Nothing is replayed, resumed or marked complete.
- Live owners, unknown process lifetime, malformed/inaccessible evidence and
  installer reservations still fail startup explicitly. Ownership, consent,
  permission and action admission are unchanged.

This supersedes the restricted-recovery behaviour in
[Instance coordination](Instance_Coordination.md). The
[continuity owner](../src/Kora.Windows/Coordination/OwnerContinuity.cs) performs
classification; [Program](../src/Kora/Program.cs) writes the audit.

## Native model selection confirms this chat's online processing - 2026-12-13

The product owner requested removing the extra online-model confirmation after
choosing a model and explicitly approved including earlier messages.

- Deliberate native model-row activation or detail-view **Apply** is the exact
  chat's online-processing decision. It commits the selected model and eligible
  earlier USER-history authorization together, without a second prompt.
- Service/model/options identity remains visible. Selection sends nothing,
  preserves the conversation and unsent message, and changes no app default.
  Future sends may include eligible earlier USER messages previously processed
  locally; local/unknown-source ASSISTANT answers and protected sources remain
  excluded.
- Reuse the host-issued typed proposal and audited atomic writer with existing
  private ownership, session/selection, account/model/catalogue, live policy and
  execution-setting fences. Unknown or independent restrictions remain closed.
  Automatic initial preparation cannot grant processing authorization.
- Physical-send checks, audit, admitted-turn provenance and original-channel
  voice/typed review and confirmation are unchanged.

This supersedes only the native inline Use/Cancel step in the
[2026-12-12 decision](#switch-models-within-an-existing-session---2026-12-12).
The [native choice owner](../src/Kora/SessionsViewModel.ChatChoices.cs) consumes
the existing typed proposal immediately; the durable processing format is unchanged.

## Supported on-device thinking defaults - 2026-12-12

The product owner chose supported model-default thinking instead of forcing it
off, and approved upgrading verified legacy forced-Off selections.

- Ordinary on-device conversations omit `think` for **Model default**, leaving
  the model/server default authoritative. This is not universal `think=true`;
  nonthinking models remain valid. Explicit **Off** still sends literal false.
- Separate reasoning is validated and charged but never becomes an answer,
  speech, durable conversation history or diagnostic/audit content. Native
  tool/question continuations may replay it only inside the same revocable
  model/turn's volatile buffers. Existing limits and physical joins remain.
- The current Windows receipt may reconstruct only the closed old Off-only
  model binding from the same account, exact model and installed digest. An
  exact schema-2 match permits an audited atomic upgrade during eligible
  visible native preparation. App defaults upgrade first; session overrides
  preserve inheritance and independent hosted-processing authorization.
- Schema-1 choices have no digest proof and remain unchanged. New-definition
  Off choices, changed models/accounts and unknown evidence never migrate.
  Uncertain writes remain held; parsers and background refresh never migrate.
- Strict skill/agent/authoring profiles remain explicit Off. Selecting Model
  default does not silently substitute Off for those operations or enable them.

See [native implementation](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.Sdk.cs),
[receipt proof](../src/Kora.Windows/Dependencies/WindowsOllamaModelSource.cs) and
[audited configuration](../src/Kora.Application/Configuration/ProviderProfileConfigurationService.cs).

## Switch models within an existing session - 2026-12-12

The product owner requested switching models within an existing session and
explicitly chose: **"Yes—confirm inline, then allow eligible earlier user messages"**.

- An explicit online-model choice can lift that session's seeded LocalOnly or
  LocalFirst default after an inline review naming the service, model, options,
  this-chat scope and history effect, with deliberate Use and Cancel actions.
  No new window, automatic send or app-default change is introduced.
- Future sends may include eligible earlier original USER messages, including
  messages previously processed locally, under the existing bounded hosted
  history contract. Local/unknown-source ASSISTANT answers and protected sources
  remain excluded. Selection itself transmits no conversation content.
- Persist the processing decision separately from copyable desired overrides,
  atomically with the model through the existing audited session writer.
  Sparse copying preserves destination processing; automatic preparation cannot
  authorize expanded processing. Legacy sessions gain no authorization.
- Admitted turns retain their captured model; later admissions use the new
  choice. Global off switches, independent host policy, account/model binding,
  private ownership, lifecycle, permissions, source and physical-send authority
  remain enforced. Unknown writes stay held, without automatic retry.
- Typed and voice changes keep original-channel review/confirmation and call
  restrictions. Model metadata remains cached; this operation adds no refresh
  scheduling, sign-in or provider enablement.

Implementation is covered by the [provider workflow](../src/Kora.Application/Configuration/SessionProviderProfileConfigurationService.NativePick.cs),
[native choice owner](../src/Kora/SessionsViewModel.ChatChoices.cs) and
[atomic store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ProviderProfiles.cs).
Deterministic tests are implementation evidence, not live provider qualification.

## Window and session terminology, and Escape hides Kora - 2026-12-07

The product owner approved consistent names for the existing presentation:

- The small window is the **Chat window**. The large window is the
  **Workbench**. Title-bar actions say **Open the workbench** and
  **Switch to the chat window**. These are two presentations of the same
  owned window, not new windows or independent conversations.
- A conversation is always a **session**: **New session**, **More session
  actions**, and **this session's model**. **Chat window** is the only
  user-facing use of “chat”; narrow-layout return actions say **Conversation**.
  Existing code identifiers, AutomationIds, setting IDs and stored values
  remain compatible.
- **Escape hides Kora** is an inline Settings dropdown with **Never**
  (default), **Chat window**, **Workbench**, and **Both**. Only otherwise
  unhandled Escape in the selected presentation hides Kora. Control-owned
  Escape still closes a menu/dropdown or performs its existing local action.
  Hiding does not cancel work or discard unsent session text. The setting
  has the standard cog actions to reset and copy its ID.
- **Keep responses on top** retains its values and default, with option
  labels **Never**, **Chat window only**, **Workbench only**, and **Always**.

This is host-owned presentation and device-local preference behavior, not a
tool or extension. Existing privacy, admission, audit and dismissal rules
remain authoritative. See [window behavior](UI_Workspace_And_Windows.md) and
the [settings reference](../docs/settings-appearance-and-voice.md).

## Listening survives an assistant rename - 2026-12-07

The product owner decided that renaming the assistant must not make the user
turn listening on again. A rename still closes the old-name capture and confirms
it has stopped before the new name is saved, so no command heard under the old
name can run. If listening was on before the rename, Kora then turns it back on
through the same readiness path as startup: existing voice consent, microphone
permission and privacy, call policy, an unlocked session and any explicit
**Stop listening** hold all still apply, and the microphone stays closed until
the next push-to-talk. If listening was off, a rename never turns it on
([rename](../src/Kora.Application/ViewModels/MainViewModel.AssistantNameConfiguration.cs),
[regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.cs)).
This matches the existing [acceptance criterion](Acceptance_Criteria.md) and
replaces the earlier rule that listening stayed off until **Enable listening**.

## Provider defaults filled in when a model is chosen - 2026-12-07

During a live check of the model picker the product owner approved this change
to [D11](#per-provider-model-selection---2026-12-04-d11):

- **Fill in provider defaults.** When a model is chosen in Settings, Providers
  or in the chat window's model picker, Kora fills in any thinking level or
  conversation size not yet chosen with that service's provider default, such
  as Copilot's **Provider default (Medium)**, so the complete choice saves
  straight away. Settings then shows the saved model with its options, so a
  different option can still be chosen.
- **No invented values.** A saved option is kept while the chosen model still
  offers it. Only an option the service marks as its default is filled in; a
  service that offers several options without a default, such as Claude effort
  levels, still asks the user to choose. Nothing that isn't offered is
  substituted.
- **Settings page results.** Actions on the Providers page show their result in
  the page instead of a machine-readable result card, and show a plain message
  only when a change is refused or fails. Typed commands keep their exact
  machine-readable output.

This replaces the earlier rule that a Settings model choice saved only after
every option was chosen explicitly. It changes no sign-in, runtime, tool or
transmission admission. See
[filled-in provider defaults](Model_Providers_Memory_And_Knowledge.md#delivered-bounded-app-provider-profile-configuration)
and the [app-default settings](User_Configuration.md#delivered-app-default-provider-profiles).

## In-app Copilot CLI setup and sign-in - 2026-12-07

During a live sign-in check the product owner asked for GitHub Copilot setup to
be seamless inside Kora, and approved these choices:

- **CLI install/update:** Settings, Providers and the Readiness card show the
  Copilot CLI state and offer one confirmed, audited action. A missing CLI is
  installed per user with winget; an older verified CLI updates itself with
  `copilot update stable` ("self-only"), because winget refuses to upgrade a
  folder the CLI has updated. Nothing installs or updates without the user's
  click, and the result is re-verified before use.
- **Sign-in in place:** **Sign in with GitHub** starts the device flow directly
  in Settings, copies the code, opens GitHub and shows numbered steps (check CLI,
  install latest CLI, sign in, finish setup). No separate pane and no
  "Get a new code" button.
- **Enterprise Managed Users:** `handle_shortcode` logins are accepted.
- **Setup network boundary ("log-then-allow", "allow-meta"):** account setup
  forwards only read-only HTTPS `GET` requests for `/meta` and `/models` on
  Copilot API hosts, which the current CLI needs to list models. Every other
  request is refused and logged with only its method, host and an
  identifier-free route template, so any further endpoint needs a new decision.

[Runtime discovery](Runtime_Provider_Feasibility.md#device-flow-sign-in-and-runtime-discovery---2026-12-03)
and the [user guide](../docs/copilot-requests.md) own the details.

## Copilot turn startup reads - 2026-12-29

The product owner approved the same constrained Copilot service metadata and
model catalogue reads used in setup for an explicitly user-initiated hosted
turn. This is separate from setup and does not authorize background activity
or model content. The [startup boundary](Security_Data_Flows.md#copilot-turn-startup)
closes and joins before inference. Exact per-send checks and audit remain
mandatory. This decision does not authorize replay or live provider testing.

## Copilot plan-specific inference origins - 2026-12-30

The product owner confirmed that choosing GitHub Copilot and sending the supplied
context covers the verified SDK's [plan-specific route](https://docs.github.com/en/copilot/how-tos/administer-copilot/manage-for-organization/manage-access/manage-network-access)
for the signed-in account, without another disclosure prompt. In addition to
`api.githubcopilot.com`, the exact hosts `api.individual.githubcopilot.com`,
`api.business.githubcopilot.com` and `api.enterprise.githubcopilot.com` are
approved for the same HTTPS POST paths `/chat/completions` and `/responses`.

This is a separate inference decision, not authority derived from catalogue
access. No wildcard, redirect, endpoint rewrite, account substitution or
automatic replay is authorized. Preserve [per-send checks and audit](Security_Data_Flows.md#copilot-turn-startup)
for the exact SDK-selected destination, profile, session and final request.

## Voice call activation and remaining native boundaries - 2026-12-06 (voice D14)

The product owner approved these pass-36 sweep decisions and clarified the
call activation setting as **gate-all**:

- **Call voice activation:** add the device-local **Allow voice to enable call
  voice activation**, default Off, changed only by a native Calls click. It has
  no voice/model or registered-setting route. Off refuses every voice-on
  proposal, including the existing `set settings.calls.input.voice-activation to On` /
  `confirm settings.calls.input.voice-activation` route even with Calls open. On permits the
  route without the native Calls surface, after a complete privacy readback
  that call audio may be captured while Kora listens during calls and a separate
  confirmation. Voice-off and native activation controls remain available.
  Protected calls still refuse new relaxations; listening consent, holds and
  spoken-approval preferences are unchanged
  ([preference](../src/Kora.Application/Configuration/LocalCallVoiceActivationVoiceEnablementPreferences.cs),
  [voice gate](../src/Kora.Application/ViewModels/MainViewModel.InCallFeedback.cs)).
- **Credential entry:** keep typed/native only. Secrets are never spoken or
  transcribed ([data-flow policy](Security_Data_Flows.md)).
- **GitHub exception report lookup:** add a voice review with an `api.github.com`
  disclosure readback and separate confirmation, following maintenance
  Check/Open review. This records admission, not implementation evidence.
- **Sweep triage:** continue checking the twelve gate groups and admit one
  bounded candidate per actual gap; unused capacity is not product approval.

## Script filesystem access grants - 2026-12-05 (D12)

The product owner asked how filesystem permissions work when a script needs a
file or folder: "The user needs the opportunity to grant never, once, this
session or always for the permission. They should also be able to apply that
for the specified path, parent folder of the path or specify another path."
Another path is chosen in a folder dialog that opens at the parent directory
for a file request, or at the requested directory for a folder request.
On 2026-12-05 the owner decided:

1. **Deny and Never allow.** Offer both a one-time **Deny**, with the existing
   reject semantics that suppress the identical request for the session, and a
   persistent **Never allow** deny rule.
2. **Another folder must cover the request.** The picked folder must be the
   requested path or one of its ancestors. Otherwise the card stays open with an
   explanation, because the answer must cover the current request.
3. **Per-script subject.** Allow rules bind the skill and its exact script-set
   identity; a script content change revokes them under the existing rule.
   Never allow rules bind the skill and source only and persist across script
   revisions: a restriction adds no authority, and dropping it on a byte change
   would let a script escape the restriction by changing itself.
4. **Broad roots and protected resources.** Drive roots, the user profile root,
   Windows, Program Files, system folders and other users' profiles can be
   allowed Once only. Kora's protected resources under
   [Application Integrity](Security_Data_Flows.md#application-integrity-and-no-self-modification)
   are never grantable at any level.
5. **Host-brokered handles.** The contained worker has no ambient file access.
   It asks through the authenticated script bridge; the host evaluates the
   rules, opens the file or folder itself, verifies the final path against the
   scope and releases the handle. Revocation stops new handles; issued handles
   stay usable until closed, and Kora says so. Scripts in an ambient or
   trusted-user profile get no card, because the grant cannot be enforced.

The [design](Security_Data_Flows.md#script-filesystem-access-grants---2026-12-05)
applies these decisions. The proposed design was refined against source:

- **Model review** does not call the reviewer for file access; a missing rule
  shows the card, as in Review all.
- **Approve all** admits only the exact requested path for that one request,
  with a typed audit, and creates no rule. Broad-root requests still show the
  Once-only card.
- **Volume identity** uses the volume GUID from the final path of the opened
  handle, for every volume rather than only removable ones.
- **Arming:** no shared 500 ms arming helper existed in source, so the card's
  view model implements the existing design rule with an injected clock.

Rejected alternatives: binding rules to drive letters (a different volume could
reuse the letter); string-prefix path checks (`C:\Data2` would match `C:\Data`);
revoking Never allow on script change (a script could shed the restriction);
offering a card to ambient-profile scripts (the grant would be advisory only).

Residual risks: an issued handle outlives revocation until closed; case-sensitive
NTFS directories are matched case-insensitively, so two names differing only in
case share an exact-file rule; and a legitimately updated script stays
restricted by an old Never allow rule until the user removes it.
Reconsider before admitting ambient execution, network or UNC locations, or
any automatic folder-scope grant.

This decision enables no script execution. General user and imported scripts
remain [R27](Implementation_Roadmap.md#optional-and-deferred-work) and the
contained worker is unqualified, so script file access stays unavailable at
runtime under the [I/E/Q policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy).

**Contained bridge implementation increment - 2026-12-06.** The model-script
host can consume a separately admitted contained-process profile, reuse the
existing AppContainer launcher and run its same ConstrainedLanguage bootstrap.
The host's private inherited streams carry nonce-bound, ordered file requests.
The host registers the script and run, evaluates D12 rules and executes bounded
operations through broker-held native handles; the interpreter receives results,
not native handles. This does not admit the ambient runner or reuse fixed-skill
runtime preparation as arbitrary-script containment evidence.
Production contained-script admission remains unavailable. The ambient route
keeps refusing filesystem operations, and fixed skills keep their existing D13
worker. See the [owning bridge contract](Security_Data_Flows.md#script-filesystem-access-grants---2026-12-05).

## Customization switch means use when asked - 2026-12-04

The product owner decided how customization items (instructions, prompts, skills,
agents) are permitted. Today every use starts with an explicit user request:
running a prompt or skill, choosing a model-suggested agent, or picking
instructions for a conversation. Kora selects none of them on its own.

- **Switch on means use when asked.** A file-backed item that is not switched off
  is used whenever the user asks for it by name, from the list or by activated
  voice; the request is the permission for that use. Switch off means never.
  This retires the per-version review gate for folder items: a file changed
  outside Kora is no longer silently unusable while its switch shows on.
- **Changed outside Kora** is shown under an item whose primary content differs
  from the version last turned on or saved in Kora. It reports, never authorizes;
  turning the item off and on or saving it in Kora records the current version.
- **Saving in Kora keeps the switch.** A save no longer turns the item off.
  MCP servers stay excluded after a save until their separate inclusion control.
- **Actions keep their own approval.** MCP connections and tool calls, web pages,
  screen, clipboard and script reviews are unchanged; an item's switch grants none
  of them ([use policy](../src/Kora.Application/Configuration/ArtifactUsePreferences.cs),
  [catalogue](../src/Kora.Core/ArtifactInvocation/ArtifactCatalogue.cs)).
- **Deferred:** an Ask first time / Always allow / Never permission (with use-time
  Never, Allow once, Allow in this session, Always allow choices and a non-blocking
  offer after an explicit request) is agreed for when Kora starts choosing items
  itself. Its starting permissions are Ask first time for built-in and folder
  items and Always allow for items created in Kora.
- **Kora's own instructions and prompts follow the switch too.** The separate
  instruction and prompt editor and its **Review use** and **Disable** controls are
  removed; these items are edited in Customizations like every other item. A saved
  item that is switched on is used when asked; switching it off stops new use and
  answers already using it. Kora still doesn't use an item while a save of it is
  being written, or while a rename of it is unfinished
  ([revision catalogue](../src/Kora.Application/Definitions/InstructionRevisionCatalogue.cs)).
- **The Skill packages window is removed.** Built-in skills are listed on the
  Customizations **Skills** type with **Run** and **Run again in the last session**;
  shared profile skills keep their read-only review window.
- **PowerShell setup** stays in **Settings > Readiness**, with Install moved into
  each dependency's cog menu and Refresh into the page cog.

## Development Preview removed - 2026-12-04

The product owner removed the Development Preview so every build behaves like
the shipped product.

- **Claude is available in every build.** Account sign-in and sending work
  without a preview opt-in. The existing per-send checks (each send revalidated
  against current authority), the account approval and credential binding,
  egress checks and audit records are unchanged. The branch also decided the
  API key is kept until the user signs out, not for one hour, survives restarts,
  is deleted by **Sign out of Claude** and fails closed when it can't be read.
  *Main's [persistent provider sign-in decision](#persistent-provider-sign-in---2026-12-03)
  applies:* Claude uses the saved API key in Windows Credential Manager, which
  already keeps it until sign-out; the one-hour approval source and the
  branch's separate per-user protected key file are not used.
- **Claude reconnects when the user sends.** When the user sends with Claude
  selected and a saved key, but there is no live connection (after a restart or
  privacy closure) or the model list is out of date, Kora reads the model list
  again as part of that send. If the reconnect fails, nothing is sent and Kora
  says so plainly. There is no background or startup refresh, and an unchanged
  model list keeps the same revision so a saved Claude profile still matches.
  *Main's [persistent provider sign-in decision](#persistent-provider-sign-in---2026-12-03)
  applies:* its stored-key use already authenticates with the saved key when a
  request needs the Claude model list, with content-derived catalogue revisions,
  so the branch's separate send-time reconnect is not used.
- **Local model answers are available in every build**, even though no model has
  passed Kora's answer-quality checks. **Full answer** labels each on-device
  answer "Answered by the on-device model; check important facts." The host's request
  bounds, cancellation, runtime and model identity health checks and the absence
  of any automatic remote fallback are unchanged. Answer quality is tracked, not
  an availability gate ([model source](../src/Kora.Windows/Dependencies/WindowsOllamaModelSource.cs)).
- **Installed-model choice.** The models installed in the running Ollama are
  listed and one is chosen to answer. The Readiness download stays qwen3:1.7b.
  Listing never downloads or starts a model. *The
  [per-provider model selection decision (D11)](#per-provider-model-selection---2026-12-04-d11)
  applies:* the installed models are the on-device service's catalogue and are
  chosen through its default model or the chat's model picker, not a separate
  Settings > Models choice.
- **Removed:** the preview opt-in window and its Settings notice, the preview
  admission and lease, the `KoraDevelopmentPreview` build property and
  `KORA_DEVELOPMENT_PREVIEW` constant, `eng/Publish-DevelopmentPreview.ps1`,
  `eng/Test-DevelopmentPreview.ps1`, the Development Preview workflow, the
  local-model qualification evidence, release authority and evaluation/admission
  reviews, and the bundled runtime prepare/verify/forget registration.
- **Script skills move to the Stage 2 Kora script host.** It will offer
  Never / Once / Session / Always permissions on files, programs and web
  addresses, run scripts in a restricted PowerShell session, and use no
  AppContainer and no runtime fingerprint. Until then built-in script skills stay
  unavailable. Superseded by [Kora script host](#kora-script-host---2026-12-04),
  which implements it.

## Kora script host - 2026-12-04

The product owner decided that scripts run through a Kora-owned script host
instead of an AppContainer, with no runtime "prepare" or fingerprint step. Built-in
skills use it, and scripts the model writes and the user agrees to run use the
same route (Stage 2b, below).

*Main's [script filesystem access grants decision (D12)](#script-filesystem-access-grants---2026-12-05-d12)
applies to files and folders (product owner, 2026-12-05):* this host runs PowerShell
with the user's own Windows access, so under D12 it is an ambient runner and a file
or folder grant couldn't be enforced. Scripts run by the Kora host have no file or
folder access until a contained runner exists. The file and folder commands keep
their names and parameters but always refuse with "Scripts can't use files or
folders yet. Kora needs a locked-down runner first.", without a permission card,
and the pre-run review lists only programs, websites and Kora actions. The
branch's File and Folder grant kinds and folder-covers-contents grants are not
used; D12's `FileAccess` rules and `file_access_rules` storage are the only file
grants. Programs and websites follow this entry's permissions, including the
**Never** scope. The built-in Lock, Shut down and Restart skills use no files and
are unaffected.

*Main's [ordinary capability admission decision (D13)](#ordinary-capability-admission---2026-12-05-d13)
applies to built-in skills (product owner, 2026-12-05):* built-in Lock, Shut down
and Restart keep D13's contained AppContainer worker, prepared runtime
registration (Prepare, Verify and Forget in the Settings > Readiness PowerShell
card's cog menu, with in-place confirmation), runtime setup review, per-package
grants and spoken runtime review. The Kora script host now runs only scripts a
model writes, still under D12 with no file or folder access; programs and
websites ask as below. Where the bullets below say built-in skills use the host,
or list the AppContainer worker as removed, D13 applies instead.

- **Runtime.** The PowerShell 7 that **Settings > Readiness** reports as working
  ([locator](../src/Kora.Windows/Dependencies/WindowsPowerShellSetupService.cs)).
  If it isn't ready, the run is unavailable with a plain message pointing to
  Readiness; the Skills tab already warns. Nothing is prepared or fingerprinted.
- **Restricted session.** Kora starts `pwsh.exe -NoLogo -NoProfile -NonInteractive`
  with a reduced environment in a kill-on-close job, and sends its trusted
  [bootstrap](../src/Kora.Windows/Scripts/ScriptHostBootstrap.ps1) over the
  process's private standard input. The bootstrap compiles Kora's commands and runs
  the script in a ConstrainedLanguage runspace with no providers, no applications,
  no script files, no module loading and only an allow-listed set of commands.
  `Add-Type`, COM, .NET methods on non-core types, native programs and raw file
  access are unavailable. `ForEach-Object` is Kora's own version without
  `-Parallel`, because `-Parallel` runs script blocks outside the restricted session.
- **Permission-checked commands.** `Get-Content`, `Set-Content`, `Add-Content`,
  `Get-ChildItem`, `Test-Path`, `New-Item`, `Remove-Item`, `Copy-Item`, `Move-Item`,
  `Invoke-WebRequest`, `Invoke-RestMethod` and `Start-KoraProgram` ask Kora over
  the channel (one bounded JSON line per message) and wait for its decision.
  `Invoke-KoraSessionAction`, which only built-in skills used, was removed once
  D13 kept them on the contained worker (2026-12-06). `Join-Path` and `Split-Path` only work on text.
  Kora itself starts programs from `Start-KoraProgram`, inside the run's job and
  without the channel, because children of the Store-packaged PowerShell escape the
  job and would inherit the channel. Web requests are asked again for each redirect.
- **Permissions.** Each file or folder path (a folder covers its contents), program
  path and website (scheme and server only, so page paths and query text are never
  recorded) has Never, Allow once, Allow in this session or Always allow. Unset asks
  at first use, mid-run, with those choices plus Cancel run. Decisions reuse the
  existing grant records and question flow (`scoped_grants`/`perpetual_grants`,
  `HostAuthorizationService`, typed authority audit); **Never** is a new retained
  grant scope that denies without asking, is listed in **Permission grants** with
  the path or website as its name, and can be revoked there
  ([transaction](../src/Kora.Application/Interaction/HostAuthorizationService.Scripts.cs)).
  "Allow in this session" means the current Kora conversation session. The program
  question says a program runs with the user's normal Windows account access.
- **Pre-run review.** Before a script runs, Kora shows the whole script and a list of
  the files, folders, programs, websites and Kora actions it found in the text, each
  with its current permission, and offers Never / Allow once / Allow in this session /
  Always allow for the script plus Cancel run. A built-in skill's Always allow is
  bound to its complete package digest, so changed content asks again. Lock, shut
  down and restart still confirm every time after the script finishes, through the
  existing fixed-effect confirmation and, for shutdown and restart, the existing
  work review and countdown.
- **Lifecycle and evidence.** One run at a time; cancellation and the time limit
  (two minutes for built-in skills, paused while Kora waits for an answer) end the
  job and join every process in it; output is bounded (64 KiB) and shown in the
  conversation. Each run has requested and terminal `script.run` audit and its own
  trace, and each permission decision is an audited authority transaction. Script
  text, output, paths in error text and program output never reach diagnostics
  ([workflow](../src/Kora.Application/Scripts/ScriptRunWorkflow.cs),
  [host](../src/Kora.Windows/Scripts/WindowsScriptHost.cs)).
- **Removed:** the AppContainer worker, its contained process, bootstrap and
  qualification profile; the W1-W4 worker qualification is no longer a gate for
  built-in skills.
- **Judgement calls (product owner offline, 2026-12-04):**
  - One permission per path covers every operation on it; the question names the
    operation (read, change, delete, move, list).
  - Websites are permitted by scheme and server only, not by path prefix.
  - Allow once covers one use, not the rest of the run.
  - A session action is performed only after the script completes without errors;
    a run may request one action.
  - The existing Approve all session mode still approves resource and script
    questions (Never still denies) and the lock confirmation, as it did for the
    previous bundled grant; shutdown and restart keep their work review.
  - Relative paths resolve against the user's profile folder.
  - Residual risks: ConstrainedLanguage is a hardening boundary, not a Windows
    security boundary; links inside an allowed folder are followed; a program that
    hands off to an already-running or Store-packaged app can outlive the run; a
    program's own children started in the first instant before job assignment can
    escape it.
- **Stage 2b: scripts the model writes (2026-12-05).** Claude and the on-device
  model are offered `scripts.run_powershell` in ordinary conversation turns while
  **Settings > Readiness** reports PowerShell 7 as ready (not Copilot, whose
  ordinary Submit stays tool-free). The model gives the complete script and a
  one-sentence purpose; the tool description tells it the restricted environment
  ([tool](../src/Kora.Core/Scripts/ConversationScriptTool.cs),
  [turn owner](../src/Kora.Application/Scripts/ConversationScriptTool.cs)).
  - **Review is always shown.** The pre-run review shows the whole script, the
    model's purpose labelled as the model's own words and the resources found,
    with Never / Allow once / Allow in this session / Always allow / Cancel run,
    even at **Approve all**. Only the user's own Never, this-session or Always
    choice for the exact script decides without asking; Always is bound to the
    script's exact text, its purpose and which model wrote it, so a changed
    script asks again. Mid-run program and website questions follow
    the script host's normal rules (file and folder commands refuse under D12), including Approve all
    ([authorization](../src/Kora.Application/Interaction/HostAuthorizationService.Scripts.cs)).
  - **Result to the model.** Never and Cancel run return a plain refusal and run
    nothing. A run's outcome sentence and the start of its output return to the
    same turn as a fresh, lower-trust tool result with derived-answer lineage, so
    the answer is excluded from later automatic hosted history; the readable
    report is shown in the conversation. A Claude continuation is a normal hosted
    send with its automatic per-POST admission and transmission audit. The run
    has the usual `script.run` audit and trace; script text and output never
    reach diagnostics or audit.
  - **Lifecycle.** One script per turn; the run's two-minute limit applies and the
    turn's model deadline pauses while the user decides and the script runs.
    Stopping the conversation cancels the run and joins its processes before the
    turn ends.
  - **Judgement calls (product owner offline, 2026-12-05):**
    - The script is limited to 2,048 bytes of tool input (script plus purpose)
      and its result to 1,024 bytes, not 32 KiB: the conversation's existing
      4,096-byte cumulative model-output budget (tool calls, results and the
      answer together) and Claude's calibrated per-exchange history budget
      (2,048-byte calls, 4,096-byte results) were kept unchanged. Larger scripts
      need a separate decision to raise those budgets for this tool (made: see
      the longest reply size below; these remain the Small values).
    - Model-written scripts can't lock, shut down or restart the computer
      (the host has no command for them); those stay with the built-in skills
      and their confirmations, avoiding a shutdown that waits on its own turn.
    - Allow in this session and Always allow are reusable for the exact script;
      Approve all never answers the pre-run review but still answers mid-run
      resource questions.
    - A script host failure (for example another script already running) ends
      the turn as a failure rather than a model-visible result.
  - **Longest reply size (product owner, 2026-12-04; implemented 2026-12-05).**
    **Settings > Models** has **Longest reply the on-device model can write**
    and **Longest reply Claude can write**: Small (4 KB), Medium (8 KB, the
    default), Large (32 KB) or Extra large (64 KB), with Reset to Medium in
    each row's cog. The size is the turn's whole output budget (answer, script
    call and the script result charged back to it), captured in the turn's
    constraints when it starts, so a change applies to the next turn. A
    model-written script may use half of it and its returned result a quarter;
    the tool description states both. Small keeps every earlier bound exactly.
    Claude `max_tokens` equals the byte budget (or the model's lower limit),
    assuming each output token decodes to at least one UTF-8 byte; the Claude
    and local cumulative input budgets, and the local per-request bound, grow
    by the larger script and result. Judgement calls: the on-device model caps
    Extra large at Large because a 32 KiB script and result beside the
    conversation would not fit a typical on-device context window; Copilot is excluded
    because its ordinary Submit has no script tool and no Kora-set generation
    limit; a malformed saved size fails that service's turns closed
    ([sizes](../src/Kora.Core/Dependencies/ModelReplySizes.cs),
    [turn budget](../src/Kora.Core/Dependencies/ModelToolProtocol.TurnOutput.cs),
    [settings](../docs/settings.md#models)).
  - **Remaining limits removed (product owner, 2026-12-05).** An answer can
    use the whole reply size. The session store moves to version 23 (after D12's
    version 21 file-access rule table and MS6's version 22 per-model provider bindings), which widens one stored conversation message from 32,768 to 94,208 bytes (the
    previous cell plus the answer's growth from 4 KiB to 64 KiB, both measured
    with the store's escaping); a conversation page doubles that. The migration
    copies every message byte-for-byte with its row identity, keeps answer
    reviews referencing them (checked before commit), refuses a newer,
    mismatched or malformed store and leaves earlier versions unable to open
    version 23. Typed messages, Kora chat entries, drafts and the attachment,
    knowledge-source and evidence answers keep their own limits. A Claude
    ordinary conversation's per-request input ceiling now fits the whole turn
    at its reply size (one first round, six earlier exchanges at that size and
    its written output, in bytes since every token is at least one byte),
    never above the model's advertised input window; the saved profile's
    8,192-token context choice and revision are unchanged, and other Claude
    requests keep it. The hosted conversation policy now describes only the
    resource tools the turn offers
    ([migration](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationMessageLimit.cs),
    [ceiling](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.cs)).

## Per-provider model selection - 2026-12-04 (D11)

The product owner asked Kora to identify the models each AI service offers,
keep a default model per service, let the chat window choose service and model
in a VS Code-style picker, and make providers and models listable and
selectable by voice. On 2026-12-04 the owner decided:

1. **Per-service defaults.** Settings keep a default model, reasoning and
   context tuple for each service. Saying "Use Copilot" selects Copilot for the
   chat and uses the default chosen for Copilot. This is the delivered effective
   resolution: session or app service, then that service's app tuple plus
   sparse session fields.
2. **Direct native composer pick.** A native composer pick by the original user
   applies the session override immediately. It keeps typed requested/terminal
   audit, currentness checks and generation/policy revision. It replaces the
   review and separate confirmation step for that native route only. Voice
   selection keeps exact readback and confirmation.
3. **Unavailable models.** Settings, the chat window and spoken feedback handle
   a selected or default model becoming unavailable explicitly, with no silent
   substitution, and offer recovery such as choosing another model, refreshing
   or signing in.

The [proposed design](Model_Providers_Memory_And_Knowledge.md#per-provider-model-selection-increment---2026-12-04)
and [delivery increments](Implementation_Roadmap.md#proposed-model-selection-increments---2026-12-04)
apply these decisions. Decision 2 narrows the
[session review requirement](Security_Data_Flows.md#exact-session-provider-policy-boundary)
for the native composer only.

Follow-up decisions on 2026-12-04:

- **O1 Per-model binding: approved**, with the non-blocking notice option.
  Saved tuples bind account, model ID and a per-model binding digest instead of
  the whole-catalogue revision, so other catalogue changes no longer make every
  saved tuple unavailable. A changed cost multiplier or notice on the chosen
  model shows a non-blocking notice. This amends the
  [persistent sign-in](#persistent-provider-sign-in---2026-12-03) rule that any
  catalogue change makes saved choices unavailable. See the
  [design and security rationale](Model_Providers_Memory_And_Knowledge.md#per-model-binding).
  Implemented in MS6.
- **O2 Retiring models: approved.** Claude lists deprecated models with a
  "Retiring" notice and date instead of excluding them. Copilot already lists
  retiring models with GitHub's notice, and Ollama has no provider lifecycle,
  so neither changes membership. See
  [retiring and deprecated models](Model_Providers_Memory_And_Knowledge.md#retiring-and-deprecated-models).
  Implemented in MS7.
- **Copilot context tiers: delivered (MS8, 2026-12-06).** Deferred on
  2026-12-04 until the pinned runtime accepted a tier. The pinned SDK selects a
  tier through `SessionInferenceOptions.ContextTier` and reports the applied
  tier back, so the product owner chose enabled, fail-closed delivery under
  [D13](#ordinary-capability-admission---2026-12-05-d13): each session must
  confirm the requested tier before sending, and installed-runtime
  qualification stays unmeasured. See
  [Copilot context tiers](Model_Providers_Memory_And_Knowledge.md#copilot-context-tiers).
- **Known gaps closed (2026-12-05).** Under decisions 2 and 3, on-device-only
  chats now show online services unavailable with the reason in the picker,
  chip, spoken lists and spoken/typed changes, and ambiguous spoken names read
  back a bounded numbered list answered by number under the confirmation
  channel and chat rules, or by saying a fuller name. No new decision was needed; see
  [on-device-only chats](Model_Providers_Memory_And_Knowledge.md#on-device-only-sessions)
  and [numbered model lists](Model_Providers_Memory_And_Knowledge.md#numbered-model-lists).
- **Provider defaults filled in (2026-12-07).** Choosing a model fills in the
  service's provider default for any option not yet chosen and saves straight
  away; see [the dated decision](#provider-defaults-filled-in-when-a-model-is-chosen---2026-12-07).

This decision enables no provider, account, runtime or tool phase.

## Voice for every Kora-controlled interaction - 2026-12-03 (D9)

For the approved [voice-control outcome](MVP_Scope.md#approved-core-outcomes), the product owner directed: "Voice control needs to be allowed and implemented for everything unless an actual click is required (typically an auth UI that Kora does not control)".

- Every Kora-owned interaction is admitted for voice control, including settings, permission changes, questions/forms, MCP preparation/raw arguments/process reviews, bundled-script reviews, retention, external-browser reviews and export reviews. D9 supersedes earlier native-only restrictions on these Kora-controlled operations; admission does not claim that every route is implemented.
- Every new route binds one exact target, reads back the complete operation through the existing [speech-output/privacy policy](Call_Aware_Speech.md#default-behaviour), refuses speech if complete readback is forbidden, revalidates currentness before effects and records the typed voice channel. Voice origin is never relabelled as local UI.
- The [protected-call policy](Session_Permission_Levels.md#voice-approval-and-protected-calls) remains mandatory; call-time relaxations require the relevant call setting. Voice supplies intent, not authentication or authority.
- OS file/folder pickers and save dialogs, external authentication/OAuth/credential prompts and Windows UAC/Hello remain outside voice completion; voice may open/start them. Secrets must not be spoken or transcribed. The first-ever microphone consent grant remains a click because capture is not yet permitted; subsequent Kora-owned consent/device operations are voice-admitted only while the microphone is available.

Implementation remains bounded by the [I/E/Q delivery policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy); D9 neither opens the microphone nor qualifies a recognizer.

## Signed-in Copilot conversation-tool admission - 2026-12-05 (D13)

The product owner directed: "All features are delivered and available to the user for validation, testing and fixing."
The Copilot follow-up explicitly approves composing tool admission now for signed-in accounts, superseding [D10's wait for enablement evidence](#d10-enablement-update---2026-12-04).
The [ordinary admission decision](#ordinary-capability-admission---2026-12-05-d13) also removes development-specific options for local evaluation, prepared wake and contained fixed workers.

[Provider composition](../src/Kora/ProviderProfileComposition.cs) registers [SignedInCopilotConversationToolAdmission](../src/Kora.Application/Dependencies/SignedInCopilotConversationToolAdmission.cs) for Settings-routed ordinary Submit and exact-provider retry.
It resolves only the exact Active session's current signed-in Copilot profile through the [cached catalogue contract](../src/Kora.Core/Providers/ICopilotSignedInCatalogueSource.cs); unsigned, expired, held, foreign or ambiguous profiles are not admitted.

The [broker read](../src/Kora.Windows/Dependencies/CopilotAccountBroker.cs) does not read saved credentials, authenticate, refresh, start provider work, create HostActivity operations or enable profiles. Existing sign-in, refresh and execution behavior is unchanged.
[Portable admission/routing regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.CopilotToolAdmission.cs) and [native seam/composition regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/CopilotAccountBrokerTests.cs) exercise the boundary without live account requests.

The [governed catalogue and resource constraints](../src/Kora.Application/Hosting/SessionConversationService.Resources.cs) retain observations, Settings navigation, one clarification, vision-gated capture/inventory, web pages, metadata and MCP under their existing permissions, approvals, budgets, per-round audits and currentness checks.
Tool turns stay buffered; a rejected admitted tool turn never falls back to a tool-free runtime. [Session model tools](../src/Kora.Application/Dependencies/ModelTurnHost.cs) and [structured model forms](../src/Kora.Core/Dependencies/ModelToolProtocol.Forms.cs) remain Ollama-only.

Availability is not a claim that the [provisional Copilot budget](../src/Kora.Core/Dependencies/ModelToolProtocol.InputBudget.cs) was measured or installed-runtime/account/model qualification passed. Those evidence outcomes remain separate from D13's signed-in-profile admission.

## Governed Copilot conversation tools - 2026-12-03 (D10)

D10 supersedes the [2026-11-29 ordinary Copilot tool-free product restriction](#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27).
Its original wait for implementation and enablement evidence is superseded by [D13 signed-in-profile admission](#signed-in-copilot-conversation-tool-admission---2026-12-05-d13); the following tool-loop safeguards remain.

1. Use the canonical host loop through [ICopilotToolTurnRuntime](../src/Kora.Core/Dependencies/ICopilotToolTurnRuntime.cs). Kora validates and charges every round; the transport holds the complete callback batch without executing tools, releases only matching host results and joins callbacks on disposal.
2. Admit phases in order: read-only observation, settings navigation and `ask_user`; screen/inventory with a vision-capable model; then web pages, MCP and session metadata. Typed forms remain Ollama-only.
3. Buffer tool-enabled Copilot turns like Claude; tool-free turns keep streaming. Missing native support stays unavailable, with no legacy fallback for a rejected tool turn.
4. Each tool round is an automatically admitted, separately audited physical send under the [hosted-send policy](#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27). Approve all additionally records a typed `AutomaticApprovalAudit` per round; tools still require their own applicable permissions.
5. Replace the shared 32,768-byte cumulative conversation-tool budget with a measured Copilot budget, provisionally 716,800 bytes and capped at 917,504.
   The [implemented provisional budget](../src/Kora.Core/Dependencies/ModelToolProtocol.InputBudget.cs) remains unmeasured; [D13](#signed-in-copilot-conversation-tool-admission---2026-12-05-d13) admits signed-in tools without claiming that evidence. Existing physical-send and context-envelope bounds remain unchanged.

### D10 enablement update - 2026-12-04

The [persistent sign-in decision](#persistent-provider-sign-in---2026-12-03) retired live evaluation. Replacing D10's original evaluation/Development Preview-only enablement choice, Copilot conversation tools may become available to any signed-in Copilot account in ordinary and Development Preview builds once E evidence passes: pinned-runtime tool-loop control proof, denied-tool zero side effects and measured first-round bytes.

This historical wait-for-evidence decision is superseded by [D13](#signed-in-copilot-conversation-tool-admission---2026-12-05-d13).
Deterministic fakes are not installed-runtime or RC qualification; apply [hosted-service proof](Architecture.md#hosted-service-integration-proof) and [Gate 0](Acceptance_Criteria.md#gate-0-runtime-integration) to the exact capability/runtime without relabelling signed-in availability as qualification.

## Persistent provider sign-in - 2026-12-03

The product owner rejected copy-and-paste token entry as "a really bad design" and asked for a sign-in button per model provider, appropriate authentication UI (ideally OAuth) and correct storage and refresh of tokens. On 2026-12-03 the owner approved this direction and its open choices:

- **Storage:** persist provider credentials in Windows Credential Manager (generic credentials, current user on this computer, DPAPI-protected); refresh automatically where the provider supports it; delete them on **Sign out**; audit every sign-in, refresh, use and sign-out. Never write them to SQLite, preferences, logs or audit content. This supersedes the memory-only, five-minute volatile account model. The Credential Manager custody is readable by other processes running as the same Windows user; that residual exposure matches the Copilot CLI's own storage ([Copilot CLI credential storage](https://docs.github.com/en/copilot/how-tos/copilot-cli/set-up-copilot-cli/authenticate-copilot-cli)).
- **Claude:** a one-time native API-key sign-in with a link to the Claude Console API keys page; Anthropic does not permit third-party Claude.ai login ([legal and compliance](https://code.claude.com/docs/en/legal-and-compliance)). Sign-in is offered in ordinary builds; the Claude Development Preview capability and the unavailable deployment approval source are retired. The explicit native **Sign in** is the account-use consent.
- **Copilot:** Kora runs the GitHub OAuth device flow with a Kora-registered GitHub App (expiring `ghu_` tokens refreshed by `ghr_` without a client secret, as documented for device-flow tokens in [refreshing user access tokens](https://docs.github.com/en/apps/creating-github-apps/authenticating-with-a-github-app/refreshing-user-access-tokens)), commits its public client ID as a build property, discovers and verifies the installed GitHub-signed Copilot runtime (1.x, at least the SDK-pinned version) without path entry or hourly approval, and passes the token with `UseLoggedInUser=false`.
- **Voice:** sign-in and sign-out stay original-user native UI. The exact `sign in settings.providers.default-service` command may only open the native sign-in window.

Saved model choices bind to a stable opaque account ID and a content-derived catalogue revision, so they survive restart while the account and catalogue are unchanged; changed accounts or catalogues still make them unavailable without substitution. A definitive provider rejection removes the saved credential and requires sign-in again; transient failures keep it. Sign-out and account switching invalidate live use and cached catalogues per [Identity and Credentials](Security_Data_Flows.md#identity-and-credentials).

Claude stored-key sign-in ([account owner](../src/Kora.Windows/Dependencies/ClaudeAccountBroker.cs), [credential store](../src/Kora.Windows/Credentials/WindowsCredentialManagerStore.cs), [user guide](../docs/claude-requests.md#sign-in-to-claude)) and Copilot device-flow sign-in with runtime discovery ([account owner](../src/Kora.Windows/Dependencies/CopilotAccountBroker.cs), [runtime locator](../src/Kora.Windows/Dependencies/CopilotRuntimeLocator.cs), [user guide](../docs/copilot-requests.md#sign-in-with-github)) are implemented. The owner registered the GitHub App, whose public client ID is committed as `KoraGitHubAppClientId`. The [Copilot live evaluation](#explicit-copilot-live-evaluation---2026-11-14) route is retired. Deterministic fakes at the provider, HTTP and Credential Manager seams are implementation evidence, not live account qualification.

## MCP continuation, skill and Always spoken approvals - 2026-11-29 (D8)

**D35 q4 update - 2026-12-09:** D16-style content-free interpretation supersedes the
verbatim result playback below for D8a/D8e tool and resource/template/prompt continuations.
Speak server, tool or capability, text character/line counts and shape counts
(structured data with its character/line counts, or blocks/resource identities/template roles),
local or named-provider destination, and Once-only scope. State that the complete
result is shown on screen and will not be spoken; never speak result text, JSON
keys/values, paths or identifiers. Exact-card binding, expiry, separate approve
phrase, Once/Deny choices, speech/privacy and protected-call gates are unchanged.
All other readbacks are unchanged
([implementation](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs),
[regressions](../tests/Kora.Application.UnitTests/Interaction/SpokenApprovalReadbackTests.cs)).

For the approved primarily voice-controlled interaction, the product owner admitted
the following bounded extension to [D7](#webmcp-spoken-approvals---2026-11-28).
**D8 supersedes D7's "Always stays click-only" restriction**, including screen/inventory
cards already admitted by the same spoken-card route; no new card kind gains eligibility
([reply gate](../src/Kora.Application/Interaction/HostAuthorizationService.cs),
[readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

- **D8a:** a tool-result continuation accepts Once or Deny after reading the server,
  tool and complete actual result through existing speech-output/privacy policy.
  If policy prohibits complete playback, refuse speech and leave the card clickable.
  Decline does not undo the external read that has already completed.
- **D8b:** skill MCP tool-call cards follow the same exact-card rules, with the
  skill named in the readback; tool selection and MCP process reviews are unchanged.
- **D8c:** one activated "Kora, approve always" after the normal bound readback
  creates the same perpetual grant as on-screen Always, only if that exact card
  offers it. Revalidate the captured target after playback; record ActivatedVoice
  and Perpetual without relabeling the original request.
- **D8d:** separate device-local **Allow spoken Always approvals during calls**
  defaults Off and is required in addition to the existing call spoken-approval
  setting. Native Settings review/confirmation is mandatory. Closing or replacing
  that review prevents a late commit; legacy/v2 preferences migrate the new flag
  to Off and malformed v3 data is rejected
  ([setting](../src/Kora.Application/Interaction/SessionPermission/MainViewModel.SpokenAlwaysApprovals.cs),
  [persistence](../src/Kora.Application/Configuration/LocalCallAwarePreferences.cs)).

- **D8e - 2026-12-02:** selected-provider MCP tool-result continuation follows D8a,
  including naming the destination provider before server, tool and complete result.
  Complete playback is required even for a hosted destination; refusal leaves the native
  card available. Governed-Submit invocation and page cards keep D7/D8 behavior
  ([bound readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).
- **D8f - 2026-12-02:** governed-Submit session-metadata consent follows D7/D8c:
  Once, Session, Always where offered, or Deny after reading which exact session
  is observed. No work counts are read before permission
  ([consent spec](../src/Kora.Application/Tools/ConversationMetadataReview.cs),
  [regressions](../tests/Kora.Application.UnitTests/Tools/ModelTurnHostTests.ConversationMetadata.cs)).

MCP process, bundled-script, hosted-send and external-authentication reviews remain
native-only. This decision adds no listening or model-selected approval authority;
raw arguments and result bodies do not enter diagnostic/audit sinks through this route.

## Unsent text survives closing Kora - 2026-12-03

The product owner directed: "Kora should persist the unsent message and restore it when it next starts. This is not a reason to stop the exit. The exit should be happening for an important reason." This replaces the earlier rule that unsent conversation text is memory-only and is never written to disk.

| ID | Decision |
|---|---|
| U1 | **Approved, implemented:** closing the last conversation view or exiting Kora saves each conversation's unsent text to that session's private store, without asking. Empty input removes an earlier saved copy ([owner](../src/Kora/SessionsViewModel.Unsent.cs)). |
| U2 | **Approved, implemented:** opening the conversation in a later run restores its saved text into the empty composer once; it never submits, overwrites text being written or renews activity. |
| U3 | **Approved, implemented:** exit asks to discard only text Kora couldn't save, such as credential-like text, which is refused rather than written. A held conversation without unsent text no longer blocks exit. |
| U4 | **Approved, implemented:** saved text uses the existing audited draft table, session retention and removal; audit records stay content-free. The read-only **Recover existing legacy text** button is removed because restoring is automatic. |

This is not per-keystroke autosave or draft management: forced termination and mandatory privacy, ownership or OS shutdown can still lose text typed since the last save.

The later decision to retire the [standalone unsaved draft](Interaction_And_Sessions.md#new-conversation-and-the-retired-unsaved-draft) does not change how conversation text is saved or restored. There is no replacement unsaved mode, migration, or purge.

## Field-enabled Kora wake word - 2026-12-02

The product owner decided to enable the local "Kora" wake word for users without
the multi-speaker [Wake-Word Quality Gate](Acceptance_Criteria.md#wake-word-quality-gate).
Only one speaker in one quiet room is available for testing; broader behavior
will come from users' own environments and the diagnostic logs they choose to share.

| ID | Decision |
|---|---|
| K1 | **Approved, implemented:** the production PocketSphinx profile qualifies only the name "Kora" with the existing `1e30` keyword threshold, recorded as `field-enabled-2026-12-02` ([catalogue](../src/Kora.Windows/Audio/HandsFreeNativeProfileCatalogue.cs)). Custom names stay unavailable for wake. |
| K2 | **Approved, implemented:** one Settings toggle, **Listen for "Kora"**, off by default, replaces the speech-input profile dropdowns and the separate speech-data panel. Turning it on downloads and verifies the data the first time, then switches speech input; failures leave it off and say why. **Remove downloaded speech data** is in its actions menu while it is off. Microphone consent and Listening are still required. |
| K3 | **Approved, implemented:** the Development Preview **Wake** capability is removed; development-only features do not appear in the product UI. |
| K4 | **Approved, implemented:** wake diagnostics log detection, command captured or none (possible false wake), elapsed milliseconds and recognizer confidence, never audio or transcripts ([events](../src/Kora.Application/Voice/HandsFreeVoiceRecognitionService.Logging.cs)). |

The Wake-Word Quality Gate targets remain the release bar. This decision accepts
unmeasured recall, false-activation rate, playback self-activation and resource
cost for field use; it does not claim they pass.

*Main's [ordinary capability admission (D13)](#ordinary-capability-admission---2026-12-05-d13)
applies to K1 and K3 (product owner, 2026-12-05):* the `field-enabled-2026-12-02`
qualification is dropped. The "Kora" profile is admitted only after its data is
verified in the running Kora, with no acoustic-accuracy claim. K2 stays: turning on
**Listen for "Kora"** verifies the data (downloading it the first time), and with the
setting on Kora verifies it automatically at startup, which satisfies D13's restart
re-verification. If startup verification fails, wake stays off with a plain message
pointing to Settings, the setting stays on, and Kora never starts listening without
the existing consent.

## Send while an answer is running - 2026-11-29

The product owner directed: "there should be a Setting for what the default behaviour is for voice, the submit button should have a arrow split that allows the choice with the default also being defined in settings. Voice control should also allow this to be intepreted as part of the voice prompt such that it overrides the voice related setting." The owner then chose that the Settings default, the split-button choice or the spoken phrase is itself the consent to stop the running answer, with no further confirmation.

- An ordinary prompt submitted while the same conversation is answering uses one of two [submission modes](../src/Kora.Core/Conversation/PromptSubmissionMode.cs): **Queue** keeps the existing arrival-order wait; **Stop and send** accepts the new prompt first, places it ahead of earlier pending prompts, then cancels only the dispatching turn through the existing audited cancellation. That cancellation does not hold later dispatch. A failed or uncertain stopped turn still holds dispatch, and existing manual, failure, clear and lifecycle holds are unchanged. If the new prompt is not accepted, nothing is stopped ([owner](../src/Kora.Application/Hosting/SessionConversationService.Pending.cs)).
- The single Submit control is a split button. Its main action uses the Settings **Send button default**; its arrow offers the other mode for that one message. This keeps the single-Submit decision: there is still one submit control, with no provider variants.
- A separate **Voice default** applies to push-to-talk dictation into a conversation and activated voice requests routed to a conversation. A leading spoken phrase overrides it for that one request: "stop and …", "stop this and …", "instead, …" stop and send; "queue this …", "queue, …", "after this, …", "when you're done, …" queue. Only the leading phrase is removed; the rest of the request is unchanged ([grammar](../src/Kora.Core/Conversation/SpokenSubmissionDirective.cs)). Explicit typed command grammars such as `session request review` are unchanged.
- Both defaults start at **Queue**, preserving earlier behavior, and are device-local audited preferences ([preference owner](../src/Kora.Application/Configuration/PromptSubmissionConfigurationService.cs)). This supersedes the separate confirmation listed for "Stop this and {request} instead" in [OOTB phrases](OOTB_Phrases.md#work-and-queue-management) for ordinary conversation prompts only; task replacement through other routes is unchanged.
- **Steer** (adding guidance to the running turn) was investigated for Copilot only. The pinned SDK's `MessageOptions.Mode = "immediate"` interjects into an in-progress turn, and each follow-up model call would still pass Kora's final-request admission. Delivering it still needs a retained USER record and audit for the steering text, plus turn-host, adapter and runtime plumbing, so it remains a follow-on increment. Local and Claude turns have no mid-turn injection path.

## Voice destination recency and one-off routing - 2026-11-29

The product owner approved these refinements to
[D5b-modified and Q2](#voice-to-action-interaction---2026-11-27) for
activated-voice requests when no Kora chat is foreground. They balance
continuing a stale chat against building a long list of very small chats.
Foreground (D2a), explicitly named, typed, editor and exact-composer routes are
unchanged.

| ID | Decision |
|---|---|
| V1 | **Approved:** the last selected chat's last meaningful activity, the existing [retention clock](Interaction_And_Sessions.md#inactivity-done-resume-and-delete), is the primary signal. Two device-local settings bound it: **Continue the last chat for** (default 30 minutes) and **Suggest a new chat after** (default 1 hour). Both accept 1 minute to 7 days, and the first cannot exceed the second. |
| V2 | **Approved:** idle for less than the first setting, preselect the last selected chat unless local advice finds one clear match to another Active chat. |
| V3 | **Approved:** idle between the two settings, a clear match preselects that chat; an explicit unrelated (no match) advice outcome proposes New; ambiguous, unavailable, off or failed advice keeps the last selected chat and shows how long it has been idle. |
| V4 | **Approved:** idle beyond the second setting, a clear match preselects that chat; otherwise propose New. |
| V5 | **Approved:** an unknown last activity time or unreadable routing settings keep the Q2 last-selected proposal and say so in the review. |
| V6 | **Approved:** local advice also classifies whether the request is a self-contained one-off question. When the outcome would otherwise be New, **One-off questions go to** (default **New chat**) chooses New chat, the single Active chat named exactly **Quick questions** (proposed as a New chat with that name when none exists), or the last selected chat. With advice off there is no one-off classification. |
| V7 | **Approved:** when New is proposed, the last selected chat stays listed for one-step correction. Every proposal still needs acknowledgment, and none qualifies for Approve all readback (Q3 unchanged). |

V3 and V4 supersede Q2 for an explicit no-match outcome after the continuation
window. Q2 still applies when advice is unavailable, ambiguous or off.
These are product decisions. They add no microphone, provider, history or
hosted-disclosure authority, and they do not qualify a local model.

## Permission-gated screen capture and system inventory - 2026-11-28

The product owner requested "a new built in tool that will capture the screen so that Kora can reason over what it sees",
including multiple monitors, specific windows, and "additional MCP tools for reading screen/monitor configuration and a tool
for listing applications/processes/services". This admits the following built-in `builtin.kora` tools for the approved
[governed tools](MVP_Scope.md#approved-core-outcomes) outcome and narrows the screen-capture non-goal; host OCR, desktop
automation and ambient capture remain out of scope. Model-side visual reasoning, including reading text in an image, is admitted.

- `context.capture_screen` captures all monitors by default as one labelled image per monitor, one monitor by Windows display
  number (`\\.\DISPLAYn`, normally matching Settings > Display) or `primary`/`left`/`middle`/`right`/`top`/`bottom`, or one
  window best-matched by application name or title (ties prefer the topmost). Kora's own windows are excluded unless the
  request includes them. Ambiguous positions fail rather than guess.
- `screen.list_monitors`, `system.list_applications`, `system.list_processes` (name, ID, description, window title, memory,
  start time; no command lines, paths or users) and `system.list_services`.
- Every tool has its own exact grant, bound also to the destination provider (local model, Copilot or Claude), under the
  existing [session permission levels](Session_Permission_Levels.md). A grant for one tool or provider never covers another;
  the capability toggle is availability only. Permission cards block without a time limit.
- Images reach local Ollama vision models and hosted Claude/Copilot through a separate bounded image channel on the tool
  result; non-vision models fail closed. Screenshots are retained with the session (thumbnail in chat, full image in
  Details) and deleted with it.
- The [turn lifetime check-ins](#turn-lifetime-check-ins---2026-11-28) apply: screen-tool permission cards use
  `HostInteractionLifetime.UntilAnswered` and pause every clock of the owning turn while open, and the turn continues under
  check-ins after a tool succeeds, so permission waits and vision inference do not silently time out.
- Settings-routed hosted Claude conversation turns with these tools use a separate cumulative tool-loop input budget of
  1,089,536 UTF-8 bytes: seven rounds of an 80 KiB measured first round (two physical copies of the complete
  32,768-byte hosted history envelope plus tool declarations; measured 60,472 bytes for a full envelope) and 21 re-sent
  tool exchanges of 24 KiB each. History is still measured by the exact provider preparation against that first round and
  omitted whole; each physical body stays within its existing 131,072-byte bound.
- Settings-routed hosted Claude turns advertise this full conversation tool set (user-restricted) in the
  versioned hosted history frame of the bounded Claude increment below; that increment's three-frame reservation under the
  32 KiB cap is replaced for Claude by the measured first round and cumulative budget above. Claude keeps its single
  clarification and buffered answers. Copilot tools use [D13 signed-in-profile admission](#signed-in-copilot-conversation-tool-admission---2026-12-05-d13); tool turns are buffered, while separate tool-free routes keep streaming.
- Screen/inventory permission cards join the [D7 spoken approvals](#webmcp-spoken-approvals---2026-11-28): approve once,
  approve for session or deny after an exact tool and destination-provider readback; [D8c](#mcp-continuation-skill-and-always-spoken-approvals---2026-11-29-d8) also admits spoken Always where offered.
- Local Ollama ordinary conversation turns (the routes that advertise the conversation tool set, including the ordinary
  Submit clarification) use a cumulative tool-loop input budget of 65,536 UTF-8 bytes. Every round re-sends the tool
  declarations and policy, so the three-round clarification, tool call and answer measured 32,560 bytes before the screen
  tools and exceeds 32 KiB with them. Each physical local request still stays within 32,768 bytes, and the 32,768-byte
  context envelope and turn-constraint bounds are unchanged. This supersedes the unchanged 32 KiB cap selected for ordinary
  local clarification below. [D10](#governed-copilot-conversation-tools---2026-12-03-d10) adds an unmeasured 716,800-byte Copilot conversation-tool budget without enabling tools; other Claude and every other local mode keep 32,768 bytes
  ([budget](../src/Kora.Core/Dependencies/ModelToolProtocol.InputBudget.cs)).

The [catalogue](../src/Kora.Core/Tools/ScreenTools.cs), [permission policy](../src/Kora.Application/Screen/ScreenToolPermissionPolicy.cs)
and [workflow](../src/Kora.Application/Screen/ScreenToolWorkflow.cs) own the implementation. This is an implementation
decision, not provider or vision-model qualification.

## Turn lifetime check-ins - 2026-11-28

The product owner made these decisions on 2026-11-28 for the approved
[model interaction outcome](MVP_Scope.md#approved-core-outcomes). They replace
fixed whole-turn limits on ordinary conversation turns; they do not add a new
provider, tool or authority.

| ID | Decision |
|---|---|
| T1 | No ordinary conversation turn (local Ollama or hosted Copilot/Claude) silently times out. A check-in model replaces the fixed hard whole-turn limits. |
| T2 | When a running ordinary turn reaches the user's ordinary-turn setting (`settings.sessions.execution.active-deadline-minutes`, default 5 minutes, now the check-in interval), Kora posts a check-in in that session: keep going for another interval, keep going for a chosen 1-60 minutes, keep running until done, or Stop. The turn keeps running while the check-in is pending. An unanswered check-in retires when the turn finishes. Stop uses the existing audited running-conversation cancellation path with a truthful outcome. |
| T3 | Check-ins, and session questions generally where not already supported, accept voice answers in the same way permission cards accept spoken approval: exact single target, readback, assistant-name activation and the protected-call spoken-approval policy. |
| T4 | Permission cards block with no time limit. While any permission card for a turn is open, every clock of that turn pauses: context expiry checks, the runtime deadline, the ordinary check-in interval and transport conversation deadlines. Clocks resume after the decision. The pause is reusable through a turn-owned host-wait scope. |
| T5 | Hosted account/credential leases are renewed or revalidated for long turns without bypassing any admission, egress or audit boundary. |

The product owner approved these implementation choices on the same day:

- **Presentation:** the check-in is a volatile, host-owned card on the
  session's running-turn status (beside Stop), answerable by native buttons or
  spoken/typed replies. It is not a persisted question record and never
  occupies the single modal native question slot that permission cards use.
- **Permission-card scope:** `HostInteractionLifetime.UntilAnswered` and the
  host-wait pause apply to every existing in-turn card: local web-page approval,
  in-turn MCP reviews and screen/inventory tool permission. Hosted Copilot/Claude final-byte reviews were since
  replaced by automatic audited admission
  ([Settings-routed single Submit](#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27)),
  so no hosted per-send card remains to pause.
- **Lease renewal:** audited in-place revalidation extends the same lease by
  at most five minutes while the same deployment approval and credential lease
  remain current. It never re-authenticates, changes the catalogue revision or
  extends past approval expiry.

Implementation owners: [turn clock](../src/Kora.Core/Dependencies/ModelTurnLifetime.cs),
[pausable deadline](../src/Kora.Core/Dependencies/ModelTurnDeadline.cs),
[until-answered lifetime](../src/Kora.Core/Interaction/HostInteractionLifetime.cs),
[check-in owner](../src/Kora.Application/Hosting/OrdinaryTurnCheckIns.cs) and
[hosted renewal](../src/Kora.Windows/Dependencies/HostedLeaseRenewal.cs).
These are product decisions with deterministic implementation evidence, not
provider qualification. Qualification freshness (registration and catalogue
evidence windows) remains an independent gate and is not paused.

## Web/MCP spoken approvals - 2026-11-28

**D7 (approved):** Kora's own web-page access and MCP tool-call approval cards accept spoken "approve once", "approve for session" and "deny" outside protected calls (during protected calls only when "Allow spoken approvals during calls" is On), after Kora reads back the exact destination through the existing speech output policy. "Always" stays click-only.

The complete readback names the exact URL/host for web access, or the MCP server, tool and card's disclosure summary. Forbidden or incomplete speech output refuses the spoken route without answering the card; native controls remain available. The original request origin, exact-card revalidation and typed approval audit remain unchanged ([permission contract](Session_Permission_Levels.md#voice-approval-and-protected-calls), [readback owner](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

Out of scope and unchanged: MCP local process launch reviews, bundled-script package reviews, hosted Copilot/Claude physical-send disclosures, and all external authentication, sign-in, credential, OAuth or UAC prompts, which Kora does not control. MCP result-continuation consent and separate skill MCP reviews also remain native-only. This is bounded host voice/UI equivalence, not model authority, process launch authority or runtime qualification.

On 2026-11-29, the product owner approved repairing the tightly coupled in-turn MCP invocation denial in the same D7 increment. An ordinary native or spoken decline retains a denied conversation turn without sending `tools/call`; it is not an unconfirmed submission. Exact cancelled-card revalidation and typed audit remain required. Stale or retired source, policy or approval authority still fails closed rather than being reinterpreted as a user decline. Tool-selection, content, process and result-continuation semantics are unchanged.

## Simplified session chat workbench - 2026-11-27

The product owner approved a simpler, chat-first window modelled on the VS Code
Agents window. Everything is a session; the window shows a session list and the
selected session's chat.

| ID | Decision |
|---|---|
| W1 | **Approved:** the Workbench uses an icon activity rail (tooltips, highlighted current page, Settings and Help pinned at the bottom). The old header block, including the submitted-activity text and its Refresh/Stop all buttons, is removed; Stop all stays in the Work view and the tray keeps **Submitted activity**. |
| W2 | **Approved:** the chat shows the conversation, input, send, microphone, permission level and model. Secondary and diagnostic controls move into menus or appear only while a review is active. |
| W3 | **Approved:** selecting a session in the native chat list loads its latest conversation page, permission level and model. This supersedes "selection alone performs no source read" for that native route only; voice/typed selection commands, privacy, ownership and retirement rules are unchanged. |
| W4 | **Approved:** picking a permission level or model from the native chat composer applies it immediately to the exact selected Active session, using the existing audited commit and revision checks. Voice and typed permission/provider commands keep their review-and-confirm flow, and voice cannot relax a level. |
| W5 | **Approved, implemented:** compact shows the selected chat and passive, session-labelled attention for another session's question, approval or terminal outcome. Choosing attention selects that exact session before its question or approval becomes interactive; no other session's actionable card appears above the current composer. The separate current-interaction surface, its command box and microphone remain removed. App-wide prompts remain inline; opening another view does not switch back, and privacy withdraws a hidden question until it is explicitly reopened. The Sessions icon shows a waiting-question dot. With no selection, compact opens the most recently used Active chat. |
| W6 | **Approved:** the chat microphone is push-to-talk only, shown only while wake-word listening is off for any reason. The primary chat no longer offers literal dictation. An unassigned global push-to-talk hotkey is simply disabled. |
| W7 | **Approved:** the chat shows the complete assistant answer (rendered Markdown), not only its brief; **Full answer** still opens the interactive detail view. |
| W8 | **Approved:** **+** starts a new chat in place by committing one empty Active session named "New chat" and opening it. The separate unsaved draft was later retired. |
| W9 | **Approved, chat and voice replies implemented; model context deferred:** Kora's replies to commands become entries in the session conversation, not temporary notes. In typed chat, exact built-in command phrases and aliases run with or without a prefix, whether or not a model is available; `/` and assistant-name commands remain supported. Exact registered bundled prompt selections open their review form only. Other artifacts keep their prefix requirement. Voice is unchanged. Replies to commands not typed in a chat go to the current chat. Commands typed in a chat and spoken commands keep [Kora's reply in the chat](Security_Data_Flows.md#kora-chat-entries-w9-storage-foundation). Offering Kora entries as labelled KORA history context (excluding diagnostic, audit and permission-grant replies) is **deferred**: only Help and Version replies would qualify, and the safety requirements recorded there outweigh that value. Kora entries are never model context until a reply type worth sharing exists. |
| W10 | **Approved, implemented:** Kora messages that are not a reply to a command (for example failures, readiness or background status) appear on a dismissible status line above the chat's message box and are not kept in the conversation. The status line keeps its offers and task controls (actions, web results, read proposal, details, cancel and stop speaking). It follows the existing **Always show** setting and response timeout; dismissing hides only the current message. |

These are accepted product decisions. All of W1–W10 are implemented except the
deferred W9 model-context offer.

On 2026-12-08, the product owner approved exact unprefixed built-in command
matching in the Chat window's session message box, including commands with
side effects: "Typed text that exactly matches a built-in command always runs
it, with or without an AI model." The reason was: "Assistant name is not
required for typed prompts. That makes no sense as they are obviously
interacting with Kora." This supersedes W9's typed-prefix-only rule, not voice
activation, command reviews, confirmations, audit or model admission. No fuzzy,
partial or substring matching is added. Unmatched text remains an ordinary
model request; when no model is on or available for that session, keep the
unsent text and offer the guarded **Open Settings > Models** link. Registered
bundled prompt selection opens the existing private form only; source checks,
literal input, preview, exact session choice and separate submission remain.

### Session title and selection - 2026-12-06

The product owner directed that the session view must not show a "Select a session"
title. **Sessions** titles only the session list; the selected session's title sits
above its conversation.

| ID | Decision |
|---|---|
| W11 | **Approved, implemented:** while Sessions or the Chat window is presented, a session that can accept a message is always open. Showing either mode, refreshing or changing the filter opens the most recently used Active session on the loaded ordinary list page. When that page has no Active session, Kora starts one "New session" through the ordinary audited create path. An expanded list filtered to Done instead opens its most recently used Done row. Name search results are never chosen automatically ([selection](../src/Kora/SessionsViewModel.RecentChat.cs)). |
| W12 | **Approved, implemented:** the session title behaves the same in both modes: the heading in Sessions and the title of the Chat window's session switcher are hidden while the conversation has no message or Kora reply, and otherwise show the session name. The switcher stays available. Before the first message is submitted, a session named "New session" or "New conversation" (or the earlier "New chat", or unnamed) is renamed through the ordinary audited rename to the host-derived first line of the message. Only text that submission admits, including credential screening, is used. Named sessions are never renamed, and neither is a session with session instructions applied, because a rename retires that exact instruction binding ([naming](../src/Kora/SessionsViewModel.FirstMessageName.cs)). |

## Settings-routed single Submit and automatic hosted disclosure - 2026-11-27

The product owner directed: "There should be no ordinary submit vs copilot submit buttons. The settings would define which platform is used", "We don't need the user to confirm bytes. Just send the session. The only reason the message should be blocked (before sending) would be related to permissions/grants/allow-all", "The chat UI should only have one submit button" and "A voice command is implicitly submitted when the text is obtained". For sessions below Approve all, the owner chose automatic sending, with the hosted platform choice in Settings acting as the permission.

- Ordinary Submit resolves the [provider mode and service/model tuple](Model_Providers_Memory_And_Knowledge.md#hosted-service-model-and-compute-profile) from Settings or the session override. Hosted preferred sends to the resolved Copilot or Claude profile, Local only stays local, and Local first runs locally before offering the existing verified hosted handoff. Admission still re-resolves the exact profile and fails closed on drift ([route preview](../src/Kora.Application/Dependencies/ModelTurnHost.ConversationRoute.cs), [ordinary route](../src/Kora.Application/Hosting/SessionConversationService.SessionInstructions.cs)).
- Each hosted final request is admitted automatically at every session permission level, with no byte-review window. Host validation, captured final bytes, size bounds, exact destination/account/profile/session admission, cancellation, physical joins and egress enforcement remain unchanged. Every send writes the Requested and terminal transmission audit with reason `hosted-provider-settings`; Approve all additionally keeps its typed session audit ([admission owner](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs)). This supersedes the per-send review in the [Copilot live evaluation](#explicit-copilot-live-evaluation---2026-11-14) and Claude decisions.
- The per-provider Copilot, Claude and local-first Submit variants are removed from the chat surfaces. Hosted Settings-routed answers are tool-free in this increment; Copilot streams provisional text, Claude is buffered.
- Dictated text in a session composer is submitted through the same single Submit once insertion is confirmed ([dictation owner](../src/Kora.Application/Voice/ComposerDictationService.cs)).
- Follow-on increments, under the same direction: bounded earlier conversation messages sent with hosted turns, and folding the remaining clarification, web page, MCP, local-answer and metadata variants into the single Submit as permission-governed model tools.

On 2026-11-28, the product owner approved these bounded follow-on decisions:

- Newly retrieved single-Submit web, MCP and exact-session metadata results may enter the exact Settings-selected hosted turn after their existing tool/source-use gates and automatic audited physical disclosure. This does not reclassify retained LocalOnly history, memory, attachments or old results.
- Models may propose exact tool parameters within original-user intent, never authority. Metadata defaults to the current conversation; another subject requires an explicit original-user identifier/name resolved unambiguously by the host. Metadata uses the shared session permission/grant path rather than mandatory bespoke Confirm.
- Extend the Ollama, Copilot and Claude adapters for these governed tools. Unavailable runtimes remain unavailable; unsupported tools are omitted or denied without provider fallback.
- Remove **Answer locally (no tools)**. Settings selects the provider; an ordinary local Submit with no enabled effective tools uses the existing tool-free stream. Tool-enabled turns may remain buffered.
- Keep model-free MCP Invoke and Read/Preview as separately grouped non-submit actions with their existing permissions.

The product owner additionally approved independent exact-operation admissions under the original conversation intent for mixed clarification, page and metadata turns.
Each operation keeps its own native observation identity/revision and fresh applicable policy; clarification remains non-authorizing. This storage foundation does not itself enable those tools on Submit
([authority contract](Interaction_And_Sessions.md#durable-authority-and-typed-presenter-handoff), [boundary regressions](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteHostInteractionStoreTests.cs#L17)).

On 2026-11-29, the product owner chose to keep ordinary Copilot Submit tool-free and streaming while native tool transport remains unavailable.
Unsupported tools are omitted before context construction, including same-provider retries, not by retrying a rejected tool turn through a legacy adapter ([route](../src/Kora.Application/Hosting/SessionConversationService.HostedHistory.cs), [retry](../src/Kora.Application/Hosting/SessionConversationService.SessionInstructions.cs)).
The product restriction is superseded by [D10](#governed-copilot-conversation-tools---2026-12-03-d10) and [D13's composed signed-in admission](#signed-in-copilot-conversation-tool-admission---2026-12-05-d13). Separate tool-free routes retain pre-context omission and streaming.

For the new single-Submit resource path, the product owner additionally chose to retain resource-derived ASSISTANT answers in session history but omit them from later automatic hosted history.
Raw retrieved results remain confined to the admitted current turn; ordinary USER/history selection and legacy LocalOnly restrictions are unchanged.
This decision requires explicit host-recorded derivation rather than inference from answer prose; it does not itself enable resource tools.

The [portable bridge](../src/Kora.Application/Dependencies/CopilotModelTurnAdapter.cs) remains buffered and fail-closed for exact tool contexts. Native JSON/SSE projection, callback holding/drain and physical three-exchange fit still require separate evidence; the host does not select provisional streaming for a tool-enabled turn ([dispatch](../src/Kora.Application/Dependencies/ModelTurnHost.Questions.cs)).

The clarification, page, MCP and metadata model submissions now share ordinary Settings-routed Submit.
The dedicated clarification buttons and their handlers are removed from Sessions/compact; real legacy API consumers remain
([ordinary owner](../src/Kora.Application/Hosting/SessionConversationService.cs), [legacy owner](../src/Kora/SessionsViewModel.QuestionContinuation.cs)).
The product owner additionally approved preserving bounded multi-field forms through ordinary Ollama `ask_user`, alongside its existing admitted tools.
Forms remain local-only, isolated and once per task; Claude and Copilot forms remain unsupported. [D13](#signed-in-copilot-conversation-tool-admission---2026-12-05-d13) admits ordinary Copilot's existing non-form clarification.
Existing field limits, complete explicit submission, voice/review/source fences and the 32 KiB physical/64 KiB cumulative local budgets are unchanged
([form admission](../src/Kora.Core/Dependencies/ModelToolProtocol.Forms.cs), [budget owner](../src/Kora.Core/Dependencies/ModelToolProtocol.InputBudget.cs)).

The local-answer button remains absent on all three conversation surfaces. With every effective tool, including `ask_user`, disabled,
ordinary local Submit normalizes to None and preserves tool-free streaming without widening captured limits
([restriction owner](../src/Kora.Application/Configuration/McpCapabilityPreferences.cs)).
The product owner explicitly retained the remaining-work, reviewed-instruction, retained-attachment and conversation-notice actions,
direct MCP inspection, and the Submit disclosure's Queue/Stop-and-send choices
([current Chat surface](../src/Kora/SessionInteractionView.axaml), [compact](../src/Kora/CompactSessionWindow.axaml),
[menu](../src/Kora/PromptSubmissionMenu.cs)).
Implementation does not establish provider/runtime qualification.

The next bounded increment admits one explicit original-user clarification in
ordinary local Submit before/after admitted observations, through the existing
question and permission owners. The product owner selected compact framing under
the unchanged 32 KiB cumulative input cap, not a budget increase. Context version
2 preserves exact catalogue metadata binding and legacy readability
([transport contract](Local_Inference.md#native-tool-message-transport-boundary),
[submission owner](../src/Kora.Application/Hosting/SessionConversationService.cs)).
Hosted ordinary tools and removal of the remaining submission variants are still
separate increments, not delivered by this local clarification change.

The following bounded Claude increment admits ordinary Settings-routed
clarification and the existing observation/navigation catalogue through the
same permission and question owners. One isolated question can occur before
or after complete observations; a spent question is no longer advertised.
Models cannot answer their own question or create approval
([adapter](../src/Kora.Application/Dependencies/ClaudeModelTurnAdapter.cs),
[native mapping](../src/Kora.Windows/Dependencies/ClaudeToolMessages.cs)).
Its versioned native USER frame preserves the unchanged original input,
selected whole hosted-eligible history, constraints and output bound, while
policy and native tool schemas occupy their separate validated fields.
Local preparation and execution use the same frame, including empty history.
Three initial framing charges are reserved before selecting older history;
actual continuations remain cumulatively charged under the unchanged 32 KiB
cap. Typed and activated-voice deterministic sequences retain the actual final
answer, transmission audits and physical joins
([framing contract](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs),
[byte regression](../tests/Kora.Windows.IntegrationTests/Dependencies/ClaudeMessagesRuntimeTests.Observations.cs),
[complete interaction](../tests/Kora.Windows.IntegrationTests/HostedClaudeSessionRequestTests.Questions.cs)).
Ordinary Copilot tools, web/MCP/metadata bridges and the remaining button
removals are not delivered by this increment. Runtime/provider qualification
remains separate.

For the following metadata-only slice, the owner chose exact subject read/source-use permission **before** observing and freezing fresh work, not a pre-observed counts preview. Ordinary Submit uses the admitted Settings-selected Ollama or Claude profile; another subject must be named or identified in the original USER input and resolved unambiguously by the host
([operation](../src/Kora.Application/Tools/ConversationMetadataTool.cs), [immutable review](../src/Kora.Application/Tools/ConversationMetadataReview.cs)).

This slice removes the separate metadata-submit controls, preserves the explicit command's legacy local-only contract, and produces execution-bound fresh-result correlation and retained answer lineage. Existing permissions, reusable grants, Model review, audited Approve all, complete budgets and passive source/authority validation remain mandatory. Web/MCP routing and Copilot native tools remain separate
([complete interaction](Interaction_And_Sessions.md#governed-metadata-through-ordinary-submit), [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SessionMetadata.cs)).

The owner then selected the complete web-page vertical slice. Ordinary Submit now routes one fresh exact-page request through the selected admitted Ollama/Claude turn, with existing page permission before DNS and provider/current-turn result-use binding. Page grants, explicit Model-review page approval, audited Approve all, public-address/redirect restrictions and complete budgets remain unchanged. The separate page-submit controls are removed; legacy LocalOnly commands/results are not promoted, resource-derived answers remain excluded from later automatic hosted ASSISTANT history, and Copilot tools/MCP remain separate
([interaction](Interaction_And_Sessions.md#governed-web-pages-through-ordinary-submit), [operation](../src/Kora.Application/Network/ConversationWebPageTool.cs), [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.WebPage.cs)).

For the following complete MCP slice, the owner approved compatible original-task prompt guidance as inert tool-result text, never promoted conversation roles or authority. The owner also chose reuse of a current explicit server/account selection; otherwise a native original-user chooser is required before any server call.
Ordinary Submit admits one exact MCP tool/resource/template/prompt proposal through the existing permission, grant, separate result-use and audited Approve-all owners. Fresh results use the selected admitted Ollama/Claude turn and retain derived-answer lineage; [D13](#signed-in-copilot-conversation-tool-admission---2026-12-05-d13) adds the signed-in Copilot route.
The four MCP-only model-submit controls are removed, while direct inspection and legacy local-only commands remain. No account, mapping, runtime or provider is qualified by this integration.
([interaction](Interaction_And_Sessions.md#governed-mcp-through-ordinary-submit), [source chooser](../src/Kora/ConversationMcpPresenter.cs), [operation](../src/Kora.Application/Mcp/ConversationMcpTool.cs), [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ConversationMcp.cs)).

The owner chose "Include earlier USER/ASSISTANT messages from this session, limited to fit the request size". On 2026-11-27, the owner further selected a separate hosted-history envelope contract preserving reviewed LocalOnly history, and exclusion of LocalOnly-derived and unknown-source ASSISTANT answers.

- The [hosted history contract](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs) includes original USER bodies and provably eligible retained ASSISTANT answers from successful same-session turns, considering newest messages first and emitting chronological whole messages. It omits non-fitting older messages within the existing 16-item / 32768-UTF-8-byte complete envelope bound.
- Existing hosted execution provenance establishes eligible ASSISTANT admission; local answers lack general persisted source-classification proof and remain excluded. HOST, failed/denied/cancelled outcomes without answers, questions, approvals, drafts, attachments, memories and other sessions are not context. No existing LocalOnly source is reclassified.
- The [host owner](../src/Kora.Application/Hosting/SessionConversationService.HostedHistory.cs) revalidates exact retained sources through physical sends and answer commit. Copilot retains its serialized-envelope prompt; the [Claude tool-free mapping](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.cs) sends that complete envelope as inert USER input with an exact final-wire guard. No portable MEAI multi-turn contract is added.
- Local routes, Local first's local step, request-only profiles, customization and separately reviewed context routes remain unchanged. Retention is not renewed authority; provider/runtime qualification and physical request budgets remain independent.
- The owner additionally chose to honor both envelope and Claude physical input bounds using exact provider preparation. The [Claude preparation seam](../src/Kora.Core/Dependencies/IClaudeHistoryInputPreparation.cs) measures SDK-generated Messages and Count Tokens bodies locally, with no HTTP transmission or fabricated answer. The [host](../src/Kora.Application/Dependencies/ModelTurnHost.HostedHistory.cs) binds the qualified profile/session; older whole messages exceeding that combined byte charge are omitted before admission.

Runtime/account evaluation admission, entitlement, possible charges and production qualification remain separate; this decision enables no unavailable provider.

## Voice-to-action interaction - 2026-11-27

The product owner recorded the following decisions for the approved
[voice-control outcome](MVP_Scope.md#approved-core-outcomes). Kora owns wake
admission, microphone lifetime, destination routing and request review; actions
remain governed tools, MCP and skills.

- **R1 (2026-11-27):** the Kora wake word must work when the chat window is
  not in the foreground. For example, the user is working in another
  application and says "Kora, …" without first switching to Kora.

| ID | Decision |
|---|---|
| D1a | **Approved (a):** global push-to-talk hotkey, configurable, default unassigned. |
| D2a | **Approved (a):** when Kora's chat window is foreground, preselect that chat in the destination review; acknowledgment is still required. The 2026-10-25 decision stands. |
| D3a | **Approved (a):** reopen the microphone once for a spoken "send" / "cancel", as an opt-in device preference, default Off. |
| D4b | **Approved (b):** in an **Approve all** session, skip the request review and submit after a spoken readback only. |
| D5b-modified | **Approved (b, modified):** when Kora is not foreground, Kora tries to decide whether the last selected (current) chat is the intended target, given the request content. It may identify a more appropriate Active chat instead. The chosen chat is preselected; "send" is still required unless D4 applies. The spoken name route (D5a) remains as the explicit override. |
| D6a | **Approved (a):** voice-originated reviews are shown without taking focus; working in another application does not retire them. |

The product owner also answered these questions on 2026-11-27; these answers
constrain the decisions above:

- **Q1:** replace per-request advice consent with a **standing opt-in
  preference, default Off**, for voice requests.
- **Q2:** when inference is unavailable, **preselect the last selected chat
  alone**.
- **Q3:** Approve all skips the review **only for foreground or named
  destinations**; an inferred destination still needs "send".
- **Q4:** the **destination chat's** Approve all level applies, revalidated at
  submission.

D2a keeps [Adaptive interaction and routing - 2026-10-25](#adaptive-interaction-and-routing---2026-10-25);
D5b-modified refines that record for voice-originated destination preselection,
not unconditional submission to an inferred chat. The explicit spoken name
override is `Kora, in <chat name>, <body>`.
The [speech-input focus-retirement text](Speech_Input.md#admitted-wake-utterance-routing-source-only)
and [session-routing no-guess text](../docs/session-routing.md#choose-acknowledge-correct-submit)
are to be updated by the later I7 and I8 implementation increments respectively,
not by this transcription.

These are accepted product decisions, not implementation, enablement or
qualification evidence. Existing privacy, authentication, ownership and
protected-call boundaries remain in force. The reviewed spoken-command owner
retired in #985 stays retired; these decisions do not revive that route.

## Grant-free Approve all session mode - 2026-11-26

The product owner approved these amendments to [Session Permission Levels](Session_Permission_Levels.md). This extends the existing Approve all level, not a fourth level, global grant or new executor.

- Apply the current exact-session policy to every effectful route: MCP, web pages, clipboard, bundled actions including Lock, and hosted requests.
- In Approve all, do not evaluate or consume existing admission grants and create no grants. Review all and Model review retain their grant-first semantics.
- Automatically approve Kora-owned action, local MCP process, exact script and protected-control reviews, MCP result-continuation consent, and data-disclosure consent. This includes every hosted Copilot/Claude final request, follow-up and retry, remote MCP arguments, web addresses and selected definitions sent to Copilot.
- Preserve host validation, immutable final-byte capture and bounds, exact destination/account/profile admission, physical joins and egress enforcement. Only the human prompt is skipped.
- Require a trusted typed session audit for every automatic approval, including approve-all basis, exact request/session/task and proposal/action/effect identities, policy revision, skipped-prompt category, binding/content digests and grants-not-evaluated. Disclosures also bind destination/account/profile and actual request-body digests. No raw content; audit failure blocks admission.
- Add a device-local Settings default for genuinely new sessions, initially Review all. Existing sessions change independently through native UI, exact text or activated voice commands; show the applied current-session level in chat.
- Keep microphone, credentials, OS/UAC/provider authentication, memory admission, privileged lifecycle confirmations and hard denials unchanged. No unavailable provider, transport, reviewer or contained runner is enabled by this decision.

The [permission owner](../src/Kora.Application/Interaction/SessionPermission/HostAuthorizationService.SessionPermission.cs), [typed automatic audit](../src/Kora.Core/Auditing/AutomaticApprovalAudit.cs), [final MCP transport seam](../src/Kora.Windows/Mcp/McpHttpConnection.cs) and [new-session preferences](../src/Kora.Application/Configuration/SessionPermissionDefaultPreferences.cs) own implementation. Implementation validation and runtime qualification remain distinct.

## Portable MEAI model transport contract - 2026-11-26

The product owner accepted **P1-core-meai**: `Microsoft.Extensions.AI.Abstractions` types are allowed in Core's model transport contract ([portable boundary](Architecture.md#platform-boundaries-and-support), [Core reference](../src/Kora.Core/Kora.Core.csproj)).
The existing Claude observation/clarification interaction consumes the MAF bridge's validated MEAI USER/history companion instead of reconstructing it from canonical messages ([bridge](../src/Kora.Application/Dependencies/AgentFrameworkModelChatClient.cs), [native mapping](../src/Kora.Windows/Dependencies/ClaudeToolMessages.cs)).

`ModelContextEnvelope` remains the sole input policy/serialization authority. Canonical protocol validation, exact call/result identity, serial rounds, cumulative byte charges, deadlines and owned transport joins remain required ([request contract](../src/Kora.Core/Dependencies/ModelToolRequest.cs), [canonical protocol](../src/Kora.Core/Dependencies/ModelToolProtocol.cs)).
MEAI content is not approval, tool execution or egress authority. Each physical Count Tokens/Messages POST retains its own host admission and strict raw guard ([physical handler](../src/Kora.Windows/Dependencies/ClaudeSdkRequestHandler.cs)).
Ollama's SDK-native tool mapping is unchanged; this decision does not admit its lossy MEAI tool mapper, provider SDKs into Core, new operations or runtime qualification ([local mapping](Local_Inference.md#native-tool-message-transport-boundary)).

## Explicit native Ollama live evaluation

**Superseded 2026-12-04** by [Development Preview removed](#development-preview-removed---2026-12-04):
local model answers no longer need an evaluation review. Retained as history.

The product owner explicitly selected "Add explicit, native-reviewed Ollama evaluation
admission (recommended for agent authoring)" when requesting provider testing.
This admits a separate, opt-in evaluation path for existing governed conversation
and owned-agent proposal workflows. It does not accept release qualification,
enable providers automatically, expand tool permissions or authorize publication.

The host, not an extension or provider response, owns native review, separate
confirmation, exact runtime/account/session/process/model binding, typed audit,
one-hour volatile authority, revocation and physical quiescence. Inspection reads
only supported fixed-loopback metadata; no process start, download or inference
is part of setup. Unsupported profiles remain unavailable without fallback.
The complete interaction is inspect, review limitations, explicitly consent and
confirm, refresh/select/save the labelled evaluation profile, then use the existing
governed request/proposal interaction. Proposal adoption and Save remain separate.

Quality, latency, offline-egress, containment and integrated-host release proof
remain incomplete. Evaluation uses its own admission gate and no release evidence;
privacy/ownership loss, exact subject drift, expiry, revocation and restart close
availability. Native controls disclose these residual assumptions before consent.
See [the owning contract](Local_Inference.md#explicit-native-ollama-live-evaluation)
and [current model choice](../docs/settings.md#models).

## Explicit Copilot live evaluation - 2026-11-14

**Superseded 2026-12-03** by [persistent provider sign-in](#persistent-provider-sign-in---2026-12-03): runtime path entry, SHA-256 review, one-hour approval and pasted tokens are retired. The record below is historical.

The product owner explicitly authorized "Yes — implement opt-in live evaluation
in Settings and chat" after distinguishing it from qualification-backed
production admission. This admits Settings runtime review, independent private
account verification, advertised-model selection and the existing explicit
Copilot conversation route, not automatic hosted execution.

The host captures and holds the exact local executable read-only, allocates
private runtime paths, audits explicit native runtime/account-use approval and
expires runtime admission after one hour. Tokens/catalogues remain volatile;
every physical content-bearing request still requires its own existing final
disclosure review and current account/profile/session/host authority.
Evaluation registration is explicitly distinct from all-path lifecycle
qualification. It cannot qualify another provider or create a hosted fallback.

This is an explicit evaluation-only exception to the prerequisite for a
production-qualified Copilot offering, not Gate 0 acceptance or permission to
claim completed network/storage/lifecycle evidence. Runtime provenance,
compatibility, terms, entitlement and possible charges require explicit user
review; there is no enforced monetary cap or proven process containment.
Normal releases remain unqualified, and evaluation stays unavailable until
explicitly admitted in the current process. See the
[complete user workflow](../docs/copilot-requests.md) and
admission source (since removed).

## Exact opted-in Details presentation question - 2026-11-06

The product/security decision explicitly approved P1 and end-to-end implementation and protected PR delivery: a separate durable, host-owned, non-executing presentation control for one newly finalized exact foreground result.
The original task stays sealed; ordinary interaction and conversation-question terminal gates are unchanged ([binding](../src/Kora.Core/Presentation/DetailsOfferBinding.cs), [specific admission](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.DetailsOffers.cs)).

The four approved decisions are independent source-bound authority; explicit request-local opt-in rather than implied permission from old Offer settings; non-substantive bookkeeping without activity/retention renewal; and one offer application-wide, one attempt per opted original, with a nonrenewing maximum of 60 seconds clipped to existing source/session deadlines.
No automatic microphone capture is authorized.

The complete operation is original request review/confirmation, genuine retained foreground answer, fixed Yes/Not now question, then exact native Details reveal or retirement.
Native and admitted typed/current-name-activated answers share one owner; original input origin and actual answer channel remain distinct ([operation owner](../src/Kora.Application/Presentation/DetailsOfferService.cs), [input binding](../src/Kora.Application/ViewModels/MainViewModel.DetailsOfferQuestion.cs)).

This decision does not enable default unsolicited hands-free offers, prefix-free capture, new global preferences, provider/renderer profiles, background/history replay, task execution or source/egress consent.
Durable question/decision history and content-free audit retain their existing independent domains; the exact presentation control is retired before due lifecycle processing rather than bypassing other live-work holds ([retention owner](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Retention.cs)).

## Bounded explicit Claude clarification - 2026-10-29

The product owner answered "Approve" to the separate explicit Claude-only clarification operation and end-to-end implementation/ready-PR delivery. This supersedes the earlier hosted-question exclusion only for the [bounded interaction](Interaction_And_Sessions.md#explicit-hosted-conversational-clarification---2026-10-29), not ordinary text, observation or streaming requests.

The host may present one bounded question using the existing canonical question/session/native and eligible activated-voice reply services ([host owner](../src/Kora.Application/Hosting/ConversationQuestionContinuation.cs)).
The canonical stored answer and unchanged original request may continue only after fresh separate native consent for every physical Count Tokens and Messages POST. An answer is lower-trust user data, never approval or transmission authority ([physical review](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs)).

No observation tools, source access, history, memory, attachments, web, MCP, agents, automatic egress or retry are admitted by this operation ([dedicated mode](../src/Kora.Core/Dependencies/ModelToolMode.cs)).
Copilot/Codex clarification stays unsupported. Default/tool-free and streaming behavior, independent provider/account approval, production availability and qualification remain unchanged ([provider guard](../src/Kora.Core/Dependencies/ModelToolProtocol.Questions.cs)).

## Automatic reviewed local source-use admission - 2026-10-29

The product owner explicitly approved: "Approve this bounded automatic LocalOnly
risk-admission policy and deliver it end to end". This independent decision
applies only to the existing single-file, volatile-folder, retained-attachment,
web-result, diagnostic-page and MCP-observation grounded-answer consumers.

The host may admit their exact reviewed content as **private LocalOnly** under
the [versioned risk-admission contract](Security_Data_Flows.md#reviewed-localonly-source-use-risk-admission).
Complete bounded credential/secret screening is best-effort assistance, not
proof of non-sensitivity or a general affirmative classifier. Ordinary sensitive
personal/business content may be processed locally; arbitrary secrets may be
missed. Detected risks have no override. Incomplete screening, invalid inputs
and unknown/stale authority fail closed.

This explicitly replaces these consumers' unspecified affirmative-classifier
prerequisite, not their source-use policy, independent one-shot consent, exact
source/question/payload binding or live source/channel/privacy checks. No user
classification attestation, accepting default, source recapture, new utility,
provider enablement or hosted fallback is introduced. Existing retention,
no-tools execution and physical resource joins remain unchanged.
The clipboard permission-only exception remains separate and unchanged.

## Product scope realignment - 2026-10-21

The product owner approved the [core outcomes, feature-admission rules, retirement scope and delivery order](MVP_Scope.md#product-admission-and-realignment). That section is the authoritative disposition; this register does not duplicate its inventory.
Record a new product decision before materially expanding scope or reopening retired work. Technical readiness, qualification and historical implementation do not establish product suitability.

Existing security, provider, storage and qualification decisions below remain in force. Removing unnecessary product surfaces does not waive their consumed controls or authorize deleting retained data/audit evidence.

## Adaptive interaction and routing - 2026-10-25

The product owner approved one primary compact/expanded interaction window with a
left-hand session list and readable selected-conversation content. Selection supplies
context, not an unconditional destination for general voice: relatedness routing remains
valid in both modes, while explicit session composer/named input wins. This supersedes
the discussion's intermediate selection-as-voice-lock proposal.

The initial bounded UI approval did not require automatic matching or
model-visible list context. The
[workspace boundary](UI_Workspace_And_Windows.md#adaptive-primary-interaction-window---2026-10-25)
and [routing contract](Interaction_And_Sessions.md#proposed-relatedness-routing)
record the subsequent reviewed implementation and remaining runtime gates.
Question/approval authority, privacy, retention and provider qualification are unchanged.

## Integrated session content pane - 2026-10-25

The product owner approved a contextual content pane inside the primary expanded
sessions window as the default for complex results, rather than another top-level
detail/artifact window. Session list, persistent conversation/composer and Details
appear together with a resizable conversation/Details divider. The owner selected
a minimum expanded-window width rather than stacking or Conversation/Details tabs;
resizing/expansion cannot hide the message pane. Show/Hide details controls visibility,
and Show is disabled when the selected session has no available admitted detail
references. Each conversation entry may link to different exact results in that same
pane. Explicit session-command log/audit results can reuse it under the existing
Evidence and independent retention contracts. The first increment adds no detachable
content windows.

This advances the existing readable-results and independent-conversation outcomes.
Kora owns placement, exact session/item binding, private disclosure and trusted
controls; extensions supply admitted content, not window or approval authority.
The [workspace contract](UI_Workspace_And_Windows.md#integrated-session-content-pane---2026-10-25)
owns interaction and layout; [information display](Information_Display.md#detailed-information-surface)
owns the passive renderer shell and existing admission/fallback boundaries.
Static HTML and live websites remain distinct renderer/security capabilities even
when presented in the same content area.

This supersedes the separate-window default for session result/detail viewing.
The bounded native-reader migration now implements retained USER/full ASSISTANT,
selected activity, ordinary current-response and explicit session log/audit details
inside that primary window, with brief-answer offers and unchanged full sources.
Standalone embedded documentation and specialized native previews remain supporting
surfaces. General result routing and embedded-browser enablement remain
gated; authoritative questions/approvals and management surfaces are not redesigned
by this decision. The workspace contract records the exact delivered subset and
deterministic evidence separately from renderer/provider/native qualification.
The later [ordinary passive rendering decision](#ordinary-passive-native-rendering---2026-12-06)
supersedes this decision's earlier Mermaid enablement hold only for the bounded native profile.

## Ordinary passive native rendering - 2026-12-06

The product owner admitted `native-mermaid-v1` and `static-html-v1` as ordinary
bounded passive native presentation. Their rendering availability is independent
of installed native and RC qualification; no qualification evidence is fabricated
([admission contract](Acceptance_Criteria.md#ordinary-capability-admission---d13)).

The default Details route offers supported Mermaid flowchart, sequence and class
diagrams only after **Render selected Mermaid diagram**. An explicitly
host-admitted immutable static-HTML item renders its strict native fragment
subset; ordinary text and Markdown cannot self-classify as HTML
([Mermaid](../src/Kora/Diagrams/MermaidRenderer.cs),
[static HTML](../src/Kora/StaticHtmlDetailRenderer.cs)).

Grammar/output/resource limits, explicit-action-only Mermaid rendering,
complete exact-source fallback, privacy/session/revision/generation checks,
cancellation and actual worker joins remain mandatory. No browser, scripts,
external navigation/network, neighbouring files, plugins or new settings are
admitted ([owning display contract](Information_Display.md#mermaid)).

Rich static-HTML clipboard qualification remains separate and defaults to false.
Ordinary rendering supplies no rich clipboard format; permitted Copy all uses
complete semantic plain text. Exact-source/selection copy and existing
current-response/retained-conversation copy restrictions remain unchanged.
Installed keyboard/screen-reader/theme/DPI, paste-consumer and RC qualification
remain unmeasured, not waived
([copy boundary](Information_Display.md#strict-native-static-html-implementation-boundary)).

## Clipboard explanation permission - 2026-10-28

The product owner explicitly approved the built-in clipboard tool's permission
grant as sufficient source-use authority, with denial, Once, Session and permanent
approval scopes. The user is responsible for sensitive material placed in the
clipboard and explicitly submitted to Kora; no clipboard-specific content
classification or analysis is required. This supersedes the earlier requirement
for an affirmative sensitivity classifier and does not add a separate user
classification attestation.

The [clipboard data-flow contract](Security_Data_Flows.md#delivered-r07-local-clipboard-preview---2026-10-07)
owns the exact boundary: each reviewed snapshot still requires its own one-use
local-model confirmation, independent of the reusable tool grant. Local-only,
no-tools execution, private volatile presentation, expiry, revocation, actual
resource joins and independent runtime qualification remain mandatory.
This advances approved model interaction and readable results; the host owns
clipboard permission and native disclosure, not an extension-provided classifier.

The user's clarification also requires a grant before the clipboard tool reads,
not only before explanation. The [read workflow](../src/Kora.Application/Context/ClipboardReadWorkflow.cs)
consumes and revalidates a separate `clipboard.read` grant before native access.
Original input and built-in implementation are not permission exemptions.
Model-generated tool, skill, agent or script requests convey no execution authority;
the host must validate applicable permission before execution, never execute a proposal as approval
([grant rules](Internal_Model_Tools.md#grant-and-feedback-rules)).

## Ordinary capability admission - 2026-12-05 (D13)

The product owner directed that there be no development-specific options:
"All features are delivered and available to the user for validation, testing
and fixing." This supersedes the 2026-11-13 downloadable preview policy.

Every build uses the existing reviewed Ollama evaluation, current-host verified
prepared Kora-name assets and exact Prepared contained AppContainer worker.
There is no preview build flag, separate opt-in, setup dialog or caption.
First-ever microphone consent remains a click; explicit listening consent and
privacy/lock/ownership/call/hold gates, exact runtime setup review, per-package
grants, computer-power confirmation, typed audit, user off switches and resource
joins remain mandatory. Unknown readiness is unavailable, not a fallback.
Model quality, acoustic accuracy and RC evidence remain unqualified where
unmeasured ([admission contract](Acceptance_Criteria.md#ordinary-capability-admission---d13),
[wake regression](../tests/Kora.Windows.IntegrationTests/Audio/HandsFreeSetupTests.cs),
[worker regression](../tests/Kora.Windows.IntegrationTests/Skills/WindowsBundledRuntimeSetupTests.cs)).

*Wake restart verification (product owner, 2026-12-05):* with **Listen for "Kora"**
on, Kora verifies the prepared data automatically when it starts; this satisfies
"Restart requires Verify". If verification fails, wake stays off with a plain
message, the setting stays on, and listening still needs the existing consent.

*On-device answers (product owner, 2026-12-05):* on-device answers don't need
the reviewed Ollama evaluation or its one-hour admission. Any installed model
chosen through the per-provider model picker answers through the exact running
runtime, with the runtime identity and health checks kept. The on-device label
remains in **Full answer**, not in the chat message list (2026-12-30). The
[Development Preview removal](#development-preview-removed---2026-12-04) applies.


## Decision inventory

| ID | Decision | Owner | Due before | Status | Required evidence |
|---|---|---|---|---|---|
| D-001 | Hosted adapter/control-point viability for Copilot, Claude, and Codex | Runtime engineering lead | Each adapter's enablement | Open per adapter; Claude and Copilot are offered through [persistent native sign-in](#persistent-provider-sign-in---2026-12-03) without lifecycle qualification; historical Copilot RT1 and bounded RT2 do not close all-path admission or qualify new bytes; hook-only rejected; Codex remains proposed | Apply the [hosted-service proof](Architecture.md#hosted-service-integration-proof) independently to exact adapter/runtime versions and account classes. Preserve both Copilot artifact pins and [RT2 handoff](../experiments/r02-runtime-lifecycle-proof/EVIDENCE.md#handoffs). Copilot evidence cannot qualify Claude/Codex. Prove final request/tool/context control, storage/diagnostic/endpoints, cancellation, isolation, and exact model/reasoning/context catalogue mapping; qualify applicable lifecycle paths and approved execution PV1 before production admission. |
| D-002 | Local wake detector, endpointing, activated transcription, and playback rejection | Speech engineering lead | Offered speech-profile enablement | PocketSphinx/Silero "Kora" profile offered under [D13](#ordinary-capability-admission---2026-12-05-d13) after current-host verification, with the [Listen for "Kora"](#field-enabled-kora-wake-word---2026-12-02) setting; acoustic qualification and custom names open; [first additional transcription profile proposed](#first-additional-local-transcription-profile---2026-12-22) | [Speech-input direction and admission evidence](Speech_Input.md#approved-development-direction-and-remaining-admission-evidence); redistribution/licence review, packaged Windows assets, recall/false activation, CPU/memory, immediate-command preservation, self-activation tests; apply I/E/Q, not a monolithic implementation block |
| D-003 | Local inference baseline | Runtime engineering lead | Slice A2 acceptance | Open, release-blocking; R02 identity/licence metadata and unavailable-path evidence recorded; candidate unqualified | [R02 local-inference outcomes and plan](Local_Inference.md): pinned candidate, distribution review, agreed budgets, actual CPU-floor quality/performance/context/cancellation and network-blocked successful answering; owner-reviewed selection |
| D-004 | Management inference provider envelope | Runtime engineering lead | Model-assisted management enablement | Open, release-blocking for production model-assisted management; released-profile .NET MG1 envelope passes, historical witnesses unchanged | Carry MG1 bytes/deadline/admission/no-retry/Unknown quarantine to R13 using R04 host contracts. Applicable RT2 and management PV1 still require approved account/tier/terms, actual concurrency, quota/rate limit and defensible billed-cost evidence. Byte limits do not bound billed reasoning; deterministic fallback is independent. |
| D-005 | Unsigned Windows package and notify-only maintenance | Release engineering lead | First production-accepted binary candidate | WiX MSI/custom Burn binary packaging, POC release automation, managed-source build-only tooling and immutable source-tool packaging/channel resolution implemented; source activation/installed/protection acceptance open, production release-blocking; historical NSIS receipts retained | Approved unsigned beta/stable POC publication is not D-005 closure. Static acquisition binds complete tool bytes to canonical exact-source Git identity; production excludes drafts/prereleases, preview explicitly admits published prereleases, and neither executes downloaded code. CI gates, per-release native/redistribution review, lifecycle/logon/upgrades and actual runtime/identity/protection trials remain required; follow R02-D01 through R17-D03 below. No install-capable updater; future signed-metadata trust is separately gated. |
| D-006 | Optional frequent-speaker learning and verifier | Security and speech leads | Before advertising learned-speaker/owner-aware capability | Accepted optional direction; bounded local personalization/resource choices approved 2026-10-22; engine/privacy proof open | Separate consent, local protected per-SID/device learning, measured recognition benefit, bounded updates/resources, predominant-speaker/drift/playback quality, reset/delete and privacy evidence; separately enrolled verifier FAR/FRR/anti-spoof proof and protected OS workflow |
| D-007 | Supported Windows/reference hardware matrix | Product and test leads | Slice A1 acceptance; inference qualification before A2 | Open, release-blocking; R02 development inventory is not floor qualification | Windows versions, named reference CPU/RAM, microphones/headsets, accessibility baseline, test machine ownership and reproducible environment; [R02-L1/L3](Implementation_Roadmap.md#r02-local-inference-continuation) supported CPU-only inference-floor evidence; [exact-profile speech qualification](#first-additional-local-transcription-profile---2026-12-22) |
| D-008 | Approval/grant implementation and audit model | Security engineering lead | Before general side-effecting execution | Accepted scopes/lifetimes and [session-level direction](Session_Permission_Levels.md); enforcement open, release-blocking | Exact use, independent perpetual retention; levels/reviewer/consent; call migration; atomic audit/lifecycle; all-route and race proof |
| D-009 | Durable session/evidence storage, lifecycle and deletion | Storage and security leads | Revised Slice A3 implementation | Owner-approved standard SQLite/private profile baseline; encryption/key/rekey prerequisites superseded; bounded actual task store delivered, composed evidence/schema/lifecycle acceptance partial | Supplied LocalApplicationData and effective ACLs, pinned standard SQLite, versioned schemas, ordered durable events, W3C/call-time correlation, independent log/audit/span/link persistence and retention, explicit recovery/gaps, copy disclosure, lifecycle/deletion and no replay; D-008 audit authority remains separate |
| D-010 | Concurrent sessions and resource coordination | Runtime engineering lead | Revised Slice A3 implementation | Accepted bounded concurrency; Node and scoped .NET RT1 conversation topology measured, production isolation/budget proof open | Approved provider concurrency budgets, proposed two-slot baseline, one task per session, canonical shared/exclusive resource leases, outside-change revalidation, fair scheduling, cancellation/unknown-effect races; loopback conversations are not execution-slot proof |
| D-011 | Shared interaction, session routing/history and evidence tools | Product and application leads | Revised Slice A3/A4 implementation | Accepted UX direction; bounded workspace/routing/Details implemented, broader protocol/integration qualification open | Voice/UI/mixed structured questions and exact grants, compact/list-plus-conversation workspace with integrated passive Details and separate authoritative reviews, minimal Active-session routing context, per-session Logs/Audit/All Evidence across traces, trace-tree/link navigation, bounded cited search/reasoning and gap status, provenance/egress, foreground voice versus addressed UI races |
| D-012 | Windows-session trust model and accepted voice boundary | Product and security leads | Design acceptance; enforcement before associated capability release | Accepted direction; implementation evidence outstanding | Enabled verbal input trusts the active unlocked profile, not speaker identity; no compulsory biometrics/PTT/UI for ordinary voice; scoped grants, call origin/reuse gates, intent/content separation, containment and truthful recovery tests |
| D-013 | Windows worker and protected-deployment containment | Security and Windows engineering leads | R11 execution admission; R17 protected-deployment acceptance | Best-effort transitive tracking/review direction accepted 2026-10-06; technical admission open, release-blocking; strict ACL/no-child profiles rejected | Exact manifest-listed script review/grants, honest transitive gaps/user responsibility, attributable OS network denial, effective app/worker identities and protected-root/runtime ACLs, aliases/TOCTOU, fixed-control feasibility, truthful receipts and descendant/crash shutdown |
| D-014 | Local/hosted provider modes, hosted compute profiles, user memory, and grounded knowledge | Product, runtime, storage, and security leads | Provider selection UX before R08 exposure; durable memory before cross-session recall; knowledge policy before R26 reasoning | Accepted direction; bounded host/adapters, native session memory, provider configuration and reviewed-context workflows implemented; production qualification, automatic recall, index/media and hosted grounding remain open | Follow [the provider, memory, and knowledge contract](Model_Providers_Memory_And_Knowledge.md): explicit Local only/Local first/Hosted preferred modes, independently qualified Copilot/Claude/Codex adapters, service/model/reasoning/context catalogue choices, app defaults with sparse session overrides, session-default unscoped mutations, explicit one-turn/app scopes and immutable per-turn resolution, one provider per turn, reviewed handoff not based solely on confidence, inspectable/deletable memory, provider-independent retrieval, exact hosted excerpt egress, validated citations, hostile-content isolation and index lifecycle/deletion. Configuration, memory storage and source review do not qualify a provider or authorize disclosure. |
| D-015 | Unified action catalogue | Product and security leads | Before catalogue implementation or caller-lane expansion | **Proposed; not accepted** | Review the [catalogue proposal](Unified_Action_Catalogue.md): typed user-click/voice/text/model lanes, one host pipeline, user-only decisions, merged-route migration map and open questions. No code or new runtime authority. |

The [Internal Model Tool Catalogue](Internal_Model_Tools.md) is the exposure inventory for D-001/D-008/D-011.
Registry/schema/lane coverage, unavailable-tool exclusion, and host-only boundaries are release evidence, not implied by an SDK's native tool support.

## Roadmap Dependencies

R01's initial-release policy reconciliation was approved on 2026-10-05 and is
recorded below. This closes design discrepancies, not runtime or release proof.
The deferred standalone-application rollback question is due before R27, not
before ordinary read-only tools or fixed bundled actions.

| Decisions | Primary roadmap packages and closure evidence |
|---|---|
| D-001/D-004 | [R02-RT1/RT2/MG1/PV1](Implementation_Roadmap.md#r02-runtimeprovider-follow-up-gates) complete .NET, observation and account/budget evidence; R06/R08 integrate mediated local/remote loop, R13 deterministic core then independently gated model-assisted management |
| D-002/D-003/D-007 | R02 candidate/licence/hardware selection, with [R02-L1-L5](Implementation_Roadmap.md#r02-local-inference-continuation) local-inference qualification and L6 handoff; R03/R07/R09 actual privacy/local-answer/wake trials, R19 integrated acceptance |
| D-005 | R02/R17 protected Linux-first distribution with Windows WiX packaging and installed Windows evidence, R18 notify-only maintenance; no install-capable updater implied |
| D-006 | Optional R24 only; do not make learning or verification a baseline voice prerequisite |
| D-008/D-012 | R01 resolved authority/origin rules, R03/R05 common privacy/grant gateway, R11/R15/R16 real containment/call/power enforcement |
| D-009/D-010 | Approved standard SQLite/private-profile integration, R04 durable identities/evidence, R17 ordinary packaged loading, R12 lifecycle/deletion/queue and R13 isolated scheduler/resource budgets; encrypted-key/native admission superseded |
| D-011 | R05 shared questions/grants, R06 registry, R12/R13 addressing/ledger, R14/R18 coordinated workspace/proactive interaction |
| D-013 | R02 staged worker/deployment continuation, R11 admitted fixed execution, R16 actual controlled effects and R17 installed identity/ACL/runtime proof; none implied by experiment or package assembly |

R19 and R23 compile the applicable release results; a merged implementation or
fake-only test does not close a decision that requires real boundary evidence.

## R02 Runtime/Provider Feasibility Outcomes

The 2026-10-05 [recorded experiment](../experiments/r02-runtime-proof/EVIDENCE.md)
tested Node SDK 1.0.16 / runtime 1.0.90 through synthetic loopback providers:
13 PASS, 1 FAIL and 3 BLOCKED outcomes, with 16 passing conformance tests.
This is candidate evidence, not selection approval or decision closure.

- **Reject:** hook-only result mediation. Failed results do not traverse the
  successful-result hook. Require host sanitization and supported final
  serialized-request gating before every send.
- **Measured .NET RT1:** the separate
  [actual .NET fixture](../experiments/r02-dotnet-control-proof/EVIDENCE.md)
  passes 45/45 tests for an explicitly approved exact-tag source-built
  v1.0.16/runtime 1.0.90 minimal HTTP/stdio profile. Final full-request,
  pre-effect denial, volatile session I/O, result/history/exception,
  streaming/error/cancellation and execution/management boundaries are
  measured. Hook-only FAIL remains. No Node bridge or production adapter.
- **Carry forward:** the host byte/deadline envelope, explicit no-retry
  boundary and truthful cancellation/unknown effects; none proves a hosted
  account allowance or rollback.
- **Keep open/blocked:** released NuGet artifact byte parity (TLS acquisition
  failed; source build explicitly approved), complete lifecycle
  destination/diagnostic/storage observation (RT2), full .NET management
  envelope (MG1) and hosted-account/auth/terms/usage/concurrency evidence (PV1).
  RT1 unblocks RT2/MG1 trials for those exact tested bytes, not Gate 0.

- **Measured bounded RT2, not closure:** the independent
  [lifecycle fixture](../experiments/r02-runtime-lifecycle-proof/EVIDENCE.md)
  passes 20/20 tests and two locale contracts, with exact final source-byte
  reproduction and all 45 unchanged staged RT1 regressions. Native PowerShell/
  console-host helpers and transient policy-test writes are observed.
  All-path attribution/native prevention remains **Blocked**; the user
  retained fail-closed runtime privacy and deferred privileged tracing to a
  dedicated host. W2 best-effort transitive dependency tracking is a separate
  policy, not runtime-egress consent. D-004 still needs MG1/account envelope;
  D-010 still needs integrated leases/scheduler/unknown-effect evidence.

The hook-only failure rejects an option, not every Copilot integration.
Closure evaluates the selected final-request-gated profile and its remaining
required controls; it does not require reclassifying the historical failure.

[Runtime and Provider Feasibility](Runtime_Provider_Feasibility.md) owns the
technical path and unsupported-candidate stop condition. The
[named follow-up gates](Implementation_Roadmap.md#r02-runtimeprovider-follow-up-gates)
assign runtime/security/provider owners and measurable go/no-go exits.
D-001 closes only on the relevant actual runtime/provider evidence; D-004
additionally requires the management envelope/account trial. D-010 still
requires integrated resource leases and scheduler/unknown-effect evidence.
Unapproved provider trials do not block the deterministic local core.

**2026-10-06 scoped follow-up:** [MG1](../experiments/r02-dotnet-management-proof/EVIDENCE.md)
records separate user approval for released SDK 1.0.16 after the original
source-built artifact failed reproduction. Released RT1 conformance is
45/45, with the rejected hook-only FAIL retained, followed by 22 host and
16 actual SDK/native management tests. This supersedes the *outstanding MG1*
work above only for that released minimal profile; it does not revise the
historical source-built record, claim byte equivalence, close RT2/PV1 or
establish a production protocol. D-001/D-004/D-010 and R04 storage/authority
admission remain open.

## R01 Accepted Policy Reconciliation

Product approval in the R01 session resolved the initial-release policy choices:

| Contract | Accepted decision and canonical owner | Implementation / evidence still required |
|---|---|---|
| Management power authority | M/E may submit typed proposal-only shutdown/restart requests. The deterministic host lifecycle controller owns all-session review, approval, countdown and dispatch through the admitted execution gateway/worker; neither model lane approves or executes. [Security contract](Security_Data_Flows.md#management-power-proposal-authority) | R05/R06/R13/R16 lane, grant, quiescence, cancellation and real worker/OS proofs |
| Microphone consent and enablement | Explicit first-launch ongoing consent; saved consent permits ordinary safe automatic launch/restart. Normal authoritative unlock restores only the previously enabled mode after confirmed closure and fresh gates, never interrupted capture; production wake remains separately gated. Resume/manual disablement/permission or device loss require explicit recovery. Run-scoped holds do not survive ordinary restart; withdrawal does. [Canonical matrix](Security_Data_Flows.md#microphone-consent-and-enablement-matrix) | Operator approved the revised normal-unlock direction on 2026-10-08. R03/R09/R17 actual Windows/audio ownership, event and stale-generation acceptance remains open; PTT regression evidence does not qualify ambient wake |
| Optional private speech | Owner-confidence fallback applies only while owner-aware protection is enabled; its failure never silently disables it. Baseline voice trusts the active unlocked profile and normal output/privacy/call policy without compulsory verification. Learning is not enrollment or authority. [Output privacy](Security_Data_Flows.md#explicit-verification-and-output-privacy) | R09/R15 normal output gates; R24 verifier/learning claims only if separately delivered |
| Standalone lock Session binding | The deterministic host creates a new durable Active control work session for an unaddressed standalone lock. Commit and present its identity/lineage before approval/dispatch; offer Session only after binding. Explicitly addressed Active sessions remain valid targets; window selection is never authority. [Binding rule](Built_In_Skills.md#standalone-lock-work-session-binding) | R04/R05/R11 persistence failures, targeting, priority-path grant/receipt and lifetime evidence |
| Acceptance placement | Ollama/offline answering remains required A2 evidence; fixed bundled containment and concurrent independent tasks remain required A3 evidence. [Additional capability evidence](Acceptance_Criteria.md#additional-capability-evidence) is already correctly classified | Actual provider, hardware, containment and concurrency evidence remains open |
| Standalone application rollback | No policy chosen for restoring old standalone application bytes. This is deferred R27 work, not a prerequisite for initial fixed capabilities. [Execution-grant boundary](../docs/skill-and-task-execution-design.md#execution-grants) | Record the rollback/applicability decision before R27 admission; never weaken permanent bundled-content revocation |

No required R01 product question remains open. D-001 through D-011 technical
choices/enforcement evidence retain their existing status and due checkpoints;
R01 does not claim their closure or acceptance of A0-A4.
R02's independent feasibility branches and R03's existing-host
ownership/privacy foundation may now start against these contracts.
R03 need not wait for the Copilot/provider decision, but production wake
exposure still needs its relevant R02/R09 proof.

## D-001 Copilot Adapter Control Proof

Stop if the adapter can transmit unreviewed context, invoke unmediated tools, retain undisclosed memory, or cannot cancel truthfully.
An alternative runtime needs a new recorded decision and the same gates.
The proof includes admitted-tool/enabled-skill discovery, typed proposals,
host-bound approvals, correlated result feedback, and continued reasoning
under [the interaction contract](Commands_Tools_And_Skills.md). Advertising a
catalogue or returning an action name alone does not prove a mediated tool loop.

## D-002 Wake and Endpointing Engine

The product owner approved [configurable local speech input](Speech_Input.md)
on 2026-10-22: always-on local name detection without ambient transcription,
activated local ASR, zero hosted speech usage, measured hardware/resource
choices and unchanged text-to-action routing. PTT remains an explicit option.
This does not select an engine, register settings or enable a speech profile.
Additional qualified speech components must support optional WiX/Burn
preparation and later Settings setup through the same catalogue/services.
Installed, selected, qualified and consented input remain separate; see the
[installation/runtime lifecycle](Speech_Input.md#optional-installation-and-runtime-lifecycle).

The 2026-10-24 product decision selects sherpa-onnx/Silero as the gated
development direction, not an enabled profile. See the
[exact evidence and unresolved wake-end boundary](Speech_Input.md#approved-development-direction-and-remaining-admission-evidence).
The mode-independent lifecycle may merge while the production adapter stays
unavailable. Engine code licensing does not admit model or native package bytes.

The original candidate comparison includes:

- `openWakeWord`
- `sherpa-onnx` keyword spotting
- Picovoice Porcupine

Candidate inclusion is not approval.
Verify code and model licences separately, including redistribution and commercial-use terms.
Run the packaged acceptance corpus on the reference Windows hardware before enabling the selected exact profile.
Record the selected engine/model/version, rejected alternatives, threshold rationale, and known accents/noise limitations.

On 2026-12-02 the product owner enabled the implemented PocketSphinx 5.1.1 /
Silero 6.2 "Kora" profile for field use before this acoustic corpus was run
([field-enabled wake word](#field-enabled-kora-wake-word---2026-12-02)); it is now
offered under [D13](#ordinary-capability-admission---2026-12-05-d13) admission.
Shared wake diagnostics replace the corpus as interim evidence; the corpus and
thresholds above remain the release bar.

### First additional local transcription profile - 2026-12-22

**Status: Proposed; unavailable.** Under [D-002](#d-002-wake-and-endpointing-engine),
evaluate Windows x64 CPU Whisper.net `1.9.6` with `base.en` first. The pinned
.NET release exposes local decoding of the selected model format without adding
a new endpointing engine. The second candidate is sherpa-onnx `2.0.4` with offline
Moonshine Tiny English and Silero voice activity detection (VAD) for near-live
segment finalization. It requires a separate decision and qualification; it is
not a fallback. The former Moonshine Tiny Streaming proposal is retired: that
sherpa-onnx .NET release cannot load it as a stateful streaming model.
See [the comparison](Speech_Input.md#first-additional-local-transcription-profile-proposed)
and [dependency pins](Dependency_Catalogue.md#proposed-local-transcription-dependency-pins)
for the evidence and rejected alternatives. This does not replace the
PocketSphinx/Silero wake profile.

This is reliability work within the [approved voice outcome](MVP_Scope.md#approved-core-outcomes):
a user whose Windows recognizer misses a spoken English command could
explicitly choose a qualified on-device profile, then retry after deliberate
voice activation. Kora owns that selection and capture because only the host
can apply microphone consent, join the old capture and admit final text
through the existing routing and approval rules. It is not a tool, MCP
service or skill. Typed and native interaction stay available; a failed
recognition does not resend audio or switch providers.

Keep the profile unavailable until the supported Windows runtime, model and
native payload hashes and redistribution terms are verified, and the
[Configurable Local Speech Input Gate](Acceptance_Criteria.md#configurable-local-speech-input-gate)
passes for those exact bytes on [D-007 reference hardware](#decision-inventory).
That includes zero speech-provider network requests, hallucination and
critical wrong-action fixtures, independently calibrated admission
confidence, cold/warm latency, and CPU and memory measurements. No package,
download, capture or release qualification is approved by this proposal.

## D-003 Local Inference Baseline

Select one Ollama-backed model that can complete the Slice A clipboard explanation on the reference CPU-only floor.
Record model identity/digest, licence, download/storage requirements, context limit, measured first-token/completion latency, cancellation behavior, and answer-quality fixtures.
If no candidate meets the floor, change the documented hardware floor or local-first product claim before implementation continues.
PR #13 pins consented per-user Ollama 0.35.1 and `qwen3:1.7b` by digest and
tests a completed inference response on loopback. This is a bootstrap/readiness
candidate, not reference-hardware performance, answer-quality, cancellation,
licence, or network-blocked offline acceptance evidence. Keep D-003 open.

Subsequent isolated evaluation produced real model answers. The pinned
Ollama 0.35.1/qwen3:1.7b profile and an Ollama 0.40.2 comparison both failed
automated quality gates and are rejected. They require no hardware, offline or
human trials and must remain unavailable.

[Local Inference Disposition and Future Qualification](Local_Inference.md)
owns the consequences and replacement gate. Close D-003 only after a materially
changed candidate passes applicable automated quality/authority, identity,
licence, reference-hardware, context/cancellation, offline/egress and integrated
evidence. This remains a capability/release gate, not a general development
blocker.

Future candidate trials use the [shared deferred-validation register](Deferred_Validation.md)
and retained [experiment procedure](../experiments/r02-local-inference-proof/README.md#outstanding-testing-checklist).
Speech/storage/containment/distribution approvals and observations are not inference
consent or evidence; their outstanding decisions remain independent.

## D-004 Management Inference Envelope

Model-assisted management is enabled only where the pinned provider permits and can sustain an independent management session.
The deterministic local path remains the product fallback and is tested first.
Record provider/version/account tier, terms constraints, concurrency behavior, quotas, rate limits, cost assumptions, and the date evidence was checked.

## D-005 Unsigned Packaging and Maintenance

Select WiX MSI + Burn as the production Windows installer direction, using
Linux builds/cross-publishing wherever feasible and Windows packaging where
needed. Preserve NSIS receipts as historical evidence; acquisition/build code
and the unexecuted Linux recipe are retired. Retained source/native inspection
checks have not been superseded by binary packaging alone.
The initial application performs notify-only update discovery and cannot download, stage, execute, mutate source, or activate a replacement.
Compare packaging options against protected installation, unsigned disclosure, and Windows-recovery gates without introducing an updater.
Any future install-capable updater is a separate decision requiring independently signed metadata with a protected offline/root trust anchor, threshold/key rotation, expiry, rollback/freeze protection, exact host-owned voice/UI approval, and mandatory OS checks.
Authenticode remains a later separate decision.

The 2026-10-05 R02 distribution proof records successful Ubuntu win-x64
cross-publishing, a Windows-assembled unsigned NSIS 3.13 setup, static
runtime/native/resource/licence inspection, and exact-revision managed-source
publishing with non-destructive reruns. This does not establish WiX
implementation acceptance or close D-005. The deployed application remains
Windows-only; portable architecture and Linux build infrastructure do not
promise another runtime platform.

The [canonical distribution outcomes](Distribution_And_Updates.md#r02-distribution-outcomes-and-direction)
own the technical consequences, prerequisite baseline and protection
assumptions. The
[distribution follow-up roadmap](Implementation_Roadmap.md#r02-distribution-follow-up-and-r17-delivery)
assigns the closure sequence:

- R02-D01: apply the repository's chosen licence/NuGet-notice controls, review
  external/native assets and declare launch inputs; no redistribution before clearance.
- R02-D02: WiX MSI + Burn direction selected; retire the standalone Linux NSIS
  gate and hand off packaging/lifecycle implementation to R17. Review/pin
  build tools and their terms before use; no separate WiX feasibility project.
- R02-D03: prove the independent deployment boundary on an approved Windows
  lab under actual application identities; coordinate worker requirements
  without treating absent workers as tested.
- R17-D01/D02: binary MSI/custom Burn packaging, scoped startup/completion
  options and Linux-first release/provenance automation are implemented.
  Maintained immutable source-tool acquisition/channel resolution and explicitly
  trusted build-only delivery are implemented; source activation and installed
  qualification remain open. Neither channel supplies independent signatures
  or an install-capable updater.
- R17-D03: integrated runtime-only Windows acceptance against the exact final
  artifact and implemented resources/workers before production sign-off.

The owner approved unsigned beta/stable POC releases with front-loaded/ad-hoc/
risk-based installed validation, not an exhaustive manual trial for every MSI.
Full CI licence/test/coverage/payload/MSI ICE gates still apply; configured
publication is not an actual release receipt. Silent related-bundle upgrades
and numeric-version beta ordering remain unsupported; see
[installer limits](../installer/README.md#package-behavior-and-limits).
Windows installed/protection trials remain outstanding. Build-tool/external
asset review and future resources remain separate requirements, not waived
gates. Preserve the independently gated future
signed-metadata trust design and unsigned-phase notify-only maintenance.

Installer-assisted dependency setup is an optional convenience, independent
of the packaging choice. The application must retain detection and
installation/configuration, and users may decline all optional providers and
use the dependency-qualified deterministic command subset. See the
[shared optional-dependency contract](Environment_Setup.md#optional-dependencies-and-built-in-command-only-operation).
The WiX direction selected above does not demonstrate installer assistance
or waive required product-level provider/resource acceptance.

## D-006 Optional Speaker Verification

The 2026-10-22 approval adds [bounded learning and calibration](Speech_Input.md#optional-learning-and-calibration)
and measured resource profiles, not compulsory biometrics or blanket owner-only
commands. Provider-supported vocabulary/acoustic adaptation, frequent-speaker
features and protected verifier enrollment are distinct capabilities; repeated
use alone is not evidence that an ASR model learns or improves.

No verifier or frequent-speaker profile is required for general voice use or baseline explicit voice approval in an unlocked Windows session.
The separately consented [frequent-speaker learning](Security_Data_Flows.md#optional-local-frequent-speaker-learning) direction is accepted as non-authorizing personalization, not authenticated-owner enrollment.
Select and benchmark local attribution/recognition improvements, drift/correction/replacement policy, bounded samples, protected storage and deletion before advertising it; leave this optional capability open until measured.
Do not expose owner-aware claims until the selected local verifier, anti-spoof behavior, protected enrollment/storage, and acceptance thresholds pass.
Failure leaves confidence `Unavailable` and preserves visual privacy fallback.

## D-008 Approval and Grant Implementation

Implement the host-owned risk taxonomy and grant types before enabling action approvals.
Prove exact/non-inherited scope, owner-presence fallback, native review/edit/revoke flows, immediate revocation for new dispatch, truthful in-flight handling, content-minimising audit evidence, and intent lineage against hostile content using already-existing grants.
No executing model, skill, provider, or tool may classify its own host risk or approve/create/extend a grant without host-mediated direct user confirmation. The proposed separate reviewer supplies only a bounded advisory verdict under the user-selected Model review policy; it has no grant, host-risk, consent, or execution authority.
The 2026-11-26 P6/P7 decision retires the legacy fallback model proposal tree
and its once/session/always named model-action preferences. Existing
`model-approvals.json` is ignored without read, import, conversion or deletion
([startup evidence](../tests/Kora.Windows.IntegrationTests/DesktopBootstrapIntegrationTests.cs)).
Exact operation grants, session permission levels and admitted model turns
retain their separate boundaries. Retirement does not qualify unavailable
execution ([fixed package gate](../src/Kora/BundledFixedActionController.cs)).
Keep D-008 open and reconcile both routes under
[the execution design](../docs/skill-and-task-execution-design.md).
Use [Interaction and Sessions](Interaction_And_Sessions.md#approval-and-risk-session-trust-not-mouse-superiority): voice and UI express equivalent intent; risk affects exact review/confirmation, not obligatory clicks or blanket Windows Hello.
Preserve mandatory OS/provider verification and prohibited effects. Verify risk against effects, scope, reversibility, environment, exposure, privileges, and enforced constraints, not script prose.
The same evidence must cover UI task invocations and skill workflows, not just
exact phrases and model proposals. Skill enablement/selection, clarification,
and script review remain separate from the exact task execution grant.

### Session Permission-Level Direction - 2026-10-10

[Session Permission Levels](Session_Permission_Levels.md) owns grant-first Review all / Model review / Approve all. Exact-session policy/native controls are implemented; each executing route retains independent admission. New sessions default Review all; selected levels persist for the same Active session across restart and reset on Done/resume. Safe and Approve-all admissions create no grants; explicit approval retains Once/Session/Always.

Use a tools-disabled reviewer, failing visibly to user approval on concern/uncertainty/error; no production reviewer is qualified, so Model review requires user approval. Combine exact action/disclosure review without weakening consent/authentication/containment/audit. Calls keep grants and levels effective, with spoken approval default Off under the implemented call-channel policy.

D-008 remains open for qualified reviewer, all-route execution and complete lifecycle/race/audit evidence under the [acceptance gate](Acceptance_Criteria.md#session-permission-level-gate). Bounded implementation is not general execution enablement.

The [historical R05 foundation](Archive/Implementation_Roadmap_2026-10-11.md#r05-bounded-authorizationquestion-foundation)
records the original portable services, not today's composition.
[Security](Security_Data_Flows.md#r05-authorization-foundation) owns current
durable exact authorization, revocation and native review boundaries. Legacy
action-name preferences are not authority for exact-operation bindings.
D-009 storage and D-013 declared-content/containment obligations remain separate.

## D-009 Session Persistence and Retention

### Approved Profile-Secured SQLite Baseline - 2026-10-06

The owner explicitly approved **standard SQLite under the supplied
LocalApplicationData path with verified private profile permissions**.
This supersedes the mandatory page-encryption, database DPAPI-key,
encrypted-native admission and rekey requirements in the historical R02
outcome below. No SQLCipher/SQLite3MC package, commercial codec or owned
native build is required. Use the existing pinned Microsoft.Data.Sqlite /
SQLitePCLRaw `e_sqlite3` distribution; SQLite remains bundled infrastructure,
not an optional download or an ambient system-library dependency.

This is an account-boundary threat model, not protection against same-user
malware, administrators or offline/copied-file access. Database, journal,
artifact, staging and managed backup files remain inside a verified private
local partition. Copies exported or removed from that boundary are readable;
first-use/export disclosure must say so. Credentials/secrets remain in
Windows-protected credential storage and are not ordinary database content.
Profile location alone does not establish correct permissions.

Transactions, versioned schema validation, corruption/access failure,
ordered intent/receipts, truthful Interrupted/Unknown recovery, no automatic
replay, retention and managed-copy deletion remain required. D-008 audit
authority/tamper evidence and D-013 worker containment are separate gates;
ordinary SQLite or ACLs do not close them. Existing crypto primitives and
experiments are historical/optional evidence, not prerequisites for this store.

The owner also requested **optional database encryption as a future enhancement
if a suitable supported provider becomes available**. Track this as
[R30](Implementation_Roadmap.md#optional-and-deferred-work), not a restored
R04/initial-release prerequisite. Revisit a maintained, compatible,
redistributable packaged provider without assuming a custom native build;
any eventual opt-in feature needs safe migration/key recovery and accurate
journal/backup coverage. No provider is selected or newly admitted now.

The current bounded [SQLite task store](../src/Kora.Windows/Storage/WindowsSqliteHostTaskStore.cs)
implements private-folder/file checks, a distinct version-1 host schema,
FULL-synchronous transactions and revision-checked event/state commits.
It has no database key or automatic schema/data replacement. The delivered bounded
R04 milestone composes exact typed/activated-voice version queries with the
private task store and independent typed SQLite diagnostic/audit/span/link
projections. Required evidence admission failures prevent dispatch or terminal
success; startup recovery commits intent-only Interrupted and dispatched/
unverified Unknown without replay. First-use greeting, settings and version
response disclose that removed/copied files are readable and same-user/admin
access is not prevented. This is not complete R04/D-009 acceptance: managed
backups/artifact publication, content/session lifecycle and deletion, audit
checkpoints/pruning, broader migrations and installed/power-loss evidence
remain open under the R04 inventory and deferred register.

The delivered [R04/R05 interaction slice](Archive/Implementation_Roadmap_2026-10-11.md#r04r05-durable-interaction-and-minimal-session-authority---2026-10-06)
uses this same baseline, not a new provider decision. Its private version-1
interaction schema atomically persists typed question/grant/session authority
and its own typed audit. Matching committed task intent is validated while
holding the task lease through the interaction commit; independent diagnostic
projections cannot substitute for admission. Active generation survives restart,
ended/resumed scope never revives, and independent Perpetual records survive
authority removal. No encrypted-native/key prerequisite, legacy grant
migration, general content store or effect dispatch is introduced. Authority
row removal is not recoverable-copy deletion; full R12 retention/deletion,
audit anchors/pruning/whole-store rollback and installed/power-loss acceptance
remain open.

**Owner-approved tightly coupled continuation:** safe pre-dispatch cancellation
requires one transactional authority, not two pseudo-atomic database commits.
Schema v3 therefore owns ordered task/event records, admitted current-run
waits, questions/sessions/grants and required typed audit in the existing
interaction store. A complete validated, quiescent frozen-ledger handoff
preserves identities/events and existing authority without replay; interrupted
storage migration is retried only after validation, and lost/corrupt authority
cannot be silently initialized. The retired source remains an inert required
handoff receipt. Independent diagnostic/evidence projections and retention
are unchanged. Exact/native controls only observe addressed tasks and cancel
the admitted current-run local-version question before dispatch; dispatched/
Unknown work remains uncertain. This settles that prerequisite, not D-009
backups/deletion/whole-store rollback or full R12/R13/A acceptance.

The subsequent merged [minimal Sessions workspace and metadata slice](Interaction_And_Sessions.md#delivered-bounded-session-metadata-and-explicit-creation---2026-10-07)
adds passive pages, guarded idle Done/resume, durable names and explicit native
empty Create/exact-ID revisioned Rename. Only the private interaction partition
has validated v1-to-v2 metadata migration; task/evidence schemas are unchanged.
This adds no conversations, queue/scheduler, model routing, automatic archive/
retention/delete/export or restoration of consumed authority. The
[current merged snapshot](Archive/Implementation_Roadmap_2026-10-11.md#current-merged-snapshot---2026-10-07)
is separate from the historical encrypted-route and local validation receipts.

The [2026-10-07 production-store interruption continuation](Archive/Implementation_Roadmap_2026-10-11.md#r04-production-store-interruption-and-reopening---2026-10-07)
adds maintained proof for actual task/evidence/interaction adapter writes and
hot-journal reopening under PERSIST/FULL. No schema migration or provider
change is required. Uncommitted writes roll back as a unit; committed rows,
audit sequences and session generations survive owned-process termination.
Recovery of intent-only/dispatch-only work remains Interrupted/Unknown with
typed audit and no executor; interruption during recovery does not authorize
a replay. Missing or permissive journals are neither recreated nor repaired.
The proof does not certify physical power-loss, installed loading, full
retention/deletion, D-008 audit anchors or complete D-009/R04 closure.

The [bounded ordinary diagnostic retention continuation](Architecture.md#bounded-ordinary-diagnostic-retention)
uses existing standard-SQLite due dates and writer/reader admission leases;
there is no new encryption/native/key prerequisite. One owner-startup batch
removes at most 128 ordinary logs and 32 spans with their bounded owned links.
It preserves every audit row/sequence and every task/interaction/session/grant
partition, including Perpetual records. Existing due timestamps are not
recomputed; passive reads do not extend retention. Backlog, missing references
and invalidated snapshots remain explicit. Audit pruning/anchors, copy disposal,
session deletion and complete D-009/R04 acceptance remain open.

### Verified Authority Validation Reuse - 2026-11-29

Every interaction-store open revalidated the whole retained authority store.
Production-like measurement found per-operation latency growing with retained
history, and ordinary operations in a long-lived session reaching the 5 s
SQLite progress budget (`SQLite Error 9: 'interrupted'`). The quadratic
validators were repaired with identical predicates in #1019 and #1025. The
owner then approved option A, incremental authority validation, through the
coordinating session. The owner explicitly accepted this trade-off:
"in-place tampering with EARLIER audit rows by a same-principal writer that
preserves file identity is detected at the next full validation, not at every
open."

The delivered mechanism is a **verified-state watermark**. It is stronger than
the accepted trade-off requires:

- Full validation remains a deterministic function of the database and journal
  bytes; no validator reads a clock.
- Each store instance keeps an in-memory watermark: the verified file identity
  and the SHA-256 digests of the database and journal. These are captured
  under the exclusive partition lease, inside a SQLite read transaction that
  spans validation. The watermark is recorded only when the receipts before
  and after validation agree. It is never persisted, shared or treated as
  authority.
- An open reuses a successful full validation only when its fresh receipt is
  byte-identical and the bounded 10-minute cadence has not elapsed. A
  different identity or any changed byte forces full validation through the
  existing `InvalidDataException` path. Changed bytes include own or foreign
  writes, earlier-row edits, deletions, gaps, retention and compaction.
- A SQLite commit hook on every validated connection drops the watermark at
  the start of each COMMIT attempt, and the commit helper also drops it on any
  failure. Own writes are therefore always fully revalidated by the next open,
  as before. Validation requested inside a write transaction is always full.
- Every open still verifies private file security, and every commit boundary
  still runs `VerifyFiles`. The [#1017 retired-handoff receipt](../src/Kora.Windows/Storage/WindowsSqliteHostTaskStore.cs)
  is unchanged.

Because any in-place change alters the digest, earlier-row tampering through
SQLite is detected at the next open, and the accepted delay is not exercised
for lock-respecting writers. A same-user process writing raw bytes can race
validation; that is the existing residual. The residual assumption is
unchanged: no defence against a same-user process with full control. Writes still pay one full validation at the next open. Tail-scoped
incremental validation of own writes was not implemented: it would need
per-validator incremental predicates, including tables without audit
sequences and cross-row dependencies. Reconsider here before any design that
reuses validation across changed bytes.

### Retired Task Handoff Recheck Interval - 2026-11-30

Every interaction-store open re-checked the frozen retired task database
(`HostStorageV1`): a read lease, private file security and a content receipt.
Measured locally, that cost about 1.3 ms of an approximately 7 ms open. The
owner chose option S3b from the storage-open cost proposal, after this
trade-off was stated: "after a verified receipt, skip the legacy lease,
VerifyFiles and receipt on later opens for up to 10 minutes, as long as a
name-based size and last-write observation of both legacy files is unchanged
... a same-user change that preserves size and timestamps (a DACL change, or a
replacement with an identical-size copy) is detected at the interval instead
of at the next open. The legacy file grants no authority once frozen."
User input: "s3b".

- After a full check under the lease, the task store records a name-based
  observation of the retired files. The observation covers the database and
  journal size and last-write time, plus the partition's entry names. It is
  recorded only when that observation is unchanged across the verified
  receipt.
- Later opens skip the lease, file-security pass and receipt only while the
  observation is unchanged and younger than the 10-minute authority cadence.
  Any observed change, a planted entry, a missing file, the interval, an import
  or a purge takes the full check, with its existing typed outcomes.
- A same-user change that keeps sizes and timestamps (including a write inside
  the file-system timestamp granularity), or a DACL-only change, is detected at
  the interval. The fast path is process memory, never persisted or shared, and
  confers no authority.

The interaction authority, its watermark and its per-open file security are
unchanged.

### R02 Windows Storage Outcome - 2026-10-05

**Historical, superseded encryption direction:** the investigation proposed:
maintained authenticated whole-database encryption for content-bearing session,
diagnostic and audit events/metadata/indexes, AES-GCM managed artifacts, and
random keys wrapped by CurrentUser DPAPI with restricted local ACLs.
The retained-event policy is also selected: diagnostic database records default
to 30 days under their independent configurable setting; audit records default
to 90 days and are configurable from 30 through 365 days. Session deletion does
not delete content-minimising audit rows, and perpetual grants remain outside
audit expiry.
No shipping native package or final session/task schema is selected.
Windows-only product support is confirmed; Linux runtime and local Linux-host validation are not storage-readiness blockers.
This does not change the existing Linux-hosted Windows build/distribution pipeline.

The [measured R02 snapshots](../experiments/r02-storage-proof/MEASUREMENTS.md) record passing automated assertions, 14 actual process-kill/reopen trials and Windows x64/x86 asset publication, with historical results preserved.
It demonstrates synthetic authentication failure, transactional rollback/recovery, source preservation on failed conversion, same-user DPAPI custody and the limits of logical deletion/rekey.
Point-read/write timings support small-workload feasibility, not product performance thresholds.
No second-account denial trial was performed. On reassessment, it is optional OS-boundary corroboration for profile-local storage, not an application admission or publication gate.
Required integration evidence is [CurrentUser scope, profile-local copies and effective ACLs](Architecture.md#profile-boundary-and-validation-responsibility); x86 publication is not x86 execution or clean-installed deployment evidence.

| Choice / finding | Design consequence |
|---|---|
| Authenticated page encryption supports content-bearing FTS without plaintext index persistence | Preferred strategy; keep temporary stores in memory and explicitly key backups |
| Measured unofficial package embeds old SQLCipher/SQLite/crypto versions | Reject it for production; admit a maintained distribution only after provenance/licence and real Windows deployment review |
| Envelopes authenticate content but reveal metadata; keyed equality reveals linkability/frequency | Conditional fallback only after revisiting D-009 and explicitly accepting narrower search/leakage; no silent plaintext FTS shortcut |
| SQLite and artifact publication are separate durability domains | Require staged/orphan/missing-reference recovery, bounded admission and authenticated identity-bound artifacts |
| Rekey/unlink/wrapper deletion leave old backups or copied wrappers recoverable | Coordinate key/backup generations and inventory deletion ownership; do not claim per-session cryptographic or forensic erasure |
| Valid-record removal and old valid backups are not detected by content authentication | Keep D-008 tamper-evident audit and host recovery/replay controls separate |

Remaining **R02 storage/key admission gates**: maintained native selection and installed Windows x64/x86 loading/protection.
Publish/merge the documented partial outcome through normal repository checks without claiming these capability gates are closed.
Do not admit production persistence based on synthetic evidence alone.
R04 must implement ordered commits, versioned key/backup recovery, verified legacy conversion and artifact reconciliation on the admitted engine; test rekey/wrapper publication interruption and relevant durability/failure boundaries.
It must verify profile-local managed paths/copies, CurrentUser use without machine-scope fallback and actual directory/key-file permissions. Profile location alone is not evidence of correct integration.
R12 owns integrated lifecycle, source revocation, append-versus-delete races and managed-copy cleanup.
Neither the prototype's "intent without receipt" fixture nor absence of a sentinel proves real dispatch recovery or complete absence of plaintext.

Reconsider this strategy if a maintained codec cannot pass Windows admission, key recovery/deletion requirements cannot be met, or representative history/artifact/index workloads miss product budgets.
Changing the native engine, crypto provider, .NET runtime or backup/key format requires rerunning the affected proof and updating the canonical requirements and evidence together.
D-009 remains open until the storage/security owners accept its remaining implementation and real-boundary evidence.
The [deferred-validation register](Deferred_Validation.md#storage-admission-follow-up) separates mergeable research from these application/deployment gates and records when multi-account trials would become relevant.

### Lifecycle and Integration Closure

The encrypted-route findings below are retained history, not current
standard-SQLite prerequisites; the approved baseline above owns current scope.

R04's 2026-10-06 isolated implementation is **partial, not D-009 closure**.
The [delivery inventory](Implementation_Roadmap.md#r04-foundation-delivery)
records portable host identities, ordered state/recovery contracts, versioned
W3C sources, bounded structured diagnostic/typed audit envelopes, independent
sink failure/gap handling and retention calculations. Content persistence and
the encrypted evidence projection remain unavailable. No unapproved native
engine, commercial dependency, plaintext fallback or envelope-based SQLite
substitute is admitted. Daily-file typed audit copies and in-memory recovery
tests cannot establish authoritative durable receipts, audit tamper evidence
or installed protection. Native selection and S1-S4 gates remain open.

On 2026-10-06 the owner approved **evaluation, not production admission**, of
maintainer-owned
[SQLite3MC.PCLRaw 2.4.0](https://github.com/utelle/SQLite3MultipleCiphers-NuGet/tree/v2.4.0)
as a noncommercial route. Its tagged source declares SQLite3MC 2.4.0 /
SQLite 3.53.4, a netstandard2.0 provider using SQLitePCLRaw.core 3.0.2,
and both Windows native RIDs. The
[authenticated ChaCha20-Poly1305 page configuration](https://utelle.github.io/SQLite3MultipleCiphers/docs/ciphers/cipher_chacha20/)
requires authentication checking to remain enabled; selecting an
unauthenticated cipher or disabling `hmac_check` is not admitted.
MIT engine/wrapper metadata does not discharge embedded-component notice
requirements (including SHA2 BSD and the applicable Argon2/Aegis notices).

Public research found active upstream maintenance but a NuGet/native release
lag (packaged 2.4.0 versus observed native 2.5.1). Certificate-validated
acquisition of the exact provider/lib packages failed with Schannel
`SEC_E_ILLEGAL_MESSAGE` and PowerShell TLS errors; one bundle receipt was
observed, but payloads were not retained and exact package closure is not
verified. Actual nuspec/RID/signature/native-byte/notice inspection, servicing
ownership, .NET 10 authentication/WAL/recovery tests and installed x64/x86
acceptance remain S1 requirements. No production dependency or notice was
changed. Official SQLCipher commercial binaries were not approved; an owned
SQLCipher Community build remains a possible separately owned alternative,
not an implicitly selected fallback.

The subsequent 2026-10-06 continuation resolved package acquisition through
the certificate-validated official NuGet v2 endpoint. Bundle/provider/lib
2.4.0 and SQLitePCLRaw.core 3.0.2 were retained, and `dotnet nuget verify
--all` passed NuGet.org **repository**, not publisher/author, signatures.
Actual x64/x86 native hashes match the maintainer's cross-builder checksum
metadata; both DLLs are Authenticode-unsigned and import only KERNEL32.dll.
The cross-builder variants are not byte-identical to the separately built/
signed main-project release DLLs. An owned synthetic x64/.NET 10 fixture
passed 44 assertions covering exact native identity/version, authenticated
ChaCha20 with `hmac_check=1`, encrypted database/WAL, reopen and missing-key,
wrong-key and page-tamper rejection. This is not installed acceptance or
complete wrapper/recovery qualification; a separate ADO wrapper probe was
blocked at temporary compilation by CS1701 framework-reference warnings.

**SQLite3MC 2.4.0 is not suitable for production admission despite those
basic passes.** Its source and packaged cross-builder amalgamation contain
the read-error handling defect corrected by
[upstream PR 272](https://github.com/utelle/SQLite3MultipleCiphers/pull/272)
(`b4a88cfcd0bb50fee1c477c45a0f638d8b1b2372`): failed statement-journal reads
can be overwritten with successful-looking outcomes and cause silent
corruption during rollback. Upstream's
[temporary-file fix](https://github.com/utelle/SQLite3MultipleCiphers/commit/f25f25aad60b59209b95be80a481268e0eae6ee5)
also identifies previously plaintext temporary/statement-journal paths;
these changes postdate the evaluated release. A happy-path encrypted
database/WAL test cannot waive either defect.

The package's MIT expression also does not describe all compiled obligations:
the generated provider/Core require Apache-2.0/NOTICE attribution, SHA2
requires BSD-3-Clause binary notices, and the native source has unresolved
Rijndael documentation and enabled extension-permission ambiguities.
No production manifests, native binaries or redistribution notices were
changed. Choosing an owned official-release SQLCipher Community build or
a reviewed patched/reduced SQLite3MC build requires an explicit owner
decision about candidate, build provenance, licences and servicing; neither
is silently selected. These encrypted candidates remain unadmitted; the
approved standard-SQLite baseline above owns production persistence.

Prove atomic intent/decision/event recording, readable recovery with interrupted/unknown work, key protection, source-revocation handling, and full permitted history without raw audio/secrets.
Both archive and deletion durations are configurable; the same meaningful-activity clock controls them and passive browsing does not refresh it.
Test timer/startup/access expiry, live-work holds, changed-policy apply-now confirmation, deletion completeness and disclosed independent audit/provider/export limitations.

## D-010 Concurrent Work Sessions

Record provider/version/account-tier and actual supported concurrency, context isolation, cancellation, hardware/cost limits, and the configured/effective budget.
Verify simultaneous independent-resource writes, conflicting read/write exclusion, unknown-effect handling, dependency holds, and fairness.
An isolated UI chat or an SDK-created session is not evidence of independent safe execution.

## D-011 Shared Interaction and Model Tools

The accepted [window structure](UI_Workspace_And_Windows.md) is compact latest interaction, an expanded list-plus-conversation workspace with integrated passive Details, and specialized supporting previews. Authoritative questions/approvals remain separate.
The detail design reuses passive Markdown/static-HTML/source presenters and
host-owned provenance chrome. Session, skill, settings and permission
management remain purpose-built native workspaces; rendered content cannot own
mutation, approval, dirty state or workflow authority. Settings/setup/guide
and optional caption/web surfaces remain coordinated supporting roles, not
alternative hidden interaction systems.
The accepted voice interaction uses the activation name for unsolicited turns
and permits prefix-free schema-valid answers only inside one timed
host-opened conversational turn bound to the unique foreground
question/revision. Timeout or target/gate change returns to wake activation;
the exception never weakens confirmation or approval policy.
Define versioned question/draft/reply and presentation contracts with stable session/task/proposal identity.
Demonstrate pure voice, pure UI, and mixed workflows; historical/rendered content cannot answer itself or grant authority.
Verify relatedness routing only to clear Active matches, explicit targeting precedence, archived read versus resume, and bounded evidence-cited history queries under local-only/remote-egress policy.
Prove shared per-session drafts, multi-session attention, no background focus theft, deterministic voice-target transitions, independently bound detail references, and workspace/compact selection during concurrent streaming.

## D-012 Accepted Trust Boundary and Verification

The user controls the desktop and chooses enabled verbal instructions; who speaks an activated command is not itself an authorization requirement.
Kora does not secure a computer the user no longer controls. Residual indistinguishable external speech/playback is accepted without making absent speaker/system-output verification a blanket voice release blocker.
Keep self-output rejection, supported playback discrimination, exact action/scope checks, untrusted-content isolation, safe interruption, and the explicit call-specific restrictions.
The [accepted controls](Security_Data_Flows.md#accepted-controls-and-verification-boundary) resolve the design-level concerns within this threat model, not all possible risks or runtime implementation.
Do not mark the corresponding capabilities release-ready until adversarial, race, persistence/restart, call-transition and failure evidence demonstrates the host controls.

## D-013 Windows Worker and Deployment Containment

The [R02 measured proof](../experiments/r02-containment-proof/evidence/README.md)
met 63/71 OS assertions with eight network-denial assertions unproven.
The [canonical outcomes and continuation gates](Security_Data_Flows.md#r02-windows-containment-outcomes)
record what this changes technically:

- Reject same-user PowerShell plus Job Objects as restricted execution.
- Retain capability-free AppContainer plus a non-breakaway kill-on-close job
  as a partial filesystem/credential/lifetime candidate, not a production
  profile or executable allowlist.
- Next establish attributable network denial on a supported OS and resolve
  reviewed-script/fixed-control feasibility before R11 dispatch admission.
  A typed native broker is an alternative requiring an explicit decision and
  contract reconciliation, not an implicitly selected workaround.
- Independently validate normal-host and worker deployment rights under
  [the R17 identity/alias requirements](Security_Data_Flows.md#protected-deployment-identity-and-validation).
  Build/inspect-only distribution work cannot satisfy real installation trials.
- Preserve Unknown for effects without verifiable receipts; cancellation or
  process termination does not roll back effects or permit automatic replay.

Keep this decision open until the accountable owners sign off on the applicable
real-boundary evidence. Reconsider the mechanism if attributable network denial,
protected identities/dependencies or required fixed controls cannot be enforced
without broadening ambient authority. Other R02 branches may close independently.

**2026-10-06 accepted dependency/review amendment:** after the
[W2 real-boundary trials](../experiments/r02-w2-dependency-proof/README.md),
the owner selected best-effort tracking of other scripts/modules/binaries
for both bundled and future user scripts. The user granting permission is
responsible for the script's overall actions within its admitted scope.
The user can view/approve internal scripts: every manifest-listed file is
available via named read-only tabs. The complete declared script-set hash,
definition identity and observed-content-change revocation rules remain exact.
Discovery gaps and possibly undetected transitive changes must be disclosed.
See [the authoritative rule](Built_In_Skills.md#best-effort-transitive-dependency-tracking).

ACL projection and no-child mitigation are rejected as **exact** dependency
mechanisms: native denials coexist with undeclared byte/module/script execution,
and no-child denies declared helpers too. The amendment removes universal
dynamic-dependency denial as a default script-grant condition; it does not
convert these trials into strict enforcement success. Separate in-memory
helper/entry execution and an owned fixed effect were observed; native fixture
loading is blocked by absent compiler, and real Windows controls were not run.
No typed broker/adapter substitution was selected. W1/W3/W4, protected runtime
resolution, R11/R16 and installed R17 evidence remain outstanding; no ambient
execution, general user-script exposure or production profile is authorized.

### 2026-10-28 Accepted Script-Preserving Host Bridge

The owner selected **A**, the narrowly typed script-to-host bridge, after explicitly retaining actual in-memory PowerShell execution and complete multi-file packages, including shared `.ps1` resources.
This is not the earlier native-substitution alternative: the reviewed entry and helper scripts still execute. The existing [helper callback](../src/Kora.Definitions/Skills/session-control.ps1) motivates the cross-process boundary.

The host may implement an authenticated request/receipt protocol for only the existing immutable bundled lock/shutdown/restart packages.
A callback request is not authority: the host independently resolves the exact package, invocation and current grant, then applies original-request lineage, mandatory confirmation/authentication, privacy/channel, session/ownership, durable audit and required physical resource joins before an effect.

Keep the complete declared script set and resource mapping exact, helpers separate and ordered, and shared-resource invalidation dependency-wide under the [package contract](Built_In_Skills.md#script-preserving-host-bridge).
No script extraction, arbitrary executable text/path, general shell API, new account privilege, elevation, security-policy modification or unqualified runtime enablement is selected. No real shutdown/restart trial is authorized.

The selection permits implementation, not a claim that the bridge, contained worker, native effects or qualification have been delivered.
Unknown readiness remains unavailable under the [I/E/Q policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy); missing physical/lab evidence is not an implementation prerequisite. Request acceptance is not physical effect completion; uncertain outcomes never authorize automatic replay.

Kora-owned/user skills, agent profiles and model proposals do not inherit this fixed callback capability.
They retain the same host governance while executable source/profile admission remains separate; arbitrary generated/imported scripts remain [R27 scope](Implementation_Roadmap.md#optional-and-deferred-work). A declaration, source label or permission level cannot register an effect or turn model content into code.

Residual risks include compromised worker messages, stale/replayed requests, shared-helper changes and effects whose completion cannot be observed.
Reconsider here before broadening the effect set, source/profile admission, trust boundary or privilege activation. The [security contract](Security_Data_Flows.md#windows-containment-continuation-gates) and [acceptance criteria](Acceptance_Criteria.md#no-self-modification-gate) retain their independent enforcement and qualification requirements.

**Accepted P1: existing shutdown privilege activation.** The owner explicitly selected P1: temporary activation of only the already-assigned shutdown privilege for the exact authorized host shutdown/restart operation, restoring prior state afterward.
Windows documents that [shutdown/restart through `ExitWindowsEx`](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-exitwindowsex#remarks) requires enabling `SE_SHUTDOWN_NAME` with `AdjustTokenPrivileges`.
Do not grant an account right, elevate, change policy or transfer privilege to a worker. Prefer a private duplicate of the host's effective token so concurrent host work never acquires the temporarily enabled right. Missing authority or failed activation/restoration must be reported explicitly; no shell fallback, retry or real power trial is authorized.

## D-015 Unified Action Catalogue (Proposed)

**Status: Proposed, 2026-12-09. Owner: Product and security leads.**

The [unified action catalogue proposal](Unified_Action_Catalogue.md) would catalogue every Kora-owned UI action with typed schemas and explicit user-click, user-voice, user-text and model lanes. Deterministic parsing or admitted local interpretation would produce requests to one host targeting/readback/confirmation/audit pipeline, not new authority.

This is a documentation-only review proposal, not acceptance, implementation approval or enablement. It preserves [D-008](#d-008-approval-and-grant-implementation), [D-011](#d-011-shared-interaction-and-model-tools) and [D-012](#d-012-accepted-trust-boundary-and-verification).
The [permission levels](Session_Permission_Levels.md) and [host-only model exclusions](Internal_Model_Tools.md#host-only-operations-never-model-tools) remain authoritative.

Review the [merged-route mapping](Unified_Action_Catalogue.md#proposed-migration-map-from-merged-voice-work), [parked/D32 placements](Unified_Action_Catalogue.md#proposed-placement-of-parked-and-d32-work) and [open questions](Unified_Action_Catalogue.md#open-questions-for-the-user) before selecting a bounded implementation.
Existing phrases and domain safeguards remain until per-tool parity; no further per-button grammars or generic model UI executor are proposed.

Progress, 2026-12-10: the user answered the open questions on 2026-12-09. The bounded slices listed under [delivered bounded slices](Unified_Action_Catalogue.md#delivered-bounded-slices) have merged without accepting the broader migration. Outstanding work is listed under [remaining follow-ups](Unified_Action_Catalogue.md#remaining-follow-ups). This status stays Proposed until the accountable owner signs off.

## Decision Completion

For every completed decision:

1. Link the evidence or reproducible test result.
2. Record the selected option and material rejected alternatives.
3. Update all affected design and acceptance documents.
4. Record residual risks and an explicit reconsideration trigger.
5. Change status only after the accountable owner signs off.
