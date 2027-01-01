# Internal Kora Tools Available to Models

Status: current bootstrap inventory plus proposed versioned tool catalogue. Proposed names below are design contracts, not implemented SDK APIs.

Related: [Architecture](Architecture.md), [Interaction and Sessions](Interaction_And_Sessions.md), [Security](Security_Data_Flows.md), [Configuration](User_Configuration.md), [Extensibility](Extensibility.md), [Execution Design](../docs/skill-and-task-execution-design.md).

This is the canonical inventory of Kora-owned model-facing operations.
Internal means implemented/mediated by Kora, not every method or UI command in the application.
External MCP tools, provider-native tools, and skill-defined workflows are separately admitted capabilities, not automatically internal tools.
Being listed here does not enable a capability before its delivery, adapter, containment, and authorization gates pass.

### Private built-in MCP server and shared capability controls

Kora is a reserved built-in MCP server, `builtin.kora`, alongside source-qualified external server identities in the [capability inventory](../src/Kora.Application/Configuration/McpServerConfigurationService.cs). The raw external configuration loader remains separate from the composed inventory; the built-in server is not a synthetic file, delegated account or HTTPS endpoint.

The [private server](../src/Kora.Application/Mcp/KoraMcpServer.cs) projects the original six observations through bounded in-process MCP initialization, discovery and invocation. Reviewed settings, customization, session and webpage operations use its host-bound dispatch only inside their separately admitted modes. Conversational `ask_user` retains its dedicated question route. No
external listener, automatic connection, wider source reader or new tool effect is introduced.

The [shared controls](../src/Kora.Application/Configuration/McpCapabilityPreferences.cs) consume the common
[category/item selection](../src/Kora.Core/Mcp/McpCapabilitySelection.cs) and version-four artifact-directory preferences.
There is no second built-in item store. Audited shared configuration writes persist server inclusion and category/item changes.
The historical artifact-use veto remains an additional source-use boundary, never another item-selection authority.

The [metadata backend](../src/Kora.Application/Configuration/McpServerConfigurationService.cs) composes the built-in Kora server
and projects its tools as the common `McpCapability` records without preference, source or transport acquisition. The capability-manager
owner integrates those records into its single list/filter UI; this implementation adds no competing list/filter controls.
Common configuration actions never connect, discover, invoke or create effect authority.

The reserved `builtin.kora` identity is accepted only as a known host-owned server identity. External identities remain derived hashes;
item-selection keys remain strictly SHA-256 values, not symbolic server IDs. Built-in initially enabled behaviour is preserved until
explicit shared preferences exist; the first item/category write preserves the parent, and an explicit parent change persists its
inclusion and category revisions atomically ([validation](../src/Kora.Core/Mcp/McpCapabilitySelection.cs),
[writer](../src/Kora.Application/Configuration/ArtifactDirectoryConfigurationService.cs)).

Actual external parent inclusion changes use the same revisioned atomic path, so an off/on cycle cannot restore a pending
approval's old fingerprint. Existing same-state external updates remain no-ops and parent changes preserve child selections
([regression](../tests/Kora.Application.UnitTests/Configuration/ArtifactDirectoryConfigurationServiceTests.cs)).

The reserved server has its own fixed slot without reducing the existing 128-external-server capacity. Only that known identity
receives the additional inclusion/category allowance; external limits, item overrides and whole preference-byte bounds remain
unchanged ([inclusion bound](../src/Kora.Core/Configuration/ArtifactDirectorySettings.cs),
[category bound](../src/Kora.Core/Mcp/McpCapabilitySelection.cs)).

Supported ordinary/reviewed context builders remove disabled tools before provider disclosure. Version-two [turn constraints](../src/Kora.Core/Dependencies/ModelTurnConstraints.cs) permit an explicitly empty or reduced catalogue within the same mode, preserving question capacity and existing byte/call/deadline limits. Version-one constraints retain their original validation. Scoped
webpage and hosted clarification requests fail before disclosure when their required tool is disabled; external MCP retains exact reviewed selection.

Provider adapters and the private server share [Core input schemas](../src/Kora.Core/Tools/CapabilityInputSchema.cs).
The [Copilot wrapper](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.cs) constructs functions from the admitted context rather
than reintroducing all six observations. Host dispatch rechecks enablement; a captured shared-policy fingerprint/revision fences
built-in-catalogue continuation and final publication across disable/re-enable. Unrelated tool-free and external-only turns keep
their existing checks. Native source/UI controls remain recovery paths, not model authority.

These are deterministic implementation contracts, not production model or external-account qualification. The [user guide](../docs/mcp-transport.md#built-in-kora-capabilities) owns the interaction.

### Delivered bounded read-only host foundation

The [authoritative production catalogue](../src/Kora.Core/Tools/ReadOnlyCapabilityCatalog.cs)
and [direct registry handlers](../src/Kora.Application/Tools/ReadOnlyCapabilityRegistry.cs)
compose exactly `capabilities.list`, `capabilities.get`, `application.get_version`,
`readiness.get`, `runtime.list`, and `runtime.get_status`. These canonical IDs
are host contracts with the private MCP projection above, not a public SDK or external MCP endpoint. Exact local native
commands are documented in [Commands](../docs/commands-records-and-devices.md#read-only-host-discovery).
The descriptor schema is version 1: None/Page/Id typed inputs, corresponding
typed result shapes, ReadOnlyObservation effects, handler availability,
Native/Management/Execution lane classification, 1,024-byte input / six-record /
4,096-byte complete serialized UTF-8 result limits. Pages have total count and
explicit next offset; invalid fields/duplicates/IDs/ranges are denied.

Management receives only these minimal read-only descriptors, never the current
action enum, executable-task catalogue, source instructions, or new authority.
Lane selection is host-owned, not an input field. Callers are registry-instance
and live host-request bound; foreign, completed, disposed or unavailable host
contexts fail closed. Only the Native route is presently enabled; qualified
provider composition and egress remain unavailable. The bounded continuation
engine and native Ollama tool transport below are implementations, not runtime
qualification or permission to enable model tool/result execution.
Raw dependency names/details are not serialized. Readiness and `local.inference`
runtime observations reuse the existing bootstrap/setup records, with timestamps
and explicit NotObserved/Unavailable reasons; queries do not reprobe or generate.
Version uses the existing running-version provider, which does not observe
deployment mode. Runtime health is not permission or R02 qualification;
ToolLoopQualified remains false. No settings/evidence/session/side-effect entries
are added, and existing exact lock/power behavior is unchanged.

### Provider settings observations, proposals and explicit refresh

The approved outcome is shared voice/native/model control of AI settings. The concrete
interaction is inspect service availability, list/select a current exact model and
its dependent options, explicitly refresh, then review and separately confirm a
proposed app-default change. This is host-owned because account/qualification
catalogues, preference validation, original-user approval and audited persistence
must share authority; definitions or external tools cannot own those boundaries.

[ProviderSettingsTools](../src/Kora.Core/Tools/ProviderSettingsTools.cs) adds five
local-model callbacks in the explicit host-selected `ProviderSettings` mode:
`providers.get_settings`, `providers.list_models`, `providers.get_model`,
`providers.refresh`, and `providers.propose_settings`. The original six-ID
registry, management lane, constrained/hosted observation selection and retained
observation format remain unchanged. Other tool modes and hosted callers cannot
dispatch provider callbacks. Original ordinary six-tool framing is unchanged.
An original Session request beginning `ask about AI service settings: ` selects
this local-only mode and its bounded provider policy; missing local readiness
remains unavailable, never a hosted/default-service fallback. This is not
provider enablement or broader settings-reader access.

The five callbacks, and the two [session model tools](#session-model-tools---2026-12-04), also appear in the existing built-in Kora capability controls,
with shared input schemas. Disabling one removes only that callback from future
provider-settings contexts; remaining callbacks retain their exact host validation.
Disable/re-enable during a turn invalidates the captured capability revision and
cannot publish a late result or turn an inert proposal into a saved preference.

Portable [actions](../src/Kora.Tools/Providers) consume typed snapshots and shared
provider rules. The [profile owner](../src/Kora.Application/Configuration/ProviderProfileConfigurationService.cs)
validates original live private input, unchanged preferences, cancellation and
host continuation before disclosing results or publishing an inert proposal.
Output contains opaque account binding and advertised model metadata, never
credentials, login identity or source/user content. Strict 1,024-byte input,
six-record pages and 4,096-byte complete results reject unknown/duplicate fields,
partial tuples, cross-service binding and oversized output without repair.

Proposals cannot write preferences. One volatile five-minute suggestion is
displayed with its exact proposed service/tuple. A fresh original native/activated
review checks the unchanged saved base and exact account/catalogue/options;
separate host-issued confirmation uses the existing audited atomic writer.
Cancellation/expiry/changed state writes nothing. Other service tuples and
session overrides remain unchanged.

[Explicit refresh](../src/Kora.Core/Providers/IProviderCapabilityRefresh.cs) is
separate from cached observation. It never silently alters a saved choice.
Native Settings targets its selected service; `refresh settings.providers.profile`
targets the desired service. Ollama revalidates independent runtime qualification.
Copilot and Claude re-query their bounded Models APIs only with their saved
native sign-in. Unavailable, rejected or expired auth requires native sign-in. No ambient credentials, sign-in, inference, model acquisition,
runtime enablement, automatic retry or fallback is added. Every refreshed hosted
snapshot has fresh revision binding; saved tuples are retained but must be
explicitly selected again when that binding changes.

[Commands and recovery](../docs/commands.md#inspect-or-change-app-provider-profiles)
define the exact UI/voice/tool interaction. Deterministic fake-provider tests
prove operation completion and forbidden effects; shipped unavailable deployment
approval sources remain closed, not qualified by these tests.

### Session model tools - 2026-12-04

Status: delivered (MS5) in the explicit local `ProviderSettings` mode; ordinary
conversation exposure remains unavailable (see **Exposure**). Part of the
[model selection increment](Model_Providers_Memory_And_Knowledge.md#per-provider-model-selection-increment---2026-12-04).
The five app-level provider tools only read catalogues and propose app
defaults. Natural-language selection for a chat uses two session-scoped tools
in the same `builtin.kora` catalogue
([descriptors and strict input](../src/Kora.Core/Tools/ProviderSettingsTools.cs),
[actions](../src/Kora.Tools/Providers/ProviderSessionGet.cs),
[host owner](../src/Kora.Application/Configuration/SessionProviderProfileConfigurationService.ModelTools.cs)):

| Tool ID | Input | Result | Effect |
|---|---|---|---|
| `providers.session.get` | `{}` | The turn's own session: saved sparse fields, effective tuple labels and exact IDs, inherited flags, effective service's app tuple, typed availability reason | Read-only observation |
| `providers.session.propose` | `{service}`, `{service,model,reasoning?,context?,account,binding}` or `{reset:true}` | Inert proposal ID with the complete resulting sparse policy, effective tuple and labels, availability and expiry | Inert proposal |

- **Own session only.** Both tools address the host request's session that owns
  the turn. There is no session-ID input; any extra field, including a session
  field, rejects the whole input. Only original local UI or activated-voice
  requests without an invocation identity are admitted.
- **Confirmation.** A proposal is a volatile host-held suggestion, not a review.
  The original user says or types `review model suggestion` for the chat in
  front; under fresh inspection the host re-plans the suggestion with the
  composer/spoken [pick rules](../src/Kora.Application/Configuration/SessionProviderProfileConfigurationService.NativePick.cs)
  and, only if the chat's saved policy, app defaults and catalogue still produce
  the identical sparse policy, issues the same readback as the spoken route.
  A separate same-channel `confirm model change` then uses the existing audited
  session writer ([workflow](../src/Kora.Application/Configuration/ModelChangeWorkflow.cs)).
  The model has no confirmation tool, its answer text is never a command, and
  direct apply remains native-composer-only. A suggestion expires after five
  minutes (or earlier with its catalogue), one may be outstanding per session
  (a newer proposal replaces it), review consumes it, and a failed or cancelled
  continuation withdraws only its own suggestion.
- **Timing.** A confirmed change affects later turns, never the proposing turn.
- **Bounds.** Exact IDs from current observations only, no unknown fields,
  1,024-byte input and 4,096-byte output, as for the delivered provider tools.
  Oversized results fail with `provider-settings-output-limit-exceeded`, never
  truncated. A model proposal reproduces the exact service, model, named
  options, account and `binding`; omitted options follow the pick rules
  (retained when advertised, the single advertised value, otherwise refused as
  `session-model-option-choice-required`). `binding` is the catalogue revision
  the model observed and fences the proposal itself; the suggestion is planned
  with the [per-model binding](Model_Providers_Memory_And_Knowledge.md#per-model-binding),
  so an unrelated catalogue revision before review keeps it reviewable while a
  changed chosen model, option or account makes it out of date. Unavailable choices are
  refused with typed `session-model-<reason>` outcomes and record nothing.
- **Exposure.** The two tools join the shared built-in capability controls and
  the explicit `ask about AI service settings: ` local mode with the five app
  tools. No runtime's admitted tool phase (for example the
  [D10 Copilot phases](Decision_Register.md#governed-copilot-conversation-tools---2026-12-03-d10))
  includes provider observations and proposals yet, so ordinary conversation,
  read-only, hosted and other modes do not advertise or dispatch any provider
  tool. Deterministic phrases and the native picker remain the complete routes
  until a runtime's phase is admitted.
- **Native notice.** A waiting suggestion is named in the composer model chip's
  description, the picker status and the "Which model is this chat using?"
  answer; none of them applies it.
- **Injection.** Retrieved or tool content that induces a proposal still needs
  original-user review and confirmation of the exact readback, so no content can
  switch a chat's model.

Lanes: E for both. No management-lane caller is admitted; the permitted M
routing-status use of `providers.session.get` remains unimplemented.

### Reviewed Active-session discovery - 2026-10-26

The separate [session discovery catalogue](../src/Kora.Core/Tools/SessionDiscoveryTool.cs)
contains only `sessions.list` in an explicit `SessionDiscovery` tool mode.
It does not add a seventh tool to ordinary read-only turns, admit a management
lane, or widen tool-free requests. The [host operation](../src/Kora.Application/Dependencies/ModelTurnHost.SessionDiscovery.cs)
admits the original local UI/activated-voice task before reading metadata through
`SessionWorkspaceService`, presents the complete exact source page for explicit
user confirmation, and runs the real admitted callback only after confirmation.
The model receives at most six Active-session IDs and optional names as
lower-trust observations, with offset/count pagination inside that review.
Source continuation stays host-only and requires a separate review.

The [guide](../docs/model-session-discovery.md) defines exact fields, complete
1,024-byte input / 4,096-byte result bounds, mutable-source freshness and
cancellation. Host lifecycle/private control and exact metadata are revalidated
before callbacks and every continuation. No transcript/history, summary,
navigation, relatedness selection, grant transfer or hosted disclosure is
introduced. Native review is a required host adapter, not a model decision.
Production provider/tool-loop qualification remains unavailable; deterministic
real-host/fake-transport evidence does not enable a runtime.

### Reviewed customization metadata discovery - 2026-10-26

The separate [customization catalogue](../src/Kora.Core/Tools/CustomizationDiscoveryTools.cs) advertises only `customizations.list` and `customizations.get` in `CustomizationDiscovery` mode. The user chooses one to six supported skill, agent and instruction sources, reviews the exact immutable metadata projection, and confirms one local retained recommendation. This is neither the six legacy host descriptors nor activation/invocation.

The [complete interaction guide](../docs/customizations.md#discover-which-selected-customizations-may-help) defines source/entry choice, original typed/activated routes, private native review, exact fields, currentness, byte bounds, honest coverage and unavailable behavior. The [canonical conversation route](../src/Kora.Application/Hosting/SessionConversationService.CustomizationDiscovery.cs) retains the genuine answer or terminal without changing ordinary/read-only/session-discovery paths.

Callbacks expose only frozen reviewed metadata through opaque snapshot refs, with exact selected-source revalidation. No source body, raw identity, path, native handle, MCP/account/configuration, prompt expansion, automatic instruction loading, invocation, grant or hosted disclosure is introduced ([snapshot lifecycle](../src/Kora.Application/Tools/CustomizationDiscoverySnapshot.cs), [primary-only reader](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.Metadata.cs)). Deterministic native/host/fake-model tests do not qualify or enable a real provider.

An optional [one-agent recommendation](../docs/customizations.md#review-and-run-one-model-recommended-local-agent)
uses the same metadata-only callbacks and a strict final `{"agentRef":"<returned opaque ref>"}`
proposal, never an executable model tool. The host labels it as a recommendation
and binds it to the exact discovery question/conversation/source as provenance, never task or source-use authority. The original user deliberately opens native review, chooses a current source-qualified candidate (same names remain explicit choices), and supplies a NEW original task under its actual channel. Separate source-read consent, complete review and confirmation may invoke the existing local tools-none agent
workflow; discovery itself still invokes nothing. No new descriptor, parent
continuation, hosted disclosure or runtime qualification is implied.

### Bounded provider-neutral continuation implementation - 2026-10-20

The existing explicit local clarification-only operation additionally accepts a [bounded typed form](Interaction_And_Sessions.md#delivered-bounded-local-clarification-forms---2026-10-30) through `ask_user`, using request schema 4. No tool ID, provider or observation capability is added. Only `prompt` and a finite closed `fields` array are accepted for this variant; original-user answers remain lower-trust data. Claude, ordinary requests and read-only clarification retain their existing schemas ([form protocol](../src/Kora.Core/Dependencies/ModelToolProtocol.Forms.cs)).

The separately approved [explicit hosted clarification](Interaction_And_Sessions.md#explicit-hosted-conversational-clarification---2026-10-29) reuses the question/answer protocol only in host-selected `HostedClarification` mode with Claude.
It advertises `ask_user` alone, not the observation catalogue or a generic hosted tool. Both answer-bearing physical POSTs need fresh native consent; ordinary hosted text and local schema/mode behavior remain unchanged ([guard](../src/Kora.Core/Dependencies/ModelToolProtocol.Questions.cs), [MEAI mapping](../src/Kora.Windows/Dependencies/ClaudeToolMessages.cs)).

The additive [read-only clarification protocol](../src/Kora.Core/Dependencies/ModelToolProtocol.Questions.cs) uses request schema 3 only for an explicitly admitted local read-only question turn. Schema 1 read-only-only and schema 2 tool-free question requests retain their formats. Complete serial tool-result history may contain one exact SingleChoice question/host answer pair; the answer is user data, not a tool call or authority. The [native transport](../src/Kora.Windows/Dependencies/OllamaToolWire.cs) preserves chronological assistant/tool/assistant/user history and rejects mixed content/tool responses. See the [complete interaction](Interaction_And_Sessions.md#local-read-only-conversational-clarification---2026-10-26).

[ModelToolProtocol](../src/Kora.Core/Dependencies/ModelToolProtocol.cs) owns the
closed immutable assistant-call, host-result and final-answer messages and the
[portable transport seam](../src/Kora.Core/Dependencies/IModelToolTransport.cs).
The [Application engine](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.cs)
uses the existing admitted `ModelTurnHost` callback only. It never creates a
registry caller, invokes an action directly, fabricates an invocation/session
identity or dispatches legacy action, grant or question responses.

Its compatible consumers now share maintained
[MEAI/MAF execution](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.AgentFramework.cs),
not a parallel handwritten continuation loop. The
[bridge](../src/Kora.Application/Dependencies/AgentFrameworkModelChatClient.cs)
keeps canonical chronological provider messages, exact native question/tool
correlation and USER-role non-tool answers. Package question invocation is
internal handling of an already validated question, not a new advertised
capability or approval route. Local forms and Claude's separate physical-send
reviews keep their existing owners. Tool-free local provisional updates remain
prefix-validated and joined; reviewed Version-1 constrained skills retain their
buffered execution. Native Copilot and ordinary Claude runtime ownership is
unchanged, and this implementation does not enable or qualify any provider.

An entire provider message is validated before any member executes. Exact
case-sensitive IDs/fields, strict UTF-8/Unicode, duplicate detection, known
shapes/enums, exact evidence/request provenance and the complete current
six-descriptor catalogue fail closed. The
[shared input policy](../src/Kora.Core/Tools/CapabilityInputPolicy.cs) serves
both proposal validation and registry dispatch. Calls execute serially under
the host's original trace and live admission; the host revalidates before each
model send and tool call and after each result. Model call IDs are bounded
ASCII correlation only and cannot be reused anywhere in a turn.

The full turn permits at most six calls/seven exchanges and the existing
15-second host deadline. Complete serialized requests, including provider
framing, obey the 32,768-byte input limit **both individually and cumulatively**.
Assistant messages plus correlated host-result envelopes share the existing
4,096-byte cumulative output limit (an ordinary conversation uses its service's
captured longest-reply size instead). Native transport receives the remaining
byte budgets before sending; its complete charges are at least the canonical
serialization sizes, never token/character estimates. Tool inputs still obey
the catalogue's 1,024-byte limit. Nothing is truncated, normalized away,
silently omitted, retried or repaired through another provider.

Only genuine successful callback results enter continuation as structurally
separate, lower-trust data. A denied/failed/invalid tool result terminates with
a typed reason and no answer. Final answers use `LocalModelResponse.Answer`;
no echo fallback or unsupported action dispatch exists. Cancellation,
deadline, admission withdrawal or disposal suppresses all later calls and
presentation. The host keeps its slot and awaits actual engine/transport
termination; cancellation acknowledgement is not quiescence. Host disposal
also disposes its distinct owned adapters and their transports.

The [explicit tool-free mode](Local_Inference.md#shared-execution-seam-for-original-request-consumers)
captures `ModelToolMode.None` in the host envelope. It admits an empty catalogue,
no continuation history and only a final answer. Native omission and transport,
engine and independent host-callback refusal prohibit all tool dispatch even
when lower-trust source text or a provider requests one; ordinary default
read-only turns remain unchanged ([protocol tests](../tests/Kora.Core.UnitTests/Dependencies/ModelToolProtocolTests.ToolFree.cs),
[host tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ToolFree.cs),
[native tests](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaToolTransportTests.ToolFree.cs)).

Deterministic [fake-transport tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ToolLoop.cs)
exercise the real admitted host and registry, with hostile messages, replay,
authority drift, byte/call exhaustion, cancellation and noncooperative late
completion. The [retained integration tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.IntegratedExecution.cs)
join that loop to the original USER/task/answer path and fence live
session-profile/catalogue authority without changing frozen profile semantics.
Maintained builds, test execution and exact portable coverage remain required;
authored tests alone are not passing evidence. No production profile is qualified or enabled by
this engine. Unknown/unqualified runtime/profile stays explicitly unavailable.
No clipboard, files, URI, settings, shell, network, grants, skill/agent executor
or additional catalogue capability is introduced.

The six actions retain their direct read-only routes and internal scheduler test seam. Public diagnostic enqueue/dispatch/reorder/requeue is [retired](Work_Management.md#delivered-deterministic-local-version-queue), not model autoexecution. Existing retained records remain inspectable/cancellable without replay.
Catalogue Available is registry metadata, not live provider/worker/tool-loop qualification or authorization.

The exact original-user navigation commands `open next request`, `open all work` and `open compact conversation` are **native navigation only**. `open all work` opens the selected conversation's Activity requests, not a separate overview or a saved-draft catalogue.
The `NextPendingRequest`, `AllWork` and `CompactConversation` targets have no model bootstrap action or model-tool descriptor; the model route is unavailable because no qualified host-origin/window-focus contract is composed.
Do not interpret model text as a navigation event or extend the six read-only descriptors with window-focus effects.
The [native adapter](../src/Kora/WorkspaceSurfaceCommandController.cs) invokes the same tray/UI controllers under original/current private and source admission. Opening imports no session content, search or execution authority. See [exact command availability](../docs/commands.md#open-existing-workspace-surfaces).

R26 selected-source lexical search is **host/native-only**. The six-ID schema
has no unavailable model-only content-operation descriptor or admitted
source/citation result shape. It is not extended to pretend retrieval is
available. Exact `search file` / `inspect file` focus native query entry over
the current explicitly admitted immutable preview; no source/query/excerpt
is serialized to models. Model retrieval, tool/result iteration and all
source-context egress remain unavailable.

`network.get_web_page` schema 1 is a delivered Kora action and exact
typed/activated-voice route, but its model-facing descriptor is **Unavailable**
with reason `parameterized-model-tool-loop-not-qualified`. The current local
model JSON protocol cannot supply an arbitrary URI tool argument or suspend and
resume around a durable approval question. Native `get web page <URI>` is an
original-user request for that exact address. Retrieval rejects non-public or
mixed DNS answers, pins the admitted address, disables ambient credentials,
cookies, proxies, decompression and automatic redirects, and reruns DNS and
authorization for every redirect. Only unencoded UTF-8 text/plain and text/html
are admitted; HTML is reduced to bounded normalized text. The model descriptor
must not become Available until its execution lane invokes the same action with
the host grant callback and has passed the tool-loop qualification gates.

Successful original-user retrieval now provides [immutable volatile native details](Information_Display.md#delivered-immutable-volatile-web-result-details---2026-10-10) over the exact already-returned normalized text.
The host-held result/reference and original admission, not a URI or serialized tool/model JSON, resolve the current snapshot. Complete provenance and the returned-text digest are inert source data, not live server or durable session authority.

Opening/reopening/search/source/close never invoke this action or any network. The unchanged 256 KiB raw/60 KiB text/64 KiB serialized-result limits remain distinct from the complete native 256 KiB metadata-plus-text source bound.
Source admission failure is explicit; successful empty text is not fabricated. Private copy uses the existing native disclosure/current-source gate. This does **not** make the descriptor Available or qualify a tool-result loop.

The [Implementation Status and Delivery Roadmap](Implementation_Roadmap.md)
maps the current bootstrap and every catalogue family to dependency-ordered
implementation and acceptance work. Roadmap inventory IDs are not tool IDs.

### Reviewed model-written scripts - 2026-12-05

`scripts.run_powershell` (schema 1, input `{script, purpose}`, effect
`ReviewedScriptRun`, Execution lane) lets Claude or the on-device model offer to
run one short PowerShell script in an ordinary conversation turn, as the
[Kora script host decision](Decision_Register.md#kora-script-host---2026-12-04)
(Stage 2b) records. It is appended to the version-3 conversation resource
constraints only while its native reviewer is bound and **Settings > Readiness**
reports PowerShell 7 as ready; ordinary Copilot stays tool-free
([descriptor and result](../src/Kora.Core/Scripts/ConversationScriptTool.cs),
[constraints](../src/Kora.Application/Hosting/SessionConversationService.Resources.cs)).

- **Proposal, not authority.** The script and purpose are untrusted model text.
  The host binds the run to the original user's turn, builds a model-written
  [script identity](../src/Kora.Application/Scripts/ScriptIdentity.cs) from the
  exact text and runs it through the shared
  [script workflow](../src/Kora.Application/Scripts/ScriptRunWorkflow.cs) and host,
  whose pre-run review is always shown, even at Approve all. Lock, shut down and
  restart aren't available to these scripts: the host has no command for them.
- **Bounds.** Input is at most half of the turn's longest-reply size (2,048
  UTF-8 bytes at Small, 4,096 at the default Medium) and one call per turn; the
  result (outcome sentence, start of output with characters the wire refuses
  replaced, truncation flag) is at most a quarter of it (1,024 bytes at Small),
  inside the turn's cumulative output budget, which is that size, and Claude's
  per-exchange history budget, which grows with it
  ([decision](Decision_Register.md#kora-script-host---2026-12-04)).
  The script's own two-minute limit applies; the turn's model deadline pauses
  while the user decides and the script runs.
- **Results.** Refusals and unavailable PowerShell return a plain result the
  model can answer from; host failures end the turn. A successful result is a
  fresh resource with derived-answer lineage (excluded from later automatic
  hosted history) and never becomes a retained local observation. Claude
  continuations use the normal automatic per-POST admission and transmission
  audit
  ([turn owner](../src/Kora.Application/Scripts/ConversationScriptTool.cs),
  [dispatch](../src/Kora.Application/Dependencies/ModelTurnHost.Scripts.cs)).
- **Evidence.** Deterministic fake-host and fake-transport
  [unit tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ConversationScript.cs)
  and native [integration tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ConversationScript.cs)
  with the real PowerShell 7 host. They are implementation evidence, not
  provider or model qualification.

## Availability and Caller Lanes

The [model workflow-request allowlist](../src/Kora.Application/Actions/ModelRequestAllowlist.cs) binds existing `builtin.kora` tools to exact user-workflow descriptors, not model execution lanes. A binding requires a known, non-pending requestable descriptor and current shared MCP tool enablement; dispatch and discovery recheck admission. Disabling the tool withdraws its binding.

The production binding is `presentation.visibility`. `settings.view` has only a pending `presentation.navigate` candidate, while `providers.propose_settings` uses the provider suggestion review rather than `settings.propose_change`'s registered-setting review ([inventory](../src/Kora.Application/Actions/VoiceActionCatalogue.cs), [provider contract](../src/Kora.Core/Tools/ProviderSettingsTools.cs)).

[Visibility](../src/Kora.Core/Tools/SurfaceVisibilityTool.cs) accepts one field, for example `{"action":"show-presence"}`. The other values are `hide-presence`, `show-window` and `hide-window`. An original interactive user turn may propose one action through its existing tool loop, never a scheduled or delegated request. Retries omit the tool and the host rejects attempted replay. There is no extra interpretation pass. [Exact typed and activated voice commands](../docs/commands-window-tasks.md#show-or-hide-just-the-dots-or-the-window) use the same [host action](../src/Kora.Tools/Presentation/SetVisibility.cs) without inference. The host rechecks private ownership, call and display policy before presentation and audits the action. The result confirms only that action, not content or preferences. It is not a replayable observation. Explicit hide wins over either idle preference and sends no window-opening acknowledgement.
Before binding provider proposals, add a correct descriptor for the provider-settings suggestion workflow. No current tool behavior changes and no descriptor gains a model lane. The [closed host admission rule](../src/Kora.Core/Actions/ActionModelAdmission.cs) refuses unknown actions and host-only answers, grants, consent, capture, destructive commits, maintenance and other operations excluded [below](#host-only-operations-never-model-tools).

The [unified action catalogue proposal](Unified_Action_Catalogue.md) explores shared user-click/voice/text/model routing; it is not accepted and does not widen these caller lanes or host-only exclusions.

- **Current enabled:** verified local Ollama bootstrap accepts a bounded JSON proposal, not an SDK tool-call loop. The separate native tool-message candidate remains unavailable without exact qualification and a host-owned endpoint binding.
- **Proposed A:** required host tools for Slice A, including revised A3/A4 sessions and interaction.
- **Proposed B/C:** connector/skill discovery in B and declarative authoring in C.
- **Deferred:** outside initial release scope; never advertise as available before its dedicated proof.

**M** is management/routing inference; **E** is a session's execution runtime.
Each table states the allowed lane. M can retrieve minimal permitted status and propose management changes, but cannot execute task tools, acquire task source content, or grant authority.
M/E power entries are proposal-only: the
[host lifecycle controller](Security_Data_Flows.md#management-power-proposal-authority)
owns approval, countdown and gated fixed-action dispatch, not either model lane.
Host-owned deterministic voice/UI controls remain available when either model lane is unavailable.
The same registry serves local inference and approved remote/agent adapters, but each receives only its admitted subset.

## Model-facing coverage rule

The [action exposure rule](Commands_Tools_And_Skills.md#action-exposure-is-the-default)
owns route convergence and exception criteria. Evaluate exact commands, native
controls and model descriptors for each action; implement every applicable
route over one registered action/gateway. Record why a route is omitted or
unavailable. A descriptor is proposal authority only, never execution permission.
Tests must reject unknown, ambiguous, unavailable and unauthorized proposals
without effects.

## Native Ollama Tool-Transport Implementation

The provider-neutral tool-loop contract now has a separate Windows native
`api/chat` transport and desktop candidate registration, described in
[Local Inference](Local_Inference.md#native-tool-message-transport-boundary).
Native messages map to the Core protocol; complete messages and serial
continuations retain its six-action catalogue, exact argument admission and
complete UTF-8 budgets. The native transport consumes revision-2 remaining
budgets before I/O and returns measured complete native/canonical maximum byte
charges on every successful reply; no absent or synthetic usage is accepted.
The same host supplies the live continuation guard and consumer source fence.
Tool results remain lower-trust `tool` content, not
instructions or approval. Neither transport nor model output invokes actions
directly.

This source path is unavailable by default: registration has no qualification
evidence, its expiry is in the past, and no host endpoint binding is supplied.
The presence of a native transport or a fake integration test does not make
the catalogue a qualified live model surface. The legacy bootstrap proposal
tree below is retired in desktop composition, never an
automatic fallback from failed tool execution.

## Implemented Bootstrap Surface

The legacy fallback reasoner and model action/question/grant/settings-filter
proposal tree are retired. Unmatched requests outside session routing,
non-prompt artifact invocation and legacy clarification re-entry reject
immediately without a task, thinking status, speech or send
([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs),
[regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ModelActionReview.cs)).

Desktop [composition](../src/Kora/Program.cs) registers no legacy reasoner or
named model-action preference store. Existing `model-approvals.json` is ignored
without reading, importing, converting, writing or deleting it, including
malformed files ([startup regressions](../tests/Kora.Windows.IntegrationTests/DesktopBootstrapIntegrationTests.cs)).

Admitted session conversations use the
[tool-message route](Local_Inference.md#native-tool-message-transport-boundary).
Deterministic built-in/file/clipboard/capability commands and prompt-template
artifacts remain separately admitted. Exact operation grants and session
permission levels retain their authoritative stores and policy
([exact grants](../src/Kora.Core/Storage/IExactGrantStore.cs),
[session permission levels](Session_Permission_Levels.md)).

The [LocalModelResponse](../src/Kora.Core/Dependencies/LocalModelResponse.cs)
serialized shape, including question, action, grant-change and settings-filter
fields, remains for modern consumers and byte-budget validation. Retaining a
shape does not restore the retired proposal UI or grant execution.

## Shared Proposed Contract

Every tool descriptor declares its stable ID, schema version, availability/gates, caller lanes, effects/resources, sensitive fields, result bounds, cancellation behavior, and confirmation rule.
Mutations accept an expected revision and direct user-request/approved-plan lineage; the host resolves canonical targets and rejects stale or unauthorized proposals.
Session/task IDs are mandatory where applicable; IDs are never inferred from queue position, a title, or "the currently selected window".
Confirmation-required calls return a typed pending proposal/question ID, not a fictitious completed result; execution happens only after trusted input and immediate revalidation.
Retries use invocation/operation identity and observed receipts, not blind repetition of writes.
Results distinguish success, pending user decision, blocked/unavailable, conflict, cancelled, failure, and outcome unknown, with observation time and evidence references.
Tool names/arguments cannot select an executable handler, provider identity, security policy implementation, arbitrary SQL, or a storage path.

Reads are not universally harmless: enforce source/account access, classification, purpose, secret filtering, and destination-specific egress before sending results to a model.
Model-bound pages/excerpts fit the 64 KiB tool-result limit; history pages contain at most 50 events.
Management additionally obeys its narrower 32 KiB input/4 KiB output envelope and provider/deadline budgets from [Architecture](Architecture.md#independent-management-and-concurrent-sessions).
Use continuation/range references and explicit omitted/redacted/truncated markers; no silent loss or unbounded "return all".
Discovery returns only admitted schemas/capabilities, not protected paths, credentials, biometric data, or private-source existence without access.
Missing capabilities return unavailable with next steps; never install them or silently switch providers.

### Grant and Feedback Rules

Grants have three scopes: single-use (Once), the approved operation for an identified Kora work session (Session), or perpetual (Always).
The canonical [grant-scope contract](Security_Data_Flows.md#grant-types-and-inheritance) defines consumption, session end, restart, and applicability.
Only perpetual grants have no expiry, retention, inactivity cleanup, or eviction; they remain independently until explicitly removed or edited.
Grant creation/edit/removal requires trusted user confirmation; host single-use consumption and session-end enforcement do not require a new user decision.
Host revocation for a changed approved skill/script hash or definition digest
also requires no new user decision. Preserve the record as revoked, never
restore it when old bytes return, and require fresh approval for a new grant.
History can reference a grant but is neither its storage owner nor live authority.
Content, invocation, resource, account/identity, destination, and policy checks still determine applicability at every use; changed effects cannot inherit old approval.
Retain each perpetual grant's minimal scope, implementation digests, creator/evidence class, and applicability reason independently of the originating chat, without retaining that entire deleted chat.
Operational audit/use events and consumed/ended grant evidence may have separate disclosed retention; perpetual records cannot be swept up in that cleanup.
Approval proposals declare `grantScope: Once/Session/Perpetual` and a bound session ID for Session; the current protocol's `Always` maps to Perpetual.
Short-lived question/proposal deadlines and one-invocation dispatch receipts do not impose expiry on perpetual grants.
The proposed [session levels](Session_Permission_Levels.md#levels-and-decision-order) apply after exact grant lookup; only an isolated tools-disabled reviewer, not the executing model, can supply the advisory Safe verdict. Automatic admissions create no grants. Proposed `calls.allowSpokenApprovals` defaults Off during protected calls without ignoring reusable grants or changing the level.
Device-local preapproved HTTP/HTTPS URI patterns participate in this same grant
policy when a host-bound `network.get-web-page` proposal is evaluated. Host
wildcards occupy entire DNS labels and require at least one literal host label;
wildcard-only hosts such as `https://*/` and `https://*.*/*` are rejected. A
matching canonical destination can satisfy only the per-address grant; session,
ownership, expiry, effect, content, identity, policy and egress gates still
apply. The host compares the raw resolved URI with its proposal destination
digest. Every redirect is a new destination requiring a fresh proposal and
policy decision. Under the proposed call migration, preapproval remains eligible
during calls; only spoken approval submissions are restricted by default.
Current call grant suppression remains until migration. This authorization foundation does not advertise or deliver
a web-fetch action.
The host owns answer eligibility and operation revalidation; models cannot self-confirm the operation or change this setting without explicit original-user confirmation.
`approvals.inspect`/`approvals.explain` distinguish grant applicability and automatic decision basis from **spoken approval disabled during call**. `approvals.request` reports the exact required approval/consent and eligible channels; calls do not force Once under the proposed contract.
See [Spoken Approvals During Calls](Call_Aware_Speech.md#spoken-approvals-during-calls); this changes input eligibility, not grant storage or perpetual retention.
The [in-call settings origin gate](Call_Aware_Speech.md#in-call-settings-origin-gate) rejects voice-originated voice/in-call configuration mutations, including call-protection downgrades, manual clearance, reset/undo, and temporary/speak-once exceptions.
Host-recorded origin survives model/tool hops and cannot be replaced by a later approval click; the user must start a new UI request. Models cannot choose the registry's protected-option classification.

Feedback has a separate in-call override, default **UI-only**, with admitted Voice/UI/Both/Inherit choices.
The call override takes precedence over ordinary task/queue/session/device output settings; mandatory privacy, lock, mute, and playback safety still win.
An explicitly permitted single-response speak-once request is a distinct bounded exception, not a permanent grant or blanket call-policy change.
Input eligibility is independent: UI-only feedback does not disable voice capture or provide playback rejection.
Models request presentation through the host policy service; they cannot force TTS, reopen a microphone, or suppress required trusted controls.
The [accepted Windows-session trust boundary](Security_Data_Flows.md#trust-boundaries) does not require speaker authentication for baseline enabled voice.
Optional frequent-speaker learning remains local personalization, never model-supplied identity or permission. Profile tools expose capability/status and trusted workflow references only, not samples, embeddings, scores, or inferred speaker identity.

## Proposed Tool Catalogue

Grouped rows enumerate distinct tool IDs sharing a schema family; each ID still has its own effect/authorization descriptor.
All mutating entries below are host-validated proposals or admitted invocations, not permission for the model to perform their effects directly.

### Discovery, Application, and Readiness

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `capabilities.list`, `capabilities.get` | Bounded page or admitted capability ID; versioned minimal read-only schemas/limits | M/E | Delivered host-only bounded foundation above; broader discovery/model adapters remain proposed |
| `application.get_version` | No fields; actual running version/build string, explicit unobserved deployment | M/E | Delivered host-only bounded foundation; no fabricated deployment facts |
| `application.show`, `application.hide` | Exact existing surface ID; visibility outcome | M/E | Proposed A; no implicit mute, cancellation, or Done |
| `application.open_settings`, `application.open_documentation` | Registered category/page ID; host surface reference | M/E | Proposed A; guide IDs, not file paths |
| `application.request_exit`, `application.request_restart` | Exact current-app action; affected-session plan/proposal and outcome | M/E | Proposed A; confirm live-work consequences; never computer restart or update |
| `readiness.get` | Bounded page of admitted dependency observations, timestamps, unavailable/unobserved reasons | M/E | Delivered host-only recorded observations; no refresh or inference |
| `readiness.refresh`, `readiness.show` | Registered capability/dependency ID; fresh probes or setup surface | M/E | Proposed typed tools; existing setup/refresh UI remains separate |
| `readiness.propose_setup` | Selected supported capability IDs; host-owned prerequisite/setup plan | M/E | Proposed A; installation/sign-in/consent completed by trusted setup, not a model installer tool |
| `runtime.list`, `runtime.get_status` | Bounded page / `local.inference` ID; locality, recorded readiness/time/reason, qualification false | M/E | Delivered host-only existing local adapter observations; broader provider/qualification contracts remain proposed |
| `voice_profile.get_status`, `voice_profile.request_manage` | Current-profile capability/status or explicit Learned/Enrolled workflow and test/correct/reset/delete/replace/setup operation; coarse readiness and trusted workflow reference | M/E | Optional after evidence; no raw features/identity/sample arguments; independent learning consent, protected verification flow, and in-call origin gate |

### Sessions and History

The delivered [native exact-session retention status and Keep/ordinary review](Interaction_And_Sessions.md#r12-native-exact-session-retention-controls---2026-10-10) has no qualified model descriptor or typed/voice mutation adapter. Native original-user confirmation is mandatory. The separately reviewed minimal `sessions.list` implementation above does not admit retention, summaries or history. A SESSION retention hold is never a Perpetual OPERATION grant or model memory/recall permission.

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `sessions.list` | Offset/count inside one explicitly reviewed Active-session page; only IDs and optional names | E | Bounded implementation above; unqualified production runtime remains unavailable; no M authority |
| `sessions.get` | One canonical exact ID; separately frozen content-free lifecycle/coarse-work/observed pending-question expiry and omissions | E | Bounded separate local-only reviewed implementation; unqualified runtime unavailable; no list-consent widening, generic MCP, bodies/history/summary, M authority or global-earliest claim |
| `sessions.search` | Query, lifecycle/date filter, cursor; permitted matches and evidence references | E; M metadata-only | Proposed A3; full-text content is not unrestricted routing context |
| `sessions.read_history` | Session/event/task/time filter and cursor; ordered permitted messages, decisions, receipts and grant references | E | Proposed A3; no implicit resume or retention refresh |
| `sessions.read_artifact` | Session/artifact ID, digest and bounded range; immutable source/provenance | E | Proposed A3/A4; never execute historic scripts |
| `sessions.create`, `sessions.rename`, `sessions.select` | New topic or exact ID/title plus revision; committed identity/selection | M/E | Proposed A3; selection is not resume, and route creation is acknowledged |
| `sessions.resume`, `sessions.mark_done` | Session ID/revision; work-resolution proposal and lifecycle result | M/E | Proposed A3; no grant or tool replay |
| `sessions.delete` | Exact ID/revision and deletion preview; decision-required/result with disclosed exclusions | M/E | Proposed A3; preserve independent grants; prevent late appends |

### Structured Interaction, Presentation, and Speech

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `interaction.ask` | Session/task IDs, question/option/field schema, constraints, consequences; question ID and pending state | M/E | Proposed A3; shared voice/UI draft; answers are trusted input events |
| `interaction.get_pending` | Exact session/task or permitted metadata filter; current questions/proposals, revisions and deadlines | M/E | Proposed A3; prevent generic replies targeting another session |
| `interaction.present` | Session/task ID, concise text and typed full-content items/provenance; response/artifact IDs | M/E | Proposed A4; M cannot launder disallowed task content into presentation |
| `interaction.show_details` | Exact response/artifact ID and source/rendered preference; detail/history surface reference | M/E | Proposed A4; displaying content is not model retrieval or execution |
| `presentation.navigate`, `presentation.pin`, `presentation.close` | Exact viewer/item and bounded next/back/zoom/pin state; presentation result | M/E | Proposed A4; no webpage form automation, workflow denial, or focus theft |
| `speech.stop`, `speech.mute` | Current host-owned playback/input scope; actual stopped/muted status | M/E | Proposed A; mute releases capture; no hidden voice-unmute channel |
| `speech.read_once` | Closed host-issued current-response reference; eligible one-response playback or typed terminal | M/E | Bounded native/exact action and separate reviewed local tools-none proposal below; ordinary model tools, broader prompt readback and protected-call exception remain unavailable; no arbitrary raw TTS |
| `calls.get_status`, `calls.set_manual_state` | Detector metadata or explicit manual Active/Clear request; current evidence/effective policy | M/E | Proposed A; manual preference cannot fabricate observations; manual-state mutation while protected requires UI initiation |

The bounded [native and exact typed/current-name activated `speech.read_once` action](../src/Kora.Tools/Speech/SpeechReadOnce.cs) resolves only the current ordinary response through [existing host speech admission](../src/Kora.Application/ViewModels/MainViewModel.ResponseRead.cs).
The [source-preserving local proposal owner](../src/Kora.Application/ViewModels/MainViewModel.ResponseReadProposal.cs) additionally captures the eligible current answer, original request/channel and speech admission before interpreting a natural-language read request.
An explicit local planning review discloses a fresh Local context session retaining only content-free host lifecycle receipts. The canonical [tool-free local context lifecycle](../src/Kora.Application/Dependencies/LocalContextTurnWorkflow.cs) receives the unchanged request and one closed host-issued target reference, never answer content or execution authority.
Only `{"target":"<actually-served-reference>"}` can propose the captured read; null, forged, extra-field or prose output cannot dispatch. Planner disposal physically joins before separate host playback review becomes available. The final original-user decision consumes that exact review once and invokes the same `SpeechReadOnce` action as native/exact input.
Currentness binds source object/identity/revision (identical replacement still invalidates), original request/channel, owner/privacy/call/output/speech and provider-operation revisions plus two-minute expiry. Existing busy, pending-decision, VisualOnly and protected-call gates remain unchanged. The shared [terminal contract](../src/Kora.Core/Voice/SpeechReadOutcome.cs) reports actual Played, Denied, Cancelled, Failed or Unknown without retries; full visual content is retained.
Ordinary/hosted model speech tools remain **Unavailable** with `current-response-model-tool-loop-not-qualified`. No effect callback or descriptor is added to the six read-only family, no ordinary tool mode is expanded and deterministic implementation does not qualify a production provider ([regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ResponseReadProposal.cs)).

This delivery does not admit prompt/question/approval or historical USER/HOST playback, raw source TTS, a VisualOnly override or a protected-call speak-once exception.
[Current commands and blockers](../docs/commands.md#read-the-current-response-aloud-once) and [deterministic boundary tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ResponseRead.cs) own its bounded implementation evidence.

### Work Scheduling and Grounded Status

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `work.list`, `work.status` | Session/task IDs/filter; observed states, blockers, resource holds, receipts and known steps | M/E | Proposed A3; no invented percentage or success |
| `work.enqueue` | Session ID, user request, selected context references and dependencies; admitted task/queue position | M/E | Proposed A3; M cannot acquire source content; queuing is not execution approval |
| `work.propose_steps` | Task ID/revision and intended steps; labelled planned-step revision | E | Proposed A3; host receipts alone establish completed effects |
| `work.reorder`, `work.remove`, `work.replace` | Exact affected task IDs/revision/order/replacement; reviewed change/result | M/E | Proposed A3; resolve cancellation/unknown effects before replacement |
| `work.pause`, `work.resume`, `work.cancel`, `work.clear` | Exact session/task/queue or explicit all-session scope; dispatch/cancellation decision and certainty | M/E | Proposed A3; no removal of history/grants; do not cancel unrelated work |
| `work.reconcile` | Exact unknown invocation/receipt reference; supported bounded read-only reconciliation result | E | Proposed A3; no blind write retry or invented rollback |

### Grants, Settings, and Evidence

The R04/R14 native evidence slice delivers the deterministic host-service
semantics behind list/get/search/read_trace for actual SQLite log/audit/span/link
sources, independent DailyLog ordinary diagnostics and explicit opt-in
CombinedLog ordinary list/search/source-qualified cited reads. **All** remains
SQLite-only. CombinedLog pairs independent bounded SQLite/daily snapshots in
source-major order (SQLite commit time/ID, then daily name/offset), without
deduplication, causal rank, audit mirrors or invented graph records. Each
source retains its original time/retention/citation semantics; failure of either
source cannot become a SQLite-only or empty success.
It does **not** register model-facing evidence tools or add them
to the existing action selector. One typed query service supports exact cited
record reads, bounded filters and trace navigation under live local-UI
ownership/privacy admission. Session/conversation and interaction-receipt
sources are unavailable. The proposed model lanes/catalogue below,
Ask Evidence and export still require separate delivery/admission.
Safe text searches only admitted templates and redacted structured values;
properties use exact typed equality, not rendered-message parsing or SQL.
Output uses the service's authoritative serialized page, including metadata
and authenticated continuation, at most 50 records / 64 KiB. Due-but-present
and absent segments never imply a complete history or pruning.

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `approvals.list`, `approvals.inspect`, `approvals.explain` | Grant ID/scope/capability/resource filter or exact action proposal; hashes, applicability/use summary or why approval is needed | M/E | Proposed A3; distinguish consumed single-use, ended session, content-revoked grants, and independently retained perpetual records |
| `approvals.show` | Grant/proposal/filter ID; trusted inventory/editor reference | M/E | Proposed A3; opening editor creates no permission |
| `approvals.request` | Typed exact invocation/resources/identity/digests/destination, grant scope/bound session ID and lineage; host-classified approval proposal | M/E | Proposed A3; M proposes management approval only, not task execution |
| `approvals.propose_edit`, `approvals.revoke` | Exact grant IDs/revisions and scoped edit/remove preview; trusted decision-required/result | M/E | Proposed A3; user action required, no arbitrary expiry or bulk retention deletion |
| `settings.list`, `settings.get` | Category/scope/effective/session/provider metadata page or exact registered ID | M/E | Proposed A3; the earlier reviewed local settings-inspection window was retired, so no model can currently read setting values. Existing [shared capability filtering](#private-built-in-mcp-server-and-shared-capability-controls) remains authoritative |
| `settings.propose_change`, `settings.reset`, `settings.undo` | Typed option/value/scope/revision or identified prior change, trusted initiating-channel lineage; reviewed atomic proposal/result or rejected voice-origin request | M/E | Proposed A3; enforce protected-call option classification at request/apply; no file/JSON patch, consent bypass, restored grants or replayed side effects |
| `evidence.list` | Required source kind (`log`, `audit`, `session`, `span`, or `all`), bounded time/trace/session/task/invocation/approval/correlation filters and cursor; ordered permitted summaries plus retention/source/gap status | E; M minimal status | Proposed A3; deterministic app capability, at most 50 records/64 KiB, no model required |
| `evidence.get`, `evidence.get_receipt` | Stable evidence ID or exact trace/session/invocation/action identity; one permitted content-minimising log, audit, span, session or receipt record with typed structured fields/properties and related evidence references | E; M minimal status | Proposed A3; read-only, preserves source kind/authority/value kinds and never exposes secret parameters |
| `evidence.search` | Bounded time/source/trace/span/severity/event/category/correlation/session/task/invocation/approval/action/outcome/admitted-property/safe-text filters and cursor; cited log, audit, span and session matches plus source/gap status | E; M minimal status | Proposed A3; typed filters use structured columns/properties, safe text uses the rendered projection; at most 50 records/64 KiB, no arbitrary SQL |
| `evidence.read_trace` | Trace ID, optional root/span and cursor; bounded parent/child and explicit link graph with cited log/audit/span records | E; M minimal status | Proposed A3; expired segments are gaps, trace context is never authority |
| `evidence.list_audit` | Audit-specific compatibility view over `evidence.list` with typed category/action/outcome/initiator filters | E; M minimal status | Proposed A3; does not read ordinary logs or grant additional authority |
| `evidence.export` | One bounded evidence page | E | Unavailable. Activity history has no native, picker or model export route. The dormant create-only writer and review contracts do not authorize export. Separate from retained ASSISTANT answer export. |

The application-level **Ask Evidence** flow is not another recursive model tool.
It creates a user-visible read-only reasoning request, uses the context broker
to call `evidence.list`/`evidence.search`/`evidence.get` against the explicit
source selection, and supplies only the bounded cited results to the chosen
eligible runtime. Returned claims distinguish observation from inference and
retain stable evidence references. The model cannot widen the source/time
scope, approve remote egress, treat record text as instructions, or mutate,
retry or authorize an evidenced operation.

### Context and Artifact Operations

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `context.capture_clipboard` | Explicit user-request lineage and text format; bounded immutable snapshot/provenance | E | Host-only explicit local snapshot/native preview delivered in R07; model tool unavailable pending qualified tool-loop/clipboard-answering/secret-egress gates; not in JSON selector; no polling |
| `context.list`, `context.inspect`, `context.select` | Task/source IDs and approved range; permitted descriptors/selection and freshness | E | Proposed A; selection is not egress consent; no scan of every session/source |
| `context.propose_transmission` | Exact source/derivation IDs and destination; reviewed outbound envelope/proposal | E | Proposed A; host adapter waits; model cannot approve transmission itself |
| `context.select_file`, `context.read_file` | User-selected canonical scope, immutable revision and range; permitted snapshot | E | Proposed C for skill revisions; general user files are replaced by the narrower R26 source/revision/search/excerpt contract; no arbitrary filesystem root |
| `context.sources_list`, `context.source_inspect` | Exact permitted source/revision ID; content-free state, scope, freshness, formats, exclusions and recovery | E; M content-free readiness only | Deferred R26; no filesystem enumeration, raw path disclosure to models or content in management inference |
| `context.propose_source`, `context.refresh_source` | Deliberate user lineage plus reviewed file/folder proposal, or exact registered source/revision; proposal/progress/result | E | Deferred R26; host picker/review confirms path and scope, model cannot confirm or expand the root |
| `context.disable_source`, `context.remove_source` | Exact source/revision and reviewed disable/deletion scope; state/cleanup receipt | E | Deferred R26; removal deletes Kora-owned derivatives, never original files; failures remain visible |
| `context.search`, `context.read_excerpt` | Exact admitted source/revision set, bounded query/budget or citation ID; ranked citations and exact bounded excerpts | E | Deferred R26; host-owned retrieval, prompt-injection separation, access/retention/egress revalidation and citation enforcement |
| `artifacts.export` | Exact retained artifact/digest and user-selected destination; preview/write receipt | E | Proposed A4; show source/classification; no automatic opening/execution |
| `context.capture_screen` | Original-user conversation intent; all monitors (default), one Windows display number/position, or one best-matched window; optional Kora-window inclusion. Bounded labelled PNG images (≤8, ≤1568 px, ≤3.5 MB) plus content-free metadata | E | Implemented behind the exact per-tool/per-provider `screen.capture` grant; images travel in a separate bounded channel, are retained with the session and need a vision-capable model ([decision](Decision_Register.md#permission-gated-screen-capture-and-system-inventory---2026-11-28), [catalogue](../src/Kora.Core/Tools/ScreenTools.cs)); no ambient screenshots or host OCR |
| `screen.list_monitors` | None; display number, primary, position, bounds, scaling and orientation | E | Implemented behind its own `screen.list-monitors` grant |
| `system.list_applications`, `system.list_processes`, `system.list_services` | Optional offset/count (≤12) and filter; paged windowed applications, basic process detail (no command lines, paths or users) or services | E | Implemented behind independent `system.list-*` grants; window titles are untrusted data |

The existing native named-source removal is host-only, not an enabled
`context.remove_source` descriptor. Its exact inventory review lasts strictly
less than two minutes. Confirmation revokes and physically joins owned source
work, including cancellation-ignoring model work, without renewing that review.
The [source manager](../src/Kora.Application/KnowledgeSources/KnowledgeSourceManager.cs)
rechecks the original private host authority, cancellation and review deadline
after the join and requested audit, immediately before calling exact Kora-copy
removal. Expired or withdrawn authority produces a failed/cancelled outcome
without deleting copies; explicitly reload the inventory and start a fresh review.
An admitted cleanup failure can still leave revoked or uncertain storage, never
implied rollback. Original files remain untouched. Deterministic
[removal regressions](../tests/Kora.Application.UnitTests/KnowledgeSources/KnowledgeSourceManagerTests.cs)
cover retained ownership, late authority loss and valid pre-deadline completion;
they do not enable a provider or model-facing source operation.

### Skills and Registered Execution

The proposed common lifecycle is
[Definition Management](Definition_Management.md). `definitions.*` covers all
four kinds and Kora-owned/registered profile originals; `skills.*` remains a
kind-specific projection over the same host actions, not a second writer,
registry, approval path, or execution engine. None of these proposed IDs is
added to the delivered six-ID model catalogue by this design.

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `definitions.list`, `definitions.inspect` | Kind/source/state filters or exact source-qualified revision; bounded descriptors/source review | E; M descriptors-only | Proposed R21/R22 extension; disabled/incompatible entries remain visible; source text is untrusted and egress-controlled |
| `definitions.sources_list`, `definitions.propose_source`, `definitions.remove_source`, `definitions.refresh` | Exact registered scope/revision or deliberate source selection; consent/discovery/reconciliation proposal/result | E | Proposed; explicit bounded file/root/kind scope; editor registration never approves writes; removal never deletes originals; all reload triggers share one pipeline |
| `definitions.stage_revision`, `definitions.validate`, `definitions.test_simulated` | Kind, exact base/proposal, bounded field/section changes or fixtures; shared draft/diff/diagnostics | E | Proposed; create/edit/fork data only, source-preserving format checks, zero real effects; unknown agent runtime remains unavailable |
| `definitions.save_revision`, `definitions.rename`, `definitions.restore_revision`, `definitions.delete` | Exact operation/proposal, source/file-set identity, base/new digests and registered target; confirmation/result | E | Proposed; dedicated declarative writer, Kora or profile original, exact user confirmation and typed audit; no executable/bundled/protected edits or generic filesystem writes |
| `definitions.enable`, `definitions.disable`, `definitions.set_scope` | Exact reviewed revision and supported applicability scope; activation/binding result | E | Proposed; separate from save, device-local, no grants; instruction scope cannot widen policy or source access |
| `definitions.invoke` | Exact enabled prompt/skill or qualified agent profile, typed inputs and admitted context; request/task reference | E | Proposed; kind-specific application under normal host gates; instructions use reviewed applicability, agent run requires independent runtime qualification |

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `skills.list`, `skills.inspect` | Registered source/skill/revision ID; source-qualified descriptor, digest and declared dependencies | E; M descriptors-only | Proposed B; instructions are untrusted and egress-controlled |
| `skills.sources_list`, `skills.propose_source`, `skills.remove_source`, `skills.refresh` | Approved bounded source ID or explicit source selection; registration/discovery proposal/result | E | Proposed B; current R21 is read-only; target editor scope is explicit, with no write approval from registration or whole-profile scan |
| `skills.stage_revision`, `skills.validate`, `skills.test_simulated` | Exact declarative proposal/base digest and bounded fixtures; staged revision, diagnostics/assertions | E | Proposed C; models propose data, never validator code; simulated tests cause no tool effects |
| `skills.save_revision`, `skills.enable`, `skills.disable`, `skills.restore_revision`, `skills.delete` | Exact skill/revision/base digest and host-derived Kora/profile target; separately confirmed mutation/result | E | Proposed C (enable/disable in B); common dedicated writer, explicit original/copy target; no bundled/executable mutation; save/enable never grants future execution |
| `skills.invoke` | Pinned admitted skill/revision, schema-valid inputs and context IDs; new task/invocation reference | E | Proposed B/C; normal scheduler, egress and action approvals |
| `execution.prepare`, `execution.invoke` | Registered task/implementation ID, complete dependency digests, declared invocation/resources; review proposal/admitted receipt | E | Deferred for general scripts/apps; fixed bundled actions use dedicated computer tools; no arbitrary shell strings |
| `execution.status`, `execution.cancel` | Exact Kora-owned invocation ID; observed receipt/cancellation certainty | E | With admitted execution capability; never arbitrary process-ID/name killing |

### Computer Controls and Notify-Only Maintenance

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `computer.lock` | Fixed current Windows session action/version, host-bound Kora work-session/request lineage; exact approval/invocation receipt and authoritative lock observation | E | Proposed A; common gate and durable standalone control-session binding for direct/model/UI/skill routes; Session offered only after committed Active binding; no other-user or unlock capability |
| `computer.propose_shutdown`, `computer.propose_restart` | Fixed local graceful action and direct-request lineage; pending host proposal with all-session work impact | M/E | Proposed A; proposal-only in both lanes; host lifecycle controller owns approval/countdown and dispatch through the admitted gateway/worker; no M task tools, forced-close or remote target |
| `computer.cancel_power_action`, `computer.power_status` | Exact owned proposal or current factual status; cancellation/stage receipt | M/E | Proposed A; cannot cancel unrelated OS actions |
| `maintenance.get_status`, `maintenance.get_release` | Host-published check/selected release ID; observed availability/state and permitted untrusted notes | M/E | Proposed A; read-only snapshots of trusted maintenance; no triggering checks, changing feeds or invoking updater |

Update checking and canonical release-page opening remain deterministic trusted maintenance commands, outside the model-tool/work-queue channel.
The model may summarize an admitted snapshot, not manufacture a release or authorize browser navigation.
The deterministic priority lock route needs no model lane; its identity and
scope rules are [canonical in Bundled Skills](Built_In_Skills.md#standalone-lock-work-session-binding).
An E designation does not require inference to execute an exact local control.

### Diagnostics, Viewers, and Admitted Integrations

| Tool IDs | Inputs and bounded results | Lanes | Availability / boundary |
|---|---|---|---|
| `diagnostics.list`, `diagnostics.read` | Host-enumerated Kora daily-log ID, bounded range; content-minimising file metadata | E | Daily files retain the full permitted `ILogger` stream alongside the SQLite projection. Reader maximum 1,000,000 characters, model excerpts at most 64 KiB; no arbitrary paths |
| `diagnostics.export` | Selected permitted daily-log IDs and explicit user destination; preview/export receipt | E | Proposed A; structured cross-source records use `evidence.export`; no silent upload or credential/crash-dump harvesting |
| `content.preview`, `content.navigate`, `content.load_assets` | Exact immutable HTML/Markdown/artifact or approved destination/finite assets; isolated viewer/proposal/result | E | Text/Markdown in A4; browser/static HTML/diagrams after renderer gates; display is not scrape/automation |
| `connectors.list`, `connectors.inspect`, `connectors.discover_tools` | Registered connector/account/tool IDs; admitted schemas, health and capabilities | E; M minimal status | Proposed B; no arbitrary MCP-server installation or credential exposure |
| `connectors.propose_configuration` | Registered connector/config schema and user-selected identity reference; trusted setup proposal | E | Proposed B; supported secure sign-in remains host-only |
| Knowledge discovery, `knowledge.search`, `knowledge.read` (proposed) | Request-scoped permitted-source descriptors, bounded query and host-issued candidate refs; exact original ranges are revalidated for read and disclosure | E | Deferred. Enabled tools require fresh conversation scope, source/access and session policy, excerpt and provider-specific admission; no registration, arbitrary paths, source upload or corpus injection. See [in-place knowledge](File_And_Folder_Ingestion.md#conversation-scope-and-exact-citations). |

External connector tool invocations use their own admitted versioned IDs through the same gateway; there is no generic model-selected `connectors.call_anything` escape hatch.
Registered extension settings appear through `settings.*`, not an unrestricted integration-config writer.
Future Git/repository/desktop automation tools require separate explicit catalogue additions and release gates; they are not implicitly supplied by `execution.invoke`.

## Host-Only Operations: Never Model Tools

- Submit a user's question answer, approve/consume authorization, create/edit/remove a grant without trusted confirmation, or assert user identity/speaker confidence.
- Assign host risk, override mandatory policy, select protected trust roots, mint dispatch tokens, forge receipts, or mark an observed effect successful.
- Open/retain microphone capture or access raw ambient audio, enrollment samples/templates, passwords, tokens, or credential-store values.
- Change resource leases/concurrency gates directly, replay queued work on restart, run retention SQL, or delete grant records as session cleanup.
- Download/install/update Kora, mutate its application/source/executable configuration, or select arbitrary installers/assemblies/worker executables.
- Invoke the separate maintenance channel, including update checks, release-page navigation, staging, or activation; read-only published metadata is not access to that channel.
- Direct database/filesystem/shell/process access, unrestricted model-generated code execution, browser host bridges, or renderer/plugin installation. A model-written script runs only through the reviewed, restricted [script tool](#reviewed-model-written-scripts---2026-12-05) after the user's own choice.
- Windows UAC/Hello/OAuth/secure-desktop decisions, cross-build ownership tickets, or automatic second-instance listening.
- Frequent-speaker sample selection/adaptation, verification enrollment/template writes, match/identity claims, or granting permissions from a learned profile; profile-management proposals cannot perform these trusted steps.

Models may request a supported setup/presentation/approval workflow; these exclusions prevent completing its trusted step on the user's behalf.
Proactive notifications come from trusted host events. A model can phrase eligible content but cannot manufacture release availability or repeatedly reopen denied approvals.

## Catalogue Maintenance and Acceptance

Every new internal model capability must add an explicit descriptor/table entry and associated acceptance evidence before exposure.
Adapter aliases map to these IDs without changing semantics; unknown names fail validation, not fuzzy dispatch.
Test registry-to-catalogue coverage, all caller-lane restrictions, schema bounds, resource/lineage/revision checks, and truthful pending/unavailable results.
Exercise each admitted operation through equivalent voice/UI intent, including local-only and UI-only in-call feedback.
Verify models cannot self-answer/self-approve, expire/evict perpetual grants, bypass revoked source access, or gain tools via rendered/history instructions.
Optional voice-profile workflows prove separate consent, protected local storage, data minimization, no hidden ambient/history learning, and no biometric data in model results; unsupported learning never disables baseline voice.
Each proposed/deferred capability remains absent from advertised runtime tools until verified; a document table is not an implementation or authorization grant.
