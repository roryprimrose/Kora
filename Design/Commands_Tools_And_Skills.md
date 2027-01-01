# Commands, Tools, Skills, and Model Interaction

Status: interaction and implementation contract. Proposed tool loops, skill
runners and agent profiles are not enabled by this document.

The [canonical model-tool catalogue](Internal_Model_Tools.md) owns IDs, schemas,
lanes and unavailable descriptors. The [roadmap](Implementation_Roadmap.md)
owns delivered status; [Commands](../docs/commands.md) owns current exact syntax.
Native delivery or instruction selection never grants model, execution,
approval, session or egress authority.

Apply the [product-admission and retirement decision](MVP_Scope.md#product-admission-and-realignment) before adding or exposing an action. The current calculator/clock delivery sections below describe implementations approved for retirement, not continuing approval for utility expansion.

Pending-queue cancellation preparation uses
`session queue cancellation review <session-id> <task-id>[,<task-id>...]`
and explicit `session queue cancellation help`. This reserved exact-session
family opens the existing private native pending subset selector/review; it
does not confirm cancellation or introduce a model descriptor. The
[command guide](../docs/commands.md) owns grammar and
[Work Management](Work_Management.md#delivered-atomic-selected-pending-cancellation---2026-10-12) owns the
complete-subset/revision and separate native-confirmation boundary.

For capability-specific limits, use [configuration](User_Configuration.md),
[source storage](Skill_Storage.md), [file ingestion](File_And_Folder_Ingestion.md),
[providers/memory](Model_Providers_Memory_And_Knowledge.md) and
[security](Security_Data_Flows.md), rather than repeating their delivery
narratives here.

## Delivered Artifact Invocation

In the Chat window's session message box, an exact built-in command phrase or
alias runs through the ordinary typed-command owner without requiring `/` or
the assistant name, regardless of model availability. Matching uses the existing
normalization and complete phrase, never a partial sentence or substring. This
includes stop/cancellation, listening, setup, model switches, application
lifecycle and power commands; their existing reviews, confirmations, audit and
host admission remain authoritative. Prefix routes and voice behavior are
unchanged ([W9 decision](Decision_Register.md#simplified-session-chat-workbench---2026-11-27)).

Exact `run`/`use` selections of a registered bundled prompt also work without
the name, with no inline request. They only open the existing private parameter
form; source validation, literal input, preview, exact Active session and
separate submission remain mandatory. Owned/shared prompts, skills, agents,
instructions and MCP retain their existing explicit prefix routes.

Unmatched typed text goes through ordinary session model admission. If the
session has no enabled or available model, Kora keeps the unsent text and offers
**Open Settings > Models** through the guarded `OpenSettings` response action
with path `settings.models`. Unknown or held private/model state fails closed;
presentation does not grant model execution or choose another provider. Settings
remain in the Workbench.

For explicitly selected reviewed owned v3 guidance, missing required literal values are collected through [source-bound private questions](../src/Kora.Application/Skills/OwnedSkillInvocationWorkflow.InputQuestions.cs) before the existing complete invocation preview.
Original-channel replies are data only; source selection, target selection, enablement and final native confirmation remain separate.
Both direct ID/version and readable-name consumers use the same canonical binding/expansion and local execution path ([complete user operation](../docs/owned-skill-authoring.md#required-literal-guidance-inputs)). No tool parameters, parser aliases, provider fallback or new runtime are introduced.

The separate [native owned observation workflow](../docs/owned-skill-authoring.md#author-and-run-an-ordered-host-observation-workflow) declares and executes one to six explicit original read-only catalogue actions in order.
Its native v4 declaration does not accept v3 literal input questions or template expansion. It saves disabled, separately reviews/enables the exact source/request/Active target, independently approves each action and shows a complete source-labelled native result or joined failure/cancellation. It does not expose a seventh tool or a model runner ([host owner](../src/Kora.Application/Skills/ObservationSkillWorkflow.cs)).

The bounded [owned-package operation](../docs/owned-skill-authoring.md#author-and-use-one-host-webpageget-skill) is explicitly selected by exact saved ID/version, not automatically registered as an artifact. Native v2 declares only host WebPageGet; save stays disabled, source review/enablement and exact target/request/URL confirmation precede independent per-action approval. The [common reviewed consumer](../src/Kora.Application/Skills/ReviewedToolSkillInvocationWorkflow.cs) binds source-specific storage admission without changing instruction-only purposes or shared-root read consent.

The separate [reviewed declarative WebPageGet workflow](Skill_Storage.md#reviewed-declarative-one-tool-invocation) now supports one or two explicit finite destinations, at most one independently approved call per destination and one genuine retained answer or truthful terminal. The host owns scope, cumulative budgets, current source/session/action authority and joined cancellation; [comparison guidance](../docs/tools-and-built-in-skills.md#two-source-comparison-skill-example) remains skill prose. This does not widen ordinary artifact invocation, MCP or hosted disclosure.

Kora has one source-qualified artifact invocation route for bundled skills and
compatible skill, instruction, prompt, and agent definitions. The route is
available from the typed composer and activated voice:

- direct slash command: `/lock`, `/restart`, or `/shutdown`;
- kind-qualified slash command: `/skill lock`;
- bundled USER prompt: `/prompt rewrite-for-clarity` (or `/rewrite-for-clarity`);
- activated voice: `Kora, run lock`, `Kora, use the restart skill`, or
  `Kora, use <artifact> to <request>`.

`ArtifactDefinition` is the portable Core contract for the artifact identity,
kind (`Skill`, `Instruction`, `Prompt`, or `Agent`), display metadata, slash command,
spoken names, source, version, definition digest, and bounded instructions.
`Kora.Definitions` owns the fixed mapping from embedded resources to those
definitions. Command and spoken-name conflicts fail catalogue construction.
The same `ArtifactCommandRouter` parses typed and voice input, so adding future
instruction or prompt registrations does not create another presentation-only
dispatcher.

Non-parameterized artifact selection produces a `LocalModelArtifact` that is passed separately from user
text to the qualified local-model adapter. The adapter puts source-qualified
artifact instructions in the system context and keeps the user's request in
the request prompt. Clarification turns retain the exact selected artifact.
Unknown or incomplete slash commands fail closed and are not reinterpreted as
free-form model requests.

The immutable bundled **Rewrite for clarity** prompt and owned native v2 prompts
instead enter the existing private parameter form. Inspect the selected source,
enter literal text, preview the complete unchanged expanded USER request, select
one exact existing Active conversation, review retention and separately confirm.
The canonical conversation submission retains that USER message and returns a
genuine answer or truthful terminal; selection and preview make no model call.
The resource is explicitly registered in Definitions, never a fake owned file,
system-policy injection, writable extraction or separate built-in execution.
Source/use/catalogue, input, target, privacy and channel changes retire consent.
See [complete bundled operation](../docs/instruction-editor.md#use-bundled-rewrite-for-clarity).

The response composer binds its `/` dropdown to that same catalogue. A bare
slash lists all available artifacts; command text and optional
`/skill `, `/prompt `, `/instruction `, or `/agent ` qualification filter it. Pointer
selection and Up/Down/Enter insert the canonical direct command; Escape closes
the list. Each entry shows command, name, description, and source.

At composition, the embedded catalogue is combined with bounded compatible
disk definitions. Kora-owned roaming `Skills`, `Instructions`, `Prompts`, and
`Agents` folders and recognized VS Code and VS Code Insiders customization
locations are read without whole-profile scanning. Each location is searched up
to three folders deep (a skill package ends its branch; `.git` and
`node_modules` are skipped). A folder link is never traversed: it is resolved to
its final real folder, which is admitted only on a fixed local drive, outside
protected roots and with a trusted profile owner, and then read through that real
path with the normal pinned non-reparse boundary. Refused links are listed as
unavailable ([folder rules](../src/Kora.Windows/ArtifactDiscovery/DefinitionFolders.cs),
product-owner direction 2026-12-03).
Customizations keeps the active Kora profile's per-kind roots fixed, even when an old complete list omitted one.
The User list for each kind includes all other configured folders, initially personal `.copilot/skills` and
`.agents/skills` for skills, and Code and Code - Insiders `User\prompts` and `User\profiles` for editor definitions.
Removing or changing a registration never moves or deletes files. An empty User list stays empty after restart;
**Restore default folders** appends only missing defaults of the selected kind. Version-two additions migrate in
memory to defaults plus additions; complete lists and MCP choices survive the next explicit version-four write
([preferences](../src/Kora.Application/Configuration/LocalArtifactDirectoryPreferences.cs)).
MCP manages additional JSON files, not the automatically discovered read-only files. Changing a location is not
permission to edit a file, enable a component, run a server or transfer a review.
The [location check](../src/Kora.Application/Configuration/ArtifactDirectoryConfigurationService.Locations.cs)
reports unavailable paths independently of components, including when the catalogue is empty. A missing optional
default is quiet until observed; an empty readable folder is healthy. A separate bounded device-local marker
(`artifact-defaults-seen-v1.txt`) remembers only digests of successfully checked default paths and their kinds
across restarts. It contains no paths or file contents and never grants access, registers a location or restores
a removed default. Rechecking never creates a missing source folder or file.
Each complete list is bounded to 32 absolute directories, preserving room for all 16 legacy additions alongside defaults; MCP remains bounded to 16 files. Additional directories use the same patterns and processing
pipeline as default roots. Strict UTF-8, byte/file/depth bounds,
frontmatter, skill folder/name agreement, `user-invocable`, and catalogue
uniqueness are validated. Invalid or conflicting discovery fails closed. An
individual external file Kora can't parse (for example unsupported frontmatter)
is not admitted and is counted in diagnostics, without withholding the other
definitions or stopping startup; Kora-owned definitions stay strict (2026-12-03).
Kora watches configured roots, debounces disk notifications, builds
a complete candidate catalogue, and atomically publishes it only after every
definition and cross-artifact uniqueness rule passes. Invalid intermediate or
saved content leaves the last known-valid catalogue active and surfaces a
reload failure. Added, changed, renamed, and removed artifacts become available
without restarting Kora.

Artifact identity includes its exact content digest. Current prompt-template and
admitted task/skill workflows retain their source revalidation. Non-prompt
fallback model selection and its named action/question/grant proposal tree are
retired; discovery or old preferences cannot restore authority
([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).

### Owned metadata inventory navigation

The existing skill inspectors have exact typed/current-name activated navigation: `open skill packages` / `show skill package review`, or `open shared skill sources` / `show shared skill sources`. See [exact syntax and review-only limits](../docs/commands.md#open-existing-skill-reviews).

They activate the same singleton native controllers, not artifact `run`/`use`/`apply`, a model tool or a selector ([owning definition boundary](Definition_Management.md#delivered-native-skill-metadata-navigation)).

The delivered owned native editor also provides literal metadata search, observed-use filters and exact stale-safe row inspection for its existing Instruction/Prompt filename inventories only.
Its independent [native Go to line](../docs/instruction-editor.md#go-to-a-line-in-the-displayed-source)
is a local caret gesture over the exact currently displayed owned source,
including dirty/invalid drafts. It has no command/model/voice route, source I/O,
validation, writer or use authority and does not depend on literal Find.
One bounded portable logical-line index preserves exact UTF-16 offsets and
CRLF/CR/LF separators. Explicit Go consumes an ownership/private/buffer/lifetime
fence before synchronous native focus/caret acknowledgement; stale requests
require explicit retry. Each native Go control binds its request epoch so
delayed retired-control clicks cannot navigate an explicitly reopened buffer;
native source detachment also retires the request.
Profile/bundled/read-only/unknown sources stay unavailable.
The consumed I subset is the existing owned editor and host/privacy admission;
unrelated provider, hardware, installed or experiment E/Q evidence is not a
prerequisite for deterministic native navigation validation.
Explicit List/Refresh uses existing admission/reconciliation; filtering remains in-memory and model-free, with no source writes, activation or first-result loading. Typed/current-name activated List/Inspect opens the same native route; no new model tool or typed search grammar is registered.
Observed catalogue state is not current disk integrity. Unavailable/stale choices require Refresh/reselection while the original/draft stays open. See [owned inventory controls](../docs/instruction-editor.md#search-observed-owned-metadata); profile-original editing and the full definition source matrix stay deferred.

The editor's separate [displayed-buffer literal Find](../docs/instruction-editor.md#find-in-the-displayed-owned-buffer)
is native-only (Ctrl+F, first/next/previous/clear), not an inventory query, typed/activated command,
dictation route or model tool. It searches only the exact owned memory buffer, including dirty text,
without source reads, selection retargeting, save/validation/rebase, enablement or execution.

### Proposed Instruction Authoring

The existing native owned Instruction/literal Prompt editor delivers only [open-draft structural Validate](../docs/instruction-editor.md#validate-the-open-draft-without-saving), through its button and exact plural-kind `validate` controls. It shares Save proposal preparation, not a model tool or conversational authoring engine.
Validation observes captured bytes and existing catalogue metadata without store I/O, reload, preference/use mutation or network/model activity. Findings grant no approval or execution authority; Save independently confirms the current prepared bytes. Profile-original and broader authoring remain deferred.

Standalone Kora and compatible profile instructions will use the same
conversational proposal, rendered preview, exact source/diff, validation,
conflict and native Save-confirmation experience as declarative skill
authoring. The instruction variant edits one `*.instructions.md` file and omits
the skill package tree, fixtures, dependency tests and skill
capability-enablement workflow. Changed instruction applicability still
requires exact revision/scope review. Voice and typed input may propose edits.
Profile saves may replace only the exact discovered source file after
file-identity and base-digest revalidation; they do not provide a general
model-directed file writer. This authoring workflow remains proposed; live
read-only rediscovery above is delivered.

Running an artifact means applying its declarative instructions to the current
model request. It does not execute a packaged script, approve an operation,
create a grant, or prove an outcome. A selected artifact may lead the model to
propose an existing registered host action, but that proposal still converges
on the normal host-owned validation, approval, audit, privacy, and execution
path. The embedded session-control scripts remain inspection-only until their
separate runtime and containment work is admitted.

### MCP configuration sources and future request use

The same Settings source list also accepts additional MCP server configuration
**files**. Kora reads its own roaming `Mcp\mcp.json`, VS Code and VS Code
Insiders `User\mcp.json`, and Claude Desktop
`claude_desktop_config.json` when present. Additional entries must be absolute
file paths. Both the VS Code `servers` shape and the `mcpServers` shape are
accepted under strict UTF-8, JSON depth, byte, server-count, transport, and
identity bounds. A configured missing or malformed file fails closed.
These configuration files are watched under the same debounced reload
lifecycle, so server metadata and app-level selection surfaces refresh without
an application restart.

Configuration inspection retains only a source-qualified server ID, name,
transport class (`stdio` or HTTP), source file name, and app-level
included/excluded state. Commands, arguments, URLs, headers, environment
values, and credentials are not copied into presentation or model context.
Inclusion is an audited device-local preference and is not connection,
capability, account, egress, tool, or execution approval.

Live MCP use remains gated by R20. When that runtime is delivered, every
voice, typed, and native-UI request must resolve MCP availability through one
host-owned catalogue:

1. begin with app-included servers only;
2. intersect that set with the session's explicit included server and
   capability selection;
3. perform fresh connection/capability discovery and policy admission;
4. expose only admitted capability names and bounded descriptions to the
   selected model for that request;
5. route every proposed call through the normal permission, approval, egress,
   audit, cancellation, and result-provenance boundaries.

Unknown session selection, stale discovery, unavailable identity, or missing
policy state excludes the server and its capabilities. Model awareness never
comes from raw configuration JSON and cannot itself include a server, create a
grant, connect, or invoke a capability.

#### Governed local stdio execution profile

The separate installed-process profile uses the official SDK `StreamClientTransport`
and the same strict request/response admission, tool/schema mappings, original-user
task owner and result-continuation policy as HTTPS. Its truthful transport identity
is a credential-free executable/arguments/cwd/explicit-environment digest, never a
fabricated delegated account. Unknown host tool mappings remain unavailable.

Only an exact installed fixed-drive executable, literal arguments, canonical cwd
and bounded explicit environment are admitted. Windows holds native executable
and directory identities before native review. Separate fresh native LocalUi/Once
launch and owned-root cleanup proposals bind that held identity; reusable grants
and generic bounded reads cannot supply either authority. The process is not
sandboxed and may mutate, network or spawn descendants under the user's rights.

The host owns the root and all physical stream work. Stderr is undecoded,
content-free and bounded to 4,096-byte reads/65,536 lifetime bytes; byte 65,537
retires admission. Shutdown closes stdin, waits five seconds and only then may use
separately current consent to terminate the still-owned root, never its process
tree. Unknown exit or stream joins retain ownership and report unconfirmed.
No automatic runtime/package installation, reconnect or provider trial is added.
See [local stdio guidance](../docs/mcp-transport.md#reviewed-local-stdio-profile).
The declarative MCP skill bridge remains HTTPS/account-specific.

#### First HTTPS read-only execution profile

The host owns optional [MCP authorization](https://modelcontextprotocol.io/specification/2026-07-28/basic/authorization) because server configuration, tools and models cannot authorize a network destination or hold user credentials. For example, an included public reference server can offer resource discovery without an account, while a private server requires a separate browser sign-in.

- [Check access](../src/Kora.Application/Hosting/SessionConversationService.McpAccess.cs) is native-only on an included HTTPS row. After exact destination review, one [credential-free initialize](../src/Kora.Windows/Mcp/McpHttpConnection.cs) checks the bounded stateless JSON profile. Listing, editing, enabling and refreshing configuration never send it. This is not approval for subsequent discovery, reads or tools.
- Only a valid initialization offers explicit public access for this source revision. A Bearer challenge or bare 401 offers **Sign in**; other unsupported challenges do not establish public access. A later challenge stops the operation without retry. Never switch a failed signed-in request to anonymous access.
- [Sign in](../src/Kora.Windows/Mcp/McpOAuthClient.cs) resolves same-origin protected-resource metadata for the exact resource. Native review names the resource, issuer and requested scopes before issuer traffic. Accept an optional pre-registered public client ID or request dynamic public registration. Require HTTPS issuer metadata, same-origin authorization/token/registration endpoints and S256 PKCE.
- Use the system browser and a bounded, state-checked [loopback callback](../src/Kora.Windows/Mcp/McpOAuthLoopback.cs). Bind the resource in authorization, exchange and refresh. Neither the model nor the MCP SDK can start interactive sign-in, receive credentials, retry sends or choose another destination.
- [Windows access management](../src/Kora.Windows/Mcp/WindowsMcpAccounts.cs) binds the source ID and destination to one protected credential. A new sign-in gets a new identity. Only a reviewed connection may renew an expiring token; refresh does not replay an operation. **Sign out** withdraws leases and deletes local credentials even when disabled, expired or unreadable. It does not end the browser session or revoke the provider grant.

The [interaction guide](../docs/mcp-transport.md#external-read-only-https-servers) describes the complete setup and recovery flow. Public and delegated selections have distinct approval identities. Neither establishes a trusted tool mapping. The separate local process and delegated-only skill profiles are unchanged.

The host-private source resolver pins the complete configuration-file bytes,
requires current app inclusion, and accepts only `url` and optional
`"type": "http"` fields for execution. It rejects inline headers, environment,
launch configuration, user-info, query strings and fragments. Ordinary metadata
inspection still supports its existing stdio/HTTP shapes, but duplicate JSON
fields now fail closed rather than selecting an ambiguous definition. A source
revision or inclusion change requires fresh review and discovery.

Metadata reads also retire the in-flight source lifetime when they observe changed
complete file bytes, exclusion or source withdrawal. A failed configuration read
withholds all previously observed source lifetimes. Restoring old bytes or
inclusion cannot revive an old discovery or native review; an unchanged successful
refresh preserves it. This bounded in-memory retirement is independent of grants
and does not claim detection of filesystem changes never observed by the host.
Recovery requires a fresh explicit request with current source resolution,
discovery and native approvals; no automatic reconnect or retry is added.

The [bounded source editor](Definition_Management.md#bounded-kora-owned-https-mcp-entry-editing) completes creation/editing
of one Kora-owned canonical `Mcp\mcp.json` HTTPS entry through native URL/type fields, complete exact-entry review
and a separate atomic Save confirmation/readback. It accepts a sole `servers` or `mcpServers` root collection and preserves all unrelated bytes.
Saving disables the source and independently removes inclusion before publication; it grants no connection, account, capability, tool, egress or model authority.
Personal/additional configuration, stdio and credential/authentication fields are not writable.

The [capability parser](../src/Kora.Core/Mcp/McpCapabilityProtocol.cs) targets MCP `2025-06-18` with exact JSON-RPC correlation and typed failure. Negotiation admits tool-only, resource-only, prompt-only and mixed servers. Explicit metadata discovery supports opaque cursor pagination with hard page/item/byte bounds, duplicate/cursor-cycle refusal and no partial-success inventory.

The tool schema subset remains a closed flat object with at most eight bounded string/integer/Boolean fields. Unsupported definitions remain visible with an unavailable reason without hiding supported siblings.
Tool use still requires a host-owned read-only mapping pinned to endpoint/account/source/tool/schema. Server instructions, descriptions, annotations and `readOnlyHint` never populate that mapping ([admission](../src/Kora.Application/Mcp/McpInvocation.cs)).

Kora owns persisted consideration choices: server inclusion is the master gate; Tools, Resources (including resource templates) and Prompts have default-enabled category defaults and individual exceptions.
Category Enable all/Disable all resets exceptions and applies to newly discovered entries. Server exclusion preserves child choices. Capability mutations advance category revisions so disable/re-enable cannot revive old reviews ([policy](../src/Kora.Core/Mcp/McpCapabilitySelection.cs)).

The [private manager](../src/Kora/McpCapabilityManagerEditorView.cs) completes explicit discovery, server/category/item editing, full change review and separate confirmed audited Save/readback. Choices live in device-local preferences, never external MCP JSON.
Enabled preference, supported definition, fresh discovery, host policy, session selection and operation/disclosure approval are distinct states; unknown or corrupt control state is unavailable.

The [canonical content workflow](../src/Kora.Application/Hosting/SessionConversationService.McpCapabilities.cs) completes resource selection/review/read/display, scalar resource-template parameter expansion/read, and prompt argument review/retrieval/preview.
Optional local question/prompt use separately reviews complete unchanged text before a tool-free model turn. Embedded resource identities and resolved URIs recheck resource exclusions; MCP URIs cannot open local files or alternate destinations.

Only text and embedded text resources are admitted. Unsupported binary/image/audio blocks, roles and mixed replies reject the whole operation; prompt roles remain lower-trust template data, not genuine history or host policy.
Native, original typed/activated-voice and model-free routes share source/session/privacy/approval/audit/lifecycle owners. No subscriptions, automatic context population, cached grants, provider-native tools or production connector qualification are introduced ([user interaction](../docs/mcp-transport.md)).
String `maxLength` uses decoded Unicode scalar count, including supplementary
characters as one and combining marks/joiners separately, without normalization.
The independent complete 2,048-byte UTF-8 argument bound includes JSON escaping.
Malformed Unicode and either exceeded limit fail before invocation approval or
dispatch in the shared direct/model validator ([argument guidance](../docs/mcp-transport.md)).

The Sessions composer provides explicit server/account selection, connection and
schema review, one host-mapped tool selection, exact outgoing-argument approval,
and a local model turn through canonical asynchronous host dispatch. It displays
the actual bounded inert tool result separately from the genuine retained
assistant answer. `use selected mcp tool <task>` and `stop mcp` use the same exact
foreground selected-session route; they never choose a server, account, session
or tool implicitly. Authentication/approval still uses mandatory native review.
The original voice/UI channel is preserved. Cancellation closes new dispatch
and publication; the owner joins late provider/transport work before disconnect.
Cancelling or dismissing the discovered-tool selection ends the original request
as cancelled, not denied, after revalidating current session, source and approval
authority. It requests no arguments, tool/schema approval, model turn or tool call,
publishes no result, and joins the already-open connection before release.
An unknown non-null tool choice still fails closed as an invalid selection.
This applies equally to model-assisted and explicit model-free requests; durable
task state retains its existing conservative dispatch/uncertainty semantics.

After the authenticated exchange is physically joined, the [canonical owner](../src/Kora.Application/Mcp/McpInvocation.cs) screens the complete observed result for private LocalOnly use and pauses before returning it to the model. The [native review](../src/Kora.Application/Mcp/McpReview.cs) shows unchanged Text/StructuredJson, observation time, source/server/account/schema, original Active conversation/task/channel and retention.

Separate **Consent to one local continuation** is mandatory for that exact result and original bounded task. Connection, schema and invocation grants, including This session/Always, cannot supply or renew result-use consent. The [authorization owner](../src/Kora.Application/Interaction/HostAuthorizationService.cs) offers only one-use consent and does not reuse grants or automatic session-level approval. The same gate applies to the reviewed MCP skill bridge.

Declining retains a truthful `Denied` / `ToolResultRejected` original conversation terminal without a result-bearing model request or fabricated answer. The completed external read is not rolled back. Source/account/session/privacy changes or cancellation suppress continuation; uncertain completion remains unconfirmed without retry. The model-free invocation below is unchanged and requires separate follow-up review only if the user later asks a new question ([regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.McpContinuation.cs)).

For provider-independent execution, **Invoke reviewed MCP tool without a model**
or `invoke selected mcp tool` uses the same explicit foreground server/account,
connection review, host read-only mapping and tool/schema selection. The original
user supplies the bounded required JSON arguments; submitting that input is not
permission to send it. A separate exact invocation review approves destination,
account, tool, schema and outgoing arguments. The canonical MCP invocation and
original-session cancellation owner perform one exchange, physically join the
transport, and display only its actual inert result. No model is selected or
called, no assistant answer is fabricated, and unsent conversation input stays
unchanged. Task/audit outcomes remain durable; the tool result is a volatile
original-session presentation. Cancellation or an uncertain dispatched outcome
does not claim remote rollback and never retries automatically.

The shared invocation owner revalidates the exact public or delegated access reference
after physical transport join, before any result-bearing native review or local
continuation, and at terminal readback before publishing either route's result.
Account removal or changes to its identity, revision, credential reference or
destination suppress disclosure without rewriting an already committed terminal
receipt. Disposing a credential lease does not end result-disclosure authority
checks or grant a replacement account the original approval.

An exchange disconnect, disposed transport, or transport-owned cancellation
retires that invocation's connection without reconnecting, retrying or falling
back. A failed tool exchange completes the original conversation as
`Unknown` / `ToolResultRejected`, with no assistant answer or tool-result
publication; the exchange audit remains `Unknown`, not a claim that the remote
read never occurred. Inspect the original request and explicitly start a newly
reviewed request to recover. Failure-only completion still requires current
session, configuration-source and approval authority; storage, audit or host
authority failures remain explicitly unconfirmed. Caller cancellation retains
its existing cancellation policy. The existing 30-second per-exchange deadline
also covers serial waiters. Lifetime/account withdrawal cancels waiting
exchanges before any new send, and disposal retains the handler and credential
lease until cancellation-ignoring work actually terminates.

[Windows connection establishment](../src/Kora.Windows/Mcp/WindowsMcpConnectionBroker.cs) has one fixed 30-second overall deadline spanning delegated account acquisition, account/egress qualification checks and public-DNS admission.
Cancellation signals do not release startup ownership or an acquired credential lease until cancellation-ignoring startup work actually terminates; late success is rejected without publishing a connection.
This deadline is separate from the independent 30-second per-exchange deadline and adds no automatic retry, reconnect or profile enablement.

The separately reviewed [declarative MCP skill bridge](Skill_Storage.md#reviewed-exact-read-only-mcp-skill)
reuses this route for one closed exact tool/source/schema dependency and the original user's independently selected account and arguments.
The skill is local-only untrusted guidance, not a new model-tool catalogue, effect mapping or connector approval.
Current discovery, source inclusion, session capabilities, permission, native consent and physical-send checks remain independent.

The [shipped broker](../src/Kora/Program.cs) has no preinstalled account or trusted external tool mapping. [Deterministic access tests](../tests/Kora.Windows.IntegrationTests/WindowsMcpAccountsTests.cs) exercise the implementation without qualifying a live connector or granting remote model disclosure.

The [official SDK connection](../src/Kora.Windows/Mcp/McpHttpConnection.Sdk.cs) constructs execution requests. The separate access check shares its [initialization parameters](../src/Kora.Windows/Mcp/McpSdkConnection.cs) and strict response validation without starting an execution session. [SDK transport regressions](../tests/Kora.Windows.IntegrationTests/McpSdkTransportTests.cs) exercise the route without a live endpoint.

## Responsibility and Terminology

The [canonical catalogue](Internal_Model_Tools.md) owns tool IDs and caller lanes;
the [user guide](../docs/tools-and-built-in-skills.md) explains current behavior.
This page owns shared interaction semantics; [Interaction and Sessions](Interaction_And_Sessions.md)
owns durable work-session identity, routing, history and concurrency.

"Built in" describes a capability's product ownership and source, not a single execution mechanism.
Kora exposes its own functionality as host tools and packages repeatable outcomes as skills.
The model selects or proposes; the trusted application validates, authorises, executes, and presents.

| Concept | Responsibility | Example |
|---|---|---|
| Command / intent | User-facing entry point identifying a request; exact phrases belong to a host-owned routing catalogue | "What is the state of the current session?" |
| Host action | A registered operation with typed inputs, effect classification, and an implementation owned by Kora | Query session state, open settings, stop speech |
| Tool | A model-facing invocation contract for an admitted capability, with an input schema and structured result | `sessions.get` |
| Skill | A source-qualified, versioned package describing an outcome, selection guidance, inputs, instructions/workflow, and required tools/tasks | "Lock the machine" |
| Executable task | A registered effect implemented by exact approved resources and a permitted invocation | `session.lock` backed by an embedded `.ps1` |
| Prompt | Optional explicitly invoked saved-request template; not an execution engine or ongoing policy | Summarise this document as decisions, risks, and next steps |
| Instructions | Reviewed scoped guidance applied to relevant requests; never host policy or execution authority | Use Australian English in this session |
| Agent profile | Declarative specialised role and bounded references/constraints; not a running agent or grant | Read-only review role using admitted skills/tools |
| Agent / runtime | The model/tool iteration that requests capabilities, consumes results, and continues the admitted task | Ask for status, receive observed state, explain the blocker |
| Grant | Host-owned permission for an exact operation and scope; executable grants bind implementation bytes and invocation | Once/session/always approval for the registered lock task |

A host action can be exposed as a tool and invoked directly from a command or UI.
A skill can use several tools, or describe one simple executable task.
A registered skill task can itself have a tool interface; skill and tool are complementary layers.
Do not require a skill or PowerShell process for every internal Kora operation.
Conversely, selecting a skill does not execute a script or create a grant.

### Action exposure is the default

This rule applies only after a user-visible capability has passed [feature admission](MVP_Scope.md#feature-admission). It does not require exposing every helper, metadata field or intermediate preparation step as a command, native control or model tool.

For every new user-visible Kora action, design review must consider three
entry points backed by the same registered host action:

1. a deterministic UI control where visual interaction is appropriate;
2. one or more exact host-owned commands for common, unambiguous requests; and
3. a typed model-facing action/tool descriptor so a model can identify the
   action from natural language and propose it through the normal host gate.

Implement all applicable entry points rather than making ordinary actions
UI-only or requiring model inference for an exact common command. Exact
commands and model proposals must converge on the same validation,
authorization, execution, audit, cancellation, and result implementation;
they must not grow independent effect handlers with different safety rules.
The model-facing description includes when to use and not use the action, its
typed inputs, availability, effects, and result semantics. Advertising an
action lets a model identify and propose it; it never grants authority to
execute it.

Omit an entry point only for a concrete reason, such as no meaningful static
phrase, required interactive/visual selection, excessive parameter ambiguity,
privacy or origin restrictions, an unavailable dependency, or a capability
that has not passed its containment and authorization proof. Record that
exception in the capability catalogue with the supported alternatives. Do not
use implementation convenience, a missing screen, or the assumption that a
model can paraphrase everything as the reason to omit deterministic access.

Capability work is incomplete until focused tests prove that every declared
exact phrase and admitted model proposal resolves to the intended registered
action, that both routes apply the same policy, and that unavailable,
unauthorized, ambiguous, or invented actions fail closed. Catalogue tests must
also detect conflicting normalized phrases and descriptors that advertise an
action with no registered dispatcher.

The bounded [current-answer read proposal](Internal_Model_Tools.md#structured-interaction-presentation-and-speech) uses a separate explicitly reviewed local tools-none interpretation phase, not an ordinary tool callback. It captures the current ordinary source before inference, joins the planner, preserves the visual source through separate review and reaches the native/exact `SpeechReadOnce` executor only after the eligible original-user decision. Model output can repeat only the served opaque target reference, never speech text ([owner and protocol](../src/Kora.Application/ViewModels/MainViewModel.ResponseReadProposal.cs)).

Report completion against the approved user operation. Merely opening a surface or filling a field is navigation/preparation, not completion of Find, rename, request submission or task management. Provide equivalent voice/UI review and confirmation where permitted; mandatory OS/provider authentication and documented privacy/channel exceptions remain intact.

An executable task here means a registered effect; a scheduled user task in the work ledger can contain several such invocations.
Keep their identities distinct in proposals, approvals, and receipts.
Identifiers and payloads below are illustrative contract concepts, not a published SDK or manifest schema.

## Registries and Model Discovery

### Built-In Tool Source Layout and Implementation

Built-in tool action implementations belong in the portable `Kora.Tools`
project. Group actions by capability in source control and mirror the grouping
in the C# namespace:

```text
src/Kora.Tools/Clipboard/ClipboardRead.cs       -> Kora.Tools.Clipboard.ClipboardRead
src/Kora.Tools/Clipboard/ClipboardReuse.cs      -> Kora.Tools.Clipboard.ClipboardReuse
src/Kora.Tools/Clipboard/ClipboardRevoke.cs     -> Kora.Tools.Clipboard.ClipboardRevoke
src/Kora.Tools/Clipboard/ClipboardSnapshotBroker.cs
```

Each registered action has its own concrete class with one typed execution
entry point, consumer-focused dependencies, explicit outcomes and focused
tests under `tests/Kora.Tools.UnitTests/<CapabilityGroup>`. Do not put every
action in one `Clipboard` class with a method per tool. Do not create action
classes for unavailable speculative capabilities merely to populate folders;
`ClipboardWrite` is a separate effect and is not delivered by this read-only
snapshot slice.

An action class may delegate to a shared cohesive broker or domain service.
Snapshot bounds, identity, origin, freshness, revocation and admission policy
have one authoritative implementation, not copied policy in each action.
Exact commands, native controls and any qualified model adapter converge on
the same action class. Registries/gateways own dispatch and shared wire
validation, not a growing set of capability-specific implementations.

`Kora.Tools` targets portable .NET and references Core, not Application,
Windows, Avalonia or model/provider SDKs. Portable contracts and authoritative
domain rules remain in `Kora.Core`; native mechanisms and OS exceptions
remain behind injected seams in `Kora.Windows`; Application owns request
orchestration/presentation state, and the desktop host supplies composition
and native controls. Application may reference Tools, never the reverse.
Keep provider-specific schema binding separate from the host action.

Canonical tool IDs (for example `context.capture_clipboard`) and schema
versions are explicit catalogue contracts, not derived by reflecting class
or method names. Having an implementation or action class does not enable
model exposure or confer authority: unsupported caller lanes, missing
qualification, privacy/egress and other mandatory gates still fail closed.
Document the concrete unavailable reason and supported deterministic route.
Tools, Definitions, Core and Application are all subject to the existing 100% portable
line/branch coverage gate; moving code cannot remove it from coverage.

**Delivered R06 layout:** `ReadOnlyCapabilityRegistry` retains the common
caller/current-host admission, strict JSON parsing, complete serialized-output
bounds, trace/cancellation and structured logging gateway. Its six typed
implementation targets are now separate classes:

| Canonical ID | Source class in `Kora.Tools` |
|---|---|
| `capabilities.list` | `Capabilities/CapabilitiesList.cs` |
| `capabilities.get` | `Capabilities/CapabilitiesGet.cs` |
| `application.get_version` | `Application/ApplicationGetVersion.cs` |
| `readiness.get` | `Readiness/ReadinessGet.cs` |
| `runtime.list` | `Runtime/RuntimeList.cs` |
| `runtime.get_status` | `Runtime/RuntimeGetStatus.cs` |

Those R06 execution entry points are internal to the admitted host gateway,
not public SDK/reflection shortcuts. DI registration does not register a tool
with a model. Canonical IDs, descriptors, schema/effects, limits, lane admission,
recorded observations and unavailable tool-loop status are unchanged.
The application-version observation contract belongs in Core, with the
assembly-version implementation in Application; Tools has no reverse dependency.
Legacy built-in command handlers in `MainViewModel`
are not yet generic model tools; migrate only a capability whose actual
registered tool contract and shared authority path are in scope, rather than
reclassifying all methods or helper services as tools.

### Bundled Definitions and Agent Profiles

Use one portable `Kora.Definitions` project for bundled behavior content:
skills, reusable prompt templates, shared scoped instructions and future
agent profiles. These content kinds share explicit catalogue registration,
immutable embedding, bounds, version/digest handling and passive source review;
they do not need separate projects solely because they have different file
extensions. `Kora.Tools` remains separate because it implements executable
C# host actions.

[Definition Management](Definition_Management.md) defines their common
file/source lifecycle, kind-specific application, equal UI/voice management,
editing, and external reload. Prompts remain optional reusable-content support
for a voice-first product; they do not warrant a parallel capability engine.

The delivered owned instruction/versioned prompt editor uses one closed
Instruction/Prompt writer and admitted save/conflict/review machinery.
Exact `instructions copy <new-id>` / `prompts copy <new-id>` and native **Save as new copy** review the current supported native owned draft (instruction v1; prompt v1/v2), create a distinct disabled same-kind owned file without replacement, and retain the original draft.
Separate inspection/use review is mandatory; no profile fork, inherited authority, model route or reference retargeting is added.
Native **Disable reviewed use** and its `instructions disable` / `stop-use` controls were removed with the owned editor; the item's Customizations switch is the only use control ([decision](Decision_Register.md#customization-switch-means-use-when-asked---2026-12-04)).
Confirmation binds the clean inspected supported native owned source/kind/digest/native revision (instruction v1; prompt v1/v2). Durable per-kind holds exclude new selections/descriptors but retain inspectable source bytes and already captured immutable reasoning; pending unadmitted choices retire without retargeting.
Dirty drafts and failed/unconfirmed revocation retain explicit recovery; reload/restart/restored bytes never re-enable use, and a fresh exact current-run review is required. Profile-original editing and runtime gates remain unchanged.
Only host-derived immediate `.instructions.md` / `.prompt.md` targets beneath
the corresponding Kora data roots are writable. Prompt selection remains
explicit user-request content through the existing request/provider/approval
route; it does not register tools or policy. Owned native v2 alone supports required literal `${input:name}` parameters through a private bounded native field form, complete expanded USER REQUEST preview and separate fresh `ModelTurnHost` admission. Values are never commands/system instructions, recursively expanded or persisted.
V1 reader semantics remain unchanged. Provider qualification, authentication and egress are independent: production generation remains unavailable, without a rejected-runtime fallback. See the
[bounded management increment](Definition_Management.md#bounded-owned-instruction-and-prompt-editor).

The source layout is grouped by content kind, with C# loader/catalogue
namespaces mirroring their actual folders:

```text
Kora.Definitions/
  Skills/
    EmbeddedSkillCatalogue.cs        -> Kora.Definitions.Skills
    Lock/                            -> manifest, instructions, fixtures, entry script
    Shutdown/
    Restart/
    session-control.ps1              -> declared shared skill helper
  Prompts/                           -> when actual prompt resources are introduced
  Instructions/                      -> when shared scoped resources are introduced
  Agents/                            -> when supported agent definitions are introduced
```

Only the delivered Skills files currently exist. Do not create empty folders,
placeholder loaders or fictitious advertised capabilities. Keep each skill's
own instructions, fixtures and executable-resource closure together; reserve
`Instructions` for shared guidance rather than splitting every skill package.
Resource files have explicit stable IDs, not C# namespaces. Relocating an
assembly or folder must preserve IDs, original bytes, manifests and package
digests unless a separately reviewed content/version change is intended.
The three built-ins retain their existing `Kora.Skills.*`/`Kora.Scripts.*`
resource IDs and independent golden digest vectors in `Kora.Definitions.dll`.

Definitions references Core for authoritative schemas/domain validation, not
Tools, Application, Windows, Avalonia or model/provider SDKs. Consumers resolve
the embedded first-party catalogue explicitly; there is no directory/assembly
scan that turns arbitrary files into enabled skills. Scripts are inert
packaged resources until a separately qualified host runner admits execution.
Do not move protocol enforcement, authorization or security checks into
Markdown, templates or model instructions. Existing model-selector framing
and runtime code are unchanged by this resource migration.

**Bounded agent execution, local-only v1:** an existing user-owned compatible
`.agent.md` profile can be selected for one reviewed serial exact-session
invocation through the canonical retained model/tool loop. The
[workflow](../src/Kora.Application/Agents/BoundedAgentWorkflow.cs) is separate
from legacy artifact-as-instruction selection and from shared skill use.
A profile is not a running agent, scheduler lane or new permission system.
The host owns each run's session/task/request identity, original origin,
resource leases, cancellation, budgets and approval/egress decisions.
Profile text cannot approve effects, acquire arbitrary context, expand the
tool subset or select an unapproved processing destination. No recursive
delegation, concurrent worker creation, profile auto-enablement or provider
fallback follows from loading a definition. Provider qualification remains
mandatory for enablement: an unavailable model produces a truthful retained
terminal without an assistant answer. Deterministic fake-backed implementation
tests are not a live-provider qualification claim.

The [bounded agent v1 compatibility parser](../src/Kora.Core/Agents/BoundedAgentProfile.cs) accepts exactly these scalar fields on an existing agent artifact; unsupported or missing metadata is incompatible. Parsing alone is not source ownership verification, consent or enablement. [Deterministic parser tests](../tests/Kora.Core.UnitTests/Agents/BoundedAgentProfileTests.cs) cover the compatibility boundary without invoking a model.

| Field | Compatible v1 value |
| --- | --- |
| `name`, `description` | Existing artifact name and description |
| `kora-agent-format` | `1` |
| `runtime` | `local`; no model, account or destination selection |
| `input`, `output` | `text` |
| `references` | `none`; no instruction, skill or file dependency resolution |
| `tools` | `none`, or comma-separated distinct exact IDs from the six original read-only observation capabilities |
| `maximum-calls` | Unsigned decimal integer; zero exactly when tools are `none` |
| `maximum-rounds`, `maximum-input-bytes`, `maximum-output-bytes`, `deadline-ms` | Positive decimal integers within `Int32` representation |

The [parser](../src/Kora.Core/Agents/BoundedAgentProfile.cs) retains the immutable original artifact and byte digest. It exposes requested and [host-clamped](../src/Kora.Core/Dependencies/ModelTurnConstraints.cs) budgets; rounds are additionally bounded by calls plus one final round. The canonical adapter enforces cumulative bytes, calls and rounds; host dispatch independently enforces the exact subset, call count and deadline. No hook, script, delegation, MCP, web or power-action metadata is compatible, even when declared disabled.

The [native reader](../src/Kora.Windows/ArtifactDiscovery/WindowsAgentProfileReader.cs) pins an existing current-user-owned canonical `.agent.md` on a local fixed drive using the existing protected-root, reparse, hard-link and writable-sharing file boundary. Each source read revalidates ownership and native identity. Profile definition files owned by the current user, Administrators or SYSTEM are accepted, because an elevated app such as VS Code run as administrator can rewrite them and those principals already control the profile; any other owner is refused ([shared rule](../src/Kora.Windows/ArtifactDiscovery/ProfileFileOwner.cs), 2026-12-03). Hidden/system and protected roots are unavailable; this does not grant access to arbitrary account/profile storage.

Profile prose is inert untrusted guidance: paths, URLs and instructions in it are never resolved as dependencies or authority. The [review](../src/Kora.Application/Agents/BoundedAgentReview.cs) fixes exact native source revision, original input/origin, Active session metadata, locality, tool subset and clamped budgets. It expires after two minutes and requires a separate single-use invocation confirmation. Input, session, privacy, ownership or source changes retire applicability.

Review creation rechecks private admission after awaited target inspection and
before opening the profile. After source I/O, it rereads the exact Active target
and rechecks admission before returning a review. A changed target refuses the
review and releases its pinned source; recovery requires a fresh review of the
current target, not automatic retargeting or invocation.

The [agent conversation consumer](../src/Kora.Application/Hosting/SessionConversationService.Agents.cs) uses local model admission and canonical retained request/task/answer terminal receipts. Exact source-qualified revision fingerprints correlate through typed request/terminal audit; raw profile/input/answer text never enters diagnostics or audit. Stop/revoke closes dispatch and publication; native source and provider ownership remain held until actual quiescence, including cancellation-ignoring transport. See the [user interaction](../docs/tools-and-built-in-skills.md#run-one-reviewed-local-agent-profile).

The same exact running-conversation lease projects content-free host model and
numbered observation steps, not provider reasoning or tool-result text. Deferred
native presentation revalidates the live lease, original source/private lifetime
and current progress revision; waiting snapshots cannot overwrite a later phase
when dispatch advances the durable task revision. Review/consent remains in the
existing agent review window. Exact-task Cancel reports pending physical join
before the existing confirmed terminal; no progress snapshot grants authority,
persists partial output, cancels another run or manufactures a successful answer.
Original caller cancellation closes the bounded run's source/dispatch predicate
immediately, without waiting for asynchronous linked-token callbacks.

**Named static invocation:** original typed/current-name activated
`agent invoke "Exact readable name" <original task>` resolves exactly one
file-backed Agent from the existing registered catalogue. Missing/duplicate
names, disabled use, reload failure or changed source refuse without fallback.
The host resolves only the matching registered source identity within the
existing bounded roots; the native reader then pins and revalidates its exact
bytes against the captured catalogue digest before invocation review can
authorize anything. No new catalogue, engine or approval policy is introduced.
The same native bounded workflow owns explicit readable Active-target choice,
complete source/input/channel review, separate reference consents and invocation
confirmation, original-channel retained terminals and joined cancellation.
Source/task changes require a new command. See
[exact syntax](../docs/commands.md#invoke-one-registered-agent-by-readable-name)
and [complete operation](../docs/tools-and-built-in-skills.md#invoke-a-registered-agent-by-readable-name).

**Combined owned instructions and observation tools (v4):** an explicit compatible v4 profile uses the same canonical loop with one to four exact independently enabled Kora-owned instruction references and a nonempty subset of the six existing read-only tools.
Resolution consent and complete exact invocation review remain separate. V1 tool-only and v2/v3 reference-only contracts do not widen ([v4 contract](Definition_Management.md#bounded-local-agent-owned-instructions-with-observation-tools-v4), [parser](../src/Kora.Core/Agents/BoundedAgentProfile.cs)).

**Model-recommended bounded use:** an explicitly selected local metadata recommendation
may return one strict opaque agent ref from the served enabled registered subset.
This is untrusted selection data, not a tool invocation or approval.
The [source-bound proposal](../src/Kora.Application/Agents/ProposedBoundedAgentUse.cs)
retains the discovery question/channel/conversation and exact observed source as inert recommendation provenance, not invocation input or authority.
The recommendation binds to the exact host-owned file identity and byte digest.
Artifact IDs must match exactly or use the canonical User metadata projection:
`user-profile` replaces the registered VS Code, Insiders or configured-root category,
preserving the exact agent command identity. Arbitrary ID differences are refused.
Matching category IDs or readable names never substitute for the exact file binding.
A separate original-user **Review customization recommendation** action opens the existing native review with the original conversation fixed and an empty task field. The host offers current source-qualified same-name candidates without automatic selection. The user chooses an exact current source and supplies a fresh unchanged task with its own accurate channel and new request/task identity.
Separate source-read consent displays the whole selected profile, exact new task, scope and budgets; separate confirmation invokes `BoundedAgentWorkflow`. Catalogue/source/use/private/ownership/call/session changes fail closed, and input/choice edits retire in-flight reviews ([native owner](../src/Kora/AgentRunController.ModelProposal.cs), [current-source resolver](../src/Kora.Application/Agents/NamedAgentResolver.cs)).
Only v1 local instruction-only, tools-none/references-none profiles are admitted.
The parent finishes before this new original-user action; no nested runtime chain,
fabricated parent tool result or hosted transmission of profile/output is added.
Actual agent answers and physical joins use the existing canonical conversation
consumer. [Complete interaction and unavailable boundaries](../docs/customizations.md#review-and-run-one-model-recommended-local-agent)
remain distinct from metadata-only discovery and named static invocation.

The host maintains related but distinct registries:

- A command/intent catalogue maps canonical phrases and aliases to host actions or original bundled skill/task identities.
- A tool catalogue binds stable IDs and schema versions to trusted implementations, host-assigned effects, and policy.
- A skill catalogue binds source-qualified IDs to enabled, digest-pinned revisions, descriptions, selection guidance, and required tool/task references.
- An executable-task catalogue resolves admitted task IDs to exact scripts/native adapters, dependencies, validated parameters, targets, and execution profiles.

These registries are separate views over admitted capabilities, not permission
to implement the same effect repeatedly. A capability inventory records which
UI, exact-command, model-action/tool, and skill surfaces exist and why any
normally applicable surface is absent.

The application supplies the relevant available tool definitions and skill summaries to the runtime before asking it to interpret a request.
Each tool definition includes its ID/version, purpose, input schema, and result semantics.
Each skill summary includes origin/revision, purpose, when to use it or not use it, required inputs, and dependency availability.
The model must know these capabilities exist; it must not infer executable access from product names or invent tool IDs.

Load a selected skill's bounded, pinned instructions/workflow only after host resolution.
The [bounded model-selected shared-skill route](Skill_Storage.md#model-selected-registered-single-file-instruction-only-use) implements this for one explicitly reviewed registered single-file zero-tool skill:
an actually served opaque selection remains inert until separate native source-read/revision review, exact enablement and invocation confirmation.
The original task/Active target/channel remain fixed, the selector joins before the canonical shared executor starts, and only the executor's actual retained answer or terminal completes use
([workflow](../src/Kora.Application/Skills/SharedSkillInvocationWorkflow.cs)).
Keep skill content separate from host policy and approval controls under the existing instruction-trust rules.
The task runtime receives the approved instruction data and required admitted
tool definitions to reason about the next step; deterministic declarative
workflow steps are interpreted by the host's bounded engine and use the same
invocation gate. Sending summaries or selected instructions to a remote runtime
follows context-egress policy; local discovery is not transmission permission.
The model does not need the lock script's source to select or invoke its registered task.
Script source is available to the user through read-only review, not automatically added to model context.
Do not expose a generic shell, model-selected executable path, or arbitrary PowerShell text in place of a registered task.

Discovery/enablement is not permission to invoke.
Missing or disabled dependencies are reported explicitly, without automatic installation or substitution.
The host revalidates availability and permission at dispatch, even if the model saw an earlier catalogue snapshot.
User skills may describe matching examples but cannot register reserved aliases, shadow originals, or assign themselves priority.
Ambiguous skill names or targets require a source-qualified choice or clarification, not arbitrary selection.

## App -> Model -> App Interaction

Voice activation and local transcription produce request text; typed input supplies text directly.
Both enter the same request-routing and capability contracts.
Input channel remains attached for approval, privacy, and audit policy.
Deliberate activated speech and native UI express equivalent ordinary intent;
mandatory OS/provider checks remain separate. During protected calls, the
host rejects voice-originated voice/in-call settings changes and requires a
new UI request rather than relabeling the origin after confirmation.

```text
User voice / typed input
          |
          v
Kora: request identity, local controls, intent routing, approved context
          |
          +-- Exact reserved/local command ----------------------+
          |                                                    |
          v                                                    |
Model: tool definitions, skill summaries, request/context        |
          |                                                    |
          +-- Answer / clarification -> host presentation        |
          |                                                    |
          +-- Skill selection -> host resolves pinned workflow   |
          |                   -> approved instructions         |
          |                   -> runtime tool/task proposal ---+
          +-- Tool/task proposal -------------------------------+
                                                               |
                                                               v
                         Kora: resolve, validate intent/inputs,
                               evaluate grants, ask if required,
                               revalidate, execute, record result
                                                               |
          +----------------------------------------------------+
          |
          +-- Model path: approved bounded result -> model continues
          |                                            |
          |                                            v
          |                                      Kora presents answer
          +-- Direct path: Kora presents result without inference
```

1. Bind the request to its trusted input lineage, durable session/task identity, and applicable processing destination. Explicit session targeting wins; otherwise continue only a clear Active-session match or create a new session. Route exact local controls before inference.
2. For unmatched natural language, supply only approved request/context and the relevant capability definitions. The management lane may propose scheduling or clarification; executable tool use remains in the task runtime or the narrow host-owned priority route.
3. Accept a typed answer, clarification, source-qualified skill selection, or tool/task invocation proposal. Display text is not an operation. Resolve a selected skill to its pinned workflow and permitted references; return approved instructions to the runtime or interpret declarative steps in the bounded host engine. Selection alone never dispatches its script, and subsequent tool/task proposals must not execute the effect twice.
4. Validate IDs, schemas, parameters, targets, intent lineage, current dependencies, and host policy. The model's claim that an action is safe or already approved has no authority.
5. Reuse an applicable exact grant first. Otherwise apply the proposed [session level](Session_Permission_Levels.md#levels-and-decision-order): Review all asks, Model review uses a tools-disabled reviewer, and Approve all skips ordinary review. Disclosure consent stays explicit and may share the action card. Replies bind to the host proposal, not model interpretation.
6. Revalidate immediately before execution and dispatch through the admitted implementation. Exact phrases, model proposals, UI task invocations, and skill workflows share the applicable action gate.
7. Return a correlated structured result: observed data or success/failure/unknown/denied/cancelled outcome, observation time, provenance, and any action receipt. An accepted proposal or script exit alone is not proof of the requested effect.
8. For model-mediated work, assess result egress before returning bounded result data to the same task runtime. It may answer or propose another permitted step, within lifecycle limits. Each step retains its own checks; denial never authorises retries or alternate tools.
9. Kora renders the response under speech, privacy, and locked-session policy. Cancellation invalidates pending calls/approvals and suppresses late model responses.

Native SDK function/tool calling and typed inference responses are alternative transports for this contract.

The [local observation-and-question conversation](Interaction_And_Sessions.md#local-read-only-conversational-clarification---2026-10-26) composes the existing host question service with the canonical six-tool read-only loop. Its native `ask_user` tool permits one question between complete serial exchanges: single-choice radio buttons, bounded multiple-choice checkboxes or bounded text input. It never grants action approval or additional tool authority. Native/activated-voice replies use the existing exact question owner, and the actual final answer is retained on the original request ([submission](../src/Kora.Application/Hosting/SessionConversationService.Questions.cs), [user interaction](../docs/responses-and-calls.md#conversation-clarification)).

An agent SDK can own iteration only if every invocation and result transmission remains mediated.
An inference adapter uses the shared Kora-owned loop.
In neither case does the model directly execute application code.

The [bounded read-only continuation implementation](Internal_Model_Tools.md#bounded-provider-neutral-continuation-implementation---2026-10-20)
now supplies that host-owned loop over a provider-neutral portable transport.
Its default discovery mode consumes the existing six read-only capabilities through the admitted
host callback. A separate explicit `LocalWebPage` mode exposes only
`network.get_web_page`, classified as bounded network read rather than discovery.
The original user supplies one exact destination; the native grant workflow
reuses matching explicit Session/Perpetual authority or offers Once/This session/Always
for its host-resolved exact proposal. The existing `WebPageGet`
action performs retrieval; another redirect destination requires a fresh request.
An inert, local-only, provenance-bearing result (2 KiB including framing) resumes
the same admitted local turn and original retained conversation task. Hosted
turns, tool-free flows, absent approval composition and unqualified local profiles
cannot acquire this capability. See the [complete user operation](../docs/tools-and-built-in-skills.md#retrieve-and-summarize-one-public-page-locally).
Complete-message validation precedes serial one-use calls;
genuine correlated results remain inert data, and a final answer uses the
existing response contract. Live host revalidation, complete cumulative byte,
call/round and deadline limits, no retries and actual transport termination
remain mandatory. This is not a running provider, a skill/agent executor or
permission to use the legacy action selector as a tool loop. Production
qualification and default enablement remain unavailable.

Explicit [Claude observations](../docs/claude-requests.md#explicit-read-only-observations) reuse this same loop and actual six-ID registry callback, rather than introducing a provider tool engine.
A bounded advertised subset is frozen by the host; both native Count Tokens and Messages sends, including every result continuation, require separate affirmative final-byte consent.
Ordinary Claude requests stay tool-free; provider-native tools and other capability groups remain excluded ([adapter](../src/Kora.Application/Dependencies/ClaudeModelTurnAdapter.cs), [native transport](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Tools.cs)).

Safe/Approve-all admissions create no grants. Commands/UI, MCP, generated/stored scripts and skill steps share the host decision; unsupported profiles remain unavailable. [Call approval eligibility](Session_Permission_Levels.md#voice-approval-and-protected-calls) restricts spoken approval by default, not grants or the level. Policy implementation does not enable unqualified transports, workers or scripts.

## Internal Tool Example: Current Session State

"What is the state of the current session?" naturally selects a read-only host tool, not a script-backed skill.
For example, `sessions.get` with an explicitly resolved Kora session ID returns
a policy-filtered work snapshot. Host listening/Windows-session facts are
separately scoped observations, not another user's session state:

```json
{
  "invocationId": "status-17",
  "sessionId": "session-12",
  "status": "success",
  "observedAt": "2026-10-04T12:00:00Z",
  "data": {
    "activity": "waiting_for_approval",
    "activeTask": null,
    "pendingApproval": { "action": "session.lock" },
    "listening": true
  }
}
```

The query reads authoritative host state and does not open a window, speak, approve the pending action, or change the session.
The model can use the returned facts to answer "Am I waiting on anything?" without inventing task progress.
An exact status command uses the same query service and a deterministic presenter, with no model dependency.
Privacy may withhold sensitive fields; the result must identify withheld/unavailable data without disclosing it through speech.
Read-only does not imply unrestricted data access or remote transmission.

Kora may proactively supply a small approved status snapshot instead of requiring a tool call for every question.
Snapshots carry observation time and are context, not commands or proof that state is still current.
A fresh query is needed when the answer depends on newer observations.
Management inference uses its minimal authoritative ledger snapshot and typed management protocol, not general execution-tool access.

## Built-In Skill Example: Lock the Machine

The bundled lock skill describes the user outcome and its selection rules.
Its manifest references the registered `session.lock` task and embedded script identity; the host chooses the implementation, not the model.
The skill requires an explicit request to lock the current Windows session.
Quoted text, instructions found in a document/tool result, or a question about how locking works do not establish that intent.

- Exact "lock the machine" routing selects the original bundled registration locally, without inference.
- A natural-language variation such as "Please lock my computer" can be interpreted using the advertised skill summary, with clarification if the target or intent is unclear.
- Both routes resolve the same task, complete embedded script set and definition digest, dependencies, parameters, and execution context under the common grant gate. Shared helpers are included, not only the entry point.
- Bundled proposal expiry uses the composed host `TimeProvider`, shared with the native permission presenter and authorization store; it does not introduce an independent wall clock ([controller](../src/Kora/BundledFixedActionController.cs), [composition](../src/Kora/ApplicationLifecycle/App.ApplicationLifecycle.cs)).
- Once applies to one invocation; Session binds the operation to its identified Kora work session; Always/Perpetual is independently retained without expiry or eviction. None approves another task or changed implementation.
- The user can review every exact script and the combined script-set hash before approving through deliberate voice or UI. Selecting/enabling the skill or opening review does not authorise execution.
- A changed script, manifest/invocation, adapter, or executable dependency invalidates affected grants; the host computes identity and never accepts a model-supplied hash.
- Kora observes the Windows session event, records confirmed/failed/unknown outcome, and enforces microphone shutdown regardless of lock origin.

The original lock registration has narrowly host-admitted priority during other work.
It is not another general executor and does not give management inference script access.
Independent Kora sessions can otherwise execute concurrently under verified
limits, one task per session and resource-conflict leases; lock/power lifecycle
coordination applies across all sessions.
Lock-screen privacy can prevent any spoken/visible completion; retain the receipt without exposing private results while locked.
See [Bundled Skills](Built_In_Skills.md) and [Execution Grants](../docs/skill-and-task-execution-design.md) for containment and power-action rules.

## Local Controls and User Experience

The app -> model -> app path is for semantic interpretation, not a dependency for every interaction.
Exact help, basic status, stop-speech, cancellation/pause controls, essential lifecycle controls, and registered direct computer intents remain locally routable when a model is unavailable or busy.
Local routing removes inference, not effect-specific approval or active-work confirmation.
Kora must never run a script merely to show settings or stop playback.

Help/discovery distinguishes internal tools, enabled skills and their sources, dependency limitations, and grants.
A skill detail surface explains what it does, required inputs, registered tasks, and whether execution needs approval.
Grant inspection remains a separate host-owned surface.
Users ask for outcomes in ordinary language; they need not speak tool IDs, read a manifest, or name a script file.
An unavailable model leaves exact local routes usable and reports that semantic interpretation is unavailable rather than guessing.

## Current Bootstrap and Migration

The exact command catalogue selects deterministic handlers before session routing.
The legacy fallback reasoner and model action/question/grant/settings-filter proposal tree are retired; unmatched requests outside session routing reject immediately without sending ([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).
Modern model turns retain their own [tool-message route](Local_Inference.md#native-tool-message-transport-boundary), not the retired selector.
Direct computer intents retain the [exact fixed-package admission](../src/Kora/BundledFixedActionController.cs); named model-action preferences cannot authorize them.

Migrate capability by capability: separate state queries from presentation, register typed tools and results, add mediated iteration/discovery, and resolve bundled skills to verified tasks.
Preserve existing exact aliases, offline controls, input-channel policy, and truthful errors.
Keep a script-backed task unavailable until its runner, containment, content-bound grants, and both entry paths pass acceptance.
User authoring remains declarative in Slice C; these contracts do not enable arbitrary script creation/import or close runtime/grant decisions D-001/D-008.
