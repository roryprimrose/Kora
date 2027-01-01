# Local Inference Disposition and Future Qualification

Development status: **UNBLOCKED**. Ollama model-conformance failures are
tracked answer-quality results, not Kora implementation defects or feature
blockers. No model has passed Kora's answer-quality checks; the earlier Ollama
0.35.1/qwen3:1.7b and Ollama 0.40.2 profiles remain recorded failures.

Since 2026-12-04 local answers are available in every build
([decision](Decision_Register.md#development-preview-removed---2026-12-04)).
Kora uses the installed model chosen for the on-device service through
[per-provider model selection](Decision_Register.md#per-provider-model-selection---2026-12-04-d11)
(Readiness installs qwen3:1.7b) while the installed Ollama runtime is running and healthy.
Every on-device answer retains its provenance. **Full answer** shows the label
"Answered by the on-device model; check important facts." Neither chat layout
repeats it in the message list. Local inference is unavailable when the runtime isn't running, its
identity can't be confirmed or the chosen model isn't installed, and there is no
automatic remote fallback.

Related: [Decision Register](Decision_Register.md#d-003-local-inference-baseline),
[Architecture](Architecture.md#local-inference-qualification),
[Setup](Environment_Setup.md#local-inference-provisioning-budget),
[Acceptance](Acceptance_Criteria.md#local-inference-evidence),
[Roadmap](Implementation_Roadmap.md#r02-local-inference-continuation), and
[Deferred Validation](Deferred_Validation.md).

## Unattended Provisioning Admission - 2026-10-09

The original absent-runtime and installer-admission observations are preserved
in the [validation archive](Archive/Deferred_Validation_2026-10-11.md) and
[experiment results](../experiments/r02-local-inference-proof/results/).
They are historical context, not current work or ongoing consent.

Later isolated evaluation used the official portable Ollama 0.35.1 bytes on a
dedicated loopback endpoint without changing the shared runtime. That candidate
failed automated answer-quality gates. Ollama 0.40.2 failed comparison gates.
Production pins were not changed.

## Three-Tier Admission Policy

The [ordinary D13 admission](Acceptance_Criteria.md#ordinary-capability-admission---d13)
lets any installed model chosen through the per-provider model picker answer
in every build, alongside the preserved release-qualified broker. It uses the
exact installed running runtime/model checked by the runtime identity and health
observation, with no download, process start or hosted fallback, and needs no
reviewed evaluation ([decision](Decision_Register.md#development-preview-removed---2026-12-04)).
Every answer carries the on-device label and no release attestation. Known
model-quality failures remain recorded; host/tool/source admission, complete
byte bounds and cancellation fences apply.

1. **Development:** deterministic production boundaries and unrelated features
   continue. No answer-quality evidence is required.
2. **Capability:** local answers are available with the on-device label. A
   materially changed runtime contract, request bound, cancellation or identity
   check must pass its maintained deterministic checks before release.
3. **Release candidate:** an RC records the answer-quality results it has; they
   are reported, not used to withhold the labelled local answers.

Environment evidence never grants installation, process, network, clipboard,
audio or tool authority. Each consequential trial retains its own approval and
ownership boundary.

### Implementation Is Not Model Qualification

Do not require an Ollama candidate to pass live answer-quality tests before
implementing, testing, publishing or merging Kora features. Validate host
behavior through its maintained deterministic contracts and platform seams;
investigate a genuine Kora request, authority or lifecycle defect separately
from a model's failure to follow an instruction.

Answer-quality failures are tracked and the answers stay labelled; there is no
automatic remote fallback. This distinction neither waives maintained Kora
checks nor converts a failed model test into a pass.

## Outcomes and Their Consequences

| Outcome | Engineering consequence |
|---|---|
| Pinned 0.35.1/qwen3:1.7b failed automated quality gates | Answers stay available and labelled; do not spend operator time on semantic scoring or hardware qualification |
| 0.40.2 comparison failed automated quality gates | Do not change the production pin to this version |
| Exact request/response, pinned identity, cancellation and timeout behavior have maintained production tests | Continue provider-neutral and replacement-candidate development under normal CI |
| Advertised model context, physical server cessation and independently blocked egress were not qualified | Reassess only for a future candidate that first passes automated quality gates |
| No candidate passes the quality gates | Local answers are labelled for the user to check; quality remains tracked, not a feature-development blocker |

## Future Candidate Gate

A proposed replacement must:

1. define exact runtime/model/options and licence/installation ownership;
2. pass automated expected-answer, authority, unavailable-path and recovery
   gates before human review;
3. establish the effective prompt/output envelope and explicit oversize
   behavior;
4. pass repeated cancellation/timeout/late-output recovery;
5. meet pre-agreed reference-hardware latency/resource budgets; and
6. prove offline success under independently attributable egress denial if an
   offline profile is claimed.

Use the retained
[experiment procedure](../experiments/r02-local-inference-proof/README.md#outstanding-testing-checklist)
only after a materially changed candidate is selected for a quality claim. Do
not repeat it for the rejected candidates.

## Platform Boundary Gate

Shared domain, policy, task, skill and configuration code remains portable.
Windows runtime/process/device mechanisms stay in Windows integration and
composition. Missing, malformed or changed runtime/model identity fails closed.

## Native Tool-Message Transport Boundary

The Windows [native transport](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.cs)
implements the portable [IModelToolTransport](../src/Kora.Core/Dependencies/IModelToolTransport.cs)
seam for native Ollama `api/chat` messages. Desktop [composition](../src/Kora/Program.cs)
no longer registers a legacy fallback reasoner. Unmatched requests outside the
session route reject immediately, without sending anything
([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).
Bootstrap readiness cannot bypass exact host/session/task admission. Transport
implementation is not candidate acceptance, qualification evidence, permission
to start a server, or permission to install/download/select another model.

Buffered and streaming tool-free requests use community-maintained `OllamaSharp` 5.5.2 through
MEAI `IChatClient` for request serialization and typed response projection
([implementation](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.Sdk.cs)).
The [host request gate](../src/Kora.Windows/Dependencies/OllamaSdkRequestHandler.cs)
admits one fixed-endpoint request with the exact implemented thinking choice and no tools,
inherited headers or unapproved options. Kora adds `truncate=false`/`shift=false`
because the package does not expose them. Both SDK and native paths share
byte charging, exact runtime/model metadata checks and the final process-use
recheck. Raw response policy is validated before SDK decoding; typed text must
match exactly. Provider failures do not retry or fall back. The host awaits
physical stream disposal before success and quarantines release failures.
Streaming uses SDK NDJSON decoding and text projection behind an
[owned raw stream guard](../src/Kora.Windows/Dependencies/OllamaAnswerStream.cs).
The guard binds physical reads to host cancellation even when the SDK omits
read cancellation, enforces cumulative raw limits and a unique normal terminal,
and requires physical EOF. SDK synchronous disposal only releases its borrowed
view; the host awaits actual asynchronous source disposal and then revalidates
authority before final success. No synthetic provider response is reconstructed.
Tool/clarification continuations use SDK-native `ChatRequest`/`Message` types
and `ChatAsync`, rather than the package's lossy MEAI tool mapper. The SDK owns
request serialization and typed response decoding. Kora retains inert exact
Core schemas, validates the entire raw batch before SDK projection, and
requires canonical agreement. The final gate supplies the admitted native
`tool_call_id` missing from the SDK message type. Observation calls without
provider IDs stay without IDs on the wire; native `ask_user` retains its
existing canonical question-correlation behavior. Exact results remain
native tool content, not wrapped result objects. Host tools/questions,
continuation and replay/authority policy remain host-owned, without SDK
automatic function invocation
([compatibility rationale](Runtime_Provider_Feasibility.md#rt1-net-outcome-selected-source-built-profile-passes)).

Ordinary local InteractiveConversation uses context version 2: ordered tool IDs
and a digest of every canonical descriptor field replace duplicated descriptor
metadata. The reader reconstructs the exact admitted catalogue and rejects
changed order, count, version or metadata; legacy full-descriptor contexts remain
readable. The digest is integrity binding, never permission
([serializer](../src/Kora.Core/Dependencies/ModelContextEnvelope.cs),
[reader and regressions](../tests/Kora.Core.UnitTests/Dependencies/ModelToolProtocolTests.ReadOnlyQuestions.cs)).
Complete policy, original input, evidence, constraints and native schemas remain.
JSON-only encoding and compact repeated policy prose reduce framing overhead;
after the ordinary question is spent, its response format becomes the existing
answer-only schema
([native projection](../src/Kora.Windows/Dependencies/OllamaChatMessages.cs),
[final request gate](../src/Kora.Windows/Dependencies/OllamaSdkRequestHandler.cs)).
Output/call/round/evidence/deadline ceilings are unchanged. Since the screen tools
joined the conversation catalogue, ordinary conversation turns have a 64 KiB
cumulative input budget while each physical request keeps the 32 KiB bound
([decision](Decision_Register.md#permission-gated-screen-capture-and-system-inventory---2026-11-28),
[budget](../src/Kora.Core/Dependencies/ModelToolProtocol.InputBudget.cs)); other
local modes keep the cumulative 32 KiB cap. Every request charges at least the larger of its physical and
canonical bytes; oversized complete turns fail rather than truncate or enlarge
the budget. Successful bounded clarification/observation/final regressions do
not promise every maximum-length input or serial sequence fits
([charge owner](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.cs),
[physical-path regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.IndependentQuestions.cs)).
An ordinary local turn uses check-ins even when it offers `ask_user`. Offering a
question must not expire an unrelated final answer. A question still requires
its original unexpired admission, and dedicated clarification requests keep
their fixed limits. Turn-owned permission waits pause the turn clocks
([deadline contract](User_Configuration.md#delivered-future-ordinary-conversation-deadline)).

Ordinary Claude InteractiveConversation uses the versioned hosted-history policy
with the same bounded serial question/observation loop. Its native first USER
frame preserves the unchanged original request, all selected evidence,
constraints, mode and output bound. System policy and tool schemas remain in
their separately validated native fields rather than being duplicated inside
that USER frame; legacy None-mode history retains its complete envelope
([shared framing](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs),
[native projection](../src/Kora.Windows/Dependencies/ClaudeToolMessages.cs),
[final gate](../src/Kora.Windows/Dependencies/ClaudeSdkRequestHandler.cs)).
Preparation measures both actual SDK Count Tokens and Messages bodies locally,
including question and observation declarations even with no selected history.
The history owner reserves three initial framing charges before admitting
older whole sources. Continuation text and actual count/message bodies still
consume the unchanged cumulative budget; this reservation does not guarantee
every allowed answer length or call sequence fits
([preparation](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.HistoryInput.cs),
[selection](../src/Kora.Application/Hosting/SessionConversationService.HostedHistory.cs),
[exact-byte regression](../tests/Kora.Windows.IntegrationTests/Dependencies/ClaudeMessagesRuntimeTests.Observations.cs)).

The catalogue parser accepts typed optional `capabilities`, `context_length`,
`embedding_length` and `runner` observations from current Ollama metadata.
For ordinary interactive chat the complete policy and advertised tools can
exceed a 4,096-token runner even for a short question. After checking the
selected model's digest, Kora requests `options.num_ctx` of 8,192 tokens or
the smaller positive `details.context_length` on that entry. An absent limit
leaves the runtime default unchanged. The option is per request, not a saved
preference. The final frame still counts against the same byte budgets.
These observations cannot expand the host-owned tool set, guarantee a usable
context envelope, select a runner or qualify a profile. Malformed, duplicate
or unknown fields and changed model/runtime identities still fail closed.
Turn-time and admission probes share SDK `GetVersionAsync` and
`ListLocalModelsAsync` behind an
[exact read-only metadata gate](../src/Kora.Windows/Dependencies/OllamaSdkMetadata.cs).
The host retains bounded physical reads, strict raw validation and asynchronous
release before SDK decoding. Typed version/digest must match the admitted
profile. The unused SDK date property is excluded from decoding to preserve
the existing uninterpreted optional `modified_at` string contract. There is
no automatic model selection, retry or broader discovery.
Native responses also accept the nonnegative `prompt_eval_cached_count`
observation without changing canonical input/output usage semantics or
inferring a billing, context-capacity or qualification claim.

Every native chat request explicitly sends `truncate=false` and `shift=false`.
The native API otherwise permits input truncation and rolling context by
default, which can discard reviewed evidence even when the complete request
fits Kora's byte budget. Context overflow must fail rather than produce an
answer from silently reduced context. A native HTTP error remains Unavailable,
without a final answer, automatic retry or hosted fallback; the same controls
apply to normal completion, streaming and tool continuation. A context error
after provisional stream text cannot become a successful final response.

The [context-budget regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaToolTransportTests.Budget.cs)
simulate native input/rolling-context overflow on normal and streaming paths.
They reject success and publication after an initial native rejection and
verify that the failed conversation cannot dispatch another request. The
[stream regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaToolTransportTests.Streaming.cs)
also reject a native context error after provisional text. These are
deterministic transport checks, not proof of an installed runtime's effective
token envelope.
Exact-profile qualification must still verify that the runtime honors both
controls. This repair neither explains the earlier small-fixture failures nor
accepts any rejected candidate.

Desktop composition now uses a [fresh runtime resolver](../src/Kora.Windows/Dependencies/WindowsOllamaRuntimeResolver.cs)
for the local capability catalogue and exact-profile registration. It consumes
a [model receipt](../src/Kora.Windows/Dependencies/WindowsOllamaModelReceipt.cs) issued by the
[model source](../src/Kora.Windows/Dependencies/WindowsOllamaModelSource.cs) after it confirms the running
installed runtime and that the chosen model is installed, never from model/provider text. The receipt
pins one account/catalogue/model/reasoning/context tuple, runtime version, model
digest, process ID/start/executable/hash, validity interval and revocation.
its trusted issuer must retain the immutable receipt instance while current and
revoke it before replacement. The implemented `default` and `off` thinking
choices and provider-managed `bounded` context control can be offered; this is not a claim
about a model's native context capacity.

Ordinary InteractiveConversation sends no `think` field for Model default.
The native server chooses its supported default, including no thinking for a
nonthinking model. Off remains literal false and rejects nonempty reasoning;
unknown choices and default in strict nonordinary profiles fail before sending.
Reasoning stays a separate validated native field. The complete physical
response and every replayed native continuation consume the existing budgets.
Tool and question reasoning is retained only in the same exact turn's volatile
Windows buffers and retired with that turn; final answer/history/speech and
diagnostic/audit pipelines receive no reasoning field. Exhausted budgets or an
empty final answer fail honestly without changing model availability or retrying.

Each observation rechecks the authorized process with the Windows identity and
fixed loopback ownership checks. Each admitted turn resolves the same exact
receipt again, creates a new [turn-owned adapter](../src/Kora/OllamaModelTurnAdapter.cs)
and revocable endpoint binding, and runs the existing bounded engine. Cancellation,
receipt revocation and termination close that binding; the host retains
its existing task, original-channel, tool, result and physical-quiescence fences.
The native transport independently rechecks runtime version and selected model
digest before chat dispatch, rejects redirects and never chooses another endpoint.

**Local answers are available.** The [model source](../src/Kora.Windows/Dependencies/WindowsOllamaModelSource.cs)
finds the one running runtime started from the installed executable through the
[runtime observation](../src/Kora.Windows/Dependencies/WindowsOllamaRuntimeObservation.cs) (executable hash,
process ID/start, Windows account/session and fixed `127.0.0.1:11434` listener ownership), reads its version and
installed models, and issues a one-hour receipt whose on-device catalogue lists each installed model (at most 64)
under its exact installed name. The model that answers is the one chosen through
[per-provider model selection](Decision_Register.md#per-provider-model-selection---2026-12-04-d11): the on-device
default model or the chat's model picker. A chosen model that is no longer installed is unavailable, never replaced.
The receipt stays the same instance while it remains current, is revoked when the runtime, version, installed
models, digests or account change, and is replaced shortly before expiry while the old one lapses for running work.
It never starts Ollama, downloads a model, initiates authentication or falls back to hosted inference.
Each [process check](../src/Kora.Windows/Dependencies/WindowsOllamaToolProcessObservation.cs)
reads the executable in sequential chunks of up to 256 KiB into a pooled buffer.
It feeds every byte through EOF into a fresh SHA-256 hash, clears the buffer
on return and rechecks listener ownership and process lifetime before issuing
an identity. No stream or digest proof is reused across checks.
`IModelTurnAdmission` and `IModelTurnExecution` resolve the same host singleton.
That host supplies the live continuation guard around each exchange/tool and
retains the session consumer's current-source fence; native composition does
not call the engine's deliberately refused unguarded entry.

### Qualification authority and governed admission

Removed 2026-12-04 with the [Development Preview](Decision_Register.md#development-preview-removed---2026-12-04).
The release attestation, bundled authority, admission broker, review workflow and saved admission choice no longer
exist. [Model source regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaModelSourceTests.cs)
cover the receipt lifecycle with fake runtime observations; they are implementation evidence, not a working
installed runtime.

Deterministic [resolver tests](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaRuntimeResolverTests.cs)
cover missing/stale/revoked evidence, unknown installation, dead or changed
processes, exact tuple matching, cancellation and binding revocation. The
[retained-answer integration tests](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaToolTransportTests.RetainedAnswer.cs)
use fake HTTP and process observations through the real resolver, composition
adapter, model host, six-action registry and SQLite conversation service. They
retain a genuine bounded answer for separately admitted text/ActivatedVoice
requests and suppress a cancelled late answer while awaiting quiescence.
They do not execute an installed Ollama/model, validate physical containment,
qualify a profile or prove user-visible backend availability.

### Explicit native Ollama live evaluation

Removed 2026-12-04. Local answers no longer need a separate evaluation review; see
[the local answer source](#qualification-authority-and-governed-admission) and the
[user instructions](../docs/settings.md#models).

### Shared execution seam for original-request consumers

Voice requests, clipboard explanation, file answers and web summaries consume
the same [admission port](../src/Kora.Application/Dependencies/IModelTurnAdmission.cs)
and [execution port](../src/Kora.Application/Dependencies/IModelTurnExecution.cs)
on one host. Their owning workflows supply the original host request/activity,
exact admitted session/task, immutable [context envelope](../src/Kora.Core/Dependencies/ModelContextEnvelope.cs)
and current-source fences. These ports do not infer a session or authorize a source.
No consumer may route around qualification, relabel its origin as native input,
or use transport correlation as host authority.

For a source-qualified **local, tool-free** turn, the owning request/task bridge
constructs the [immutable envelope](../src/Kora.Core/Dependencies/ModelContextEnvelope.cs)
with the explicit final argument `toolMode: ModelToolMode.None` and calls
`AdmitAsync(ModelTurnChoice.Local, envelope, null, token)`. It then passes the
issued turn to `IModelTurnExecution.RunAsync(turn, admitted, token, validateSource)`
under the same live original host activity. The bridge owns durable task intent,
terminal task/audit receipts and source eligibility; these APIs do not save a
conversation body or create source/session/task admission.

The existing [clipboard context factory](../src/Kora.Core/Context/ClipboardExplanationContext.cs)
selects `ModelToolMode.None`; its [workflow](../src/Kora.Application/Context/ClipboardExplanationWorkflow.cs)
supplies the current immutable source fence through the same execution port.
This wiring does not replace source-use policy or independently enable clipboard explanation:
the production [source-use policy](../src/Kora.Application/Context/ClipboardPermissionSourceUsePolicy.cs)
consumes real session permission admission and revalidates the exact source permission.
It does not classify clipboard content; source consent and model qualification remain independent gates.

The execution port attaches the consumer's supplemental source-current/revocation
predicate and optional asynchronous exact-source validator to the single-use
turn; another call cannot replace that binding. The
[host](../src/Kora.Application/Dependencies/ModelTurnHost.cs) rechecks around
asynchronous source/profile/workspace reads, immediately before adapter dispatch,
on each continuation/tool boundary and after output. The predicate is not
request/session/task/tool authority and cannot retarget the captured envelope.
[Deterministic source-fence tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.SourceAdmission.cs)
cover revocation during awaited reads/provider output, continuation/handler
boundaries, cancelled late output and missing durable task authority, without
persisting a source in conversations.

After awaiting its run attempt, the owner uses
`IModelTurnExecution.WaitForQuiescenceAsync(cancellationToken)` before releasing
owned volatile source/runtime resources. The [host wait](../src/Kora.Application/Dependencies/ModelTurnHost.Execution.cs)
observes the same physical completion gate held by cancelled/noncooperative
adapter work, including late faults; cancelling only this wait cannot cancel the
provider, release the gate or claim quiescence. Use a cleanup token independent
of the cancelled request when cleanup must await termination. The observation
grants no admission, prevents no future turn and is not a successful task receipt.
Post-dispatch cancellation/timeout remains Unknown task certainty under the
existing task invariant; do not wait by replaying or disposing the shared host.

[ModelToolMode.None](../src/Kora.Core/Dependencies/ModelToolMode.cs) fixes the
complete canonical catalogue to empty and rejects all tool history. Missing,
unknown or mismatched wire mode/catalogue fails closed; text instructions alone
never disable tools. The [SDK request mapping](../src/Kora.Windows/Dependencies/OllamaChatMessages.cs)
omits the `tools` field, and [transport](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.cs)
rejects unsolicited tool calls. The [bounded adapter](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.cs)
refuses tool-call messages before callback dispatch, including fake transports.
The [host](../src/Kora.Application/Dependencies/ModelTurnHost.cs) independently
refuses every tool callback and suppresses an adapter's claimed answer after
a forbidden attempt (`Denied / ToolUseNotPermitted`). Existing default
`ReadOnly` turns retain their six-tool behaviour. Qualification, exact local
selection, byte/deadline limits and cancellation/quiescence fences still apply.
The [complete-envelope/request tests](../tests/Kora.Core.UnitTests/Dependencies/ModelToolProtocolTests.ToolFree.cs)
measure exact 32,768-byte success and one-byte overflow in both modes with
source evidence preserved; [native budget tests](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaToolTransportTests.Budget.cs)
also enforce the complete provider frame before HTTP without restoring tool declarations.

The [retained native conversation workflow](../src/Kora.Application/Hosting/SessionConversationService.Execution.cs)
owns its existing original USER/dispatch/terminal transaction and exact readback;
it is not a generic voice or selected-source context broker. Source-policy owners
retain source consent, classification, provenance and expiry. The
[host continuation validator](../src/Kora.Application/Dependencies/ModelTurnHost.cs)
rechecks live session-profile authority and the captured tuple's catalogue and
installation around exchanges and tool callbacks. Later preference edits still
affect later turns, not the captured tuple. Deterministic
[integrated execution tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.IntegratedExecution.cs)
cover retained original input through the real bounded loop and registry, plus
authority loss before and after a tool; this is not provider qualification.

Compatible operations already owned by the bounded model adapter use
[`ChatClientAgent` with MEAI function continuation](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.AgentFramework.cs).
Each invocation creates one volatile package session; no package persistence,
source discovery, nested agent or new authority is configured. The
[typed chat bridge](../src/Kora.Application/Dependencies/AgentFrameworkModelChatClient.cs)
keeps the original immutable context, exact reviewed tool descriptors and call
IDs. It validates complete batches before any callback and checks package
history against the canonical host exchange history. This includes existing
Ollama modes and Claude observation, explicit hosted clarification and ordinary
hosted-history conversation consumers. Native Copilot runtime composition
remains unchanged in this increment
([Claude adapter](../src/Kora.Application/Dependencies/ClaudeModelTurnAdapter.cs)).
The package invokes an already issued host question through an internal
function, without adding transport tool authority. Original non-tool question
answers remain USER data; native question calls retain their exact correlation.
Local tool-free streaming retains validated provisional prefixes and physically
joined publication; Version-1 constrained reviewed skill turns remain buffered.
Kora retains all
continuation admission, serial call/round/physical-and-logical byte charges,
token accounting, the profile deadline and actual transport/callback joins.
Already-consented instruction and shared-skill evidence stays inert LocalOnly
context. No native MAF skill provider, discovery tools, replacement skill engine
or second continuation around native Copilot is introduced. These
[deterministic package regressions](../tests/Kora.Application.UnitTests/Dependencies/AgentFrameworkExecutionTests.cs)
do not qualify a model or enable concurrent execution.

**Turn clock.** Every admitted turn owns a [ModelTurnLifetime](../src/Kora.Core/Dependencies/ModelTurnLifetime.cs).
Ordinary conversation turns use check-ins instead of whole-turn limits
([decision](Decision_Register.md#turn-lifetime-check-ins---2026-11-28)): the
15-second local context, host runtime, bounded-adapter and
[native transport](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.cs)
conversation deadlines no longer end them. Other turns keep those fixed limits,
measured in active time: an open permission card is a host wait that pauses the
context expiry, [runtime deadline](../src/Kora.Core/Dependencies/ModelTurnDeadline.cs),
adapter deadline and transport deadline until it is decided. The ambient
lifetime is matched to the exact host request and is timing policy only; it
confers no session, tool or egress authority. Qualification and catalogue
evidence windows remain independent gates and are not paused.

A future enablement owner must supply an exact, unexpired host-created binding
for the admitted provenance and complete account/catalogue/model/options
profile. The buffered ordinary native profile fixes `stream=false` and omits
`think` for Model default; explicit Off and strict nonordinary profiles retain
`think=false`. Those settings and the server's context behavior must match its
qualified profile rather than silently overriding a different selection.
The binding's live fence covers original session, generation, control, privacy,
qualification and resource ownership. The host revokes its binding at turn
closure; revocation/caller cancellation also releases idle continuation data.
Terminal completion and disposal release the retained volatile context.
Provider/user/tool data cannot construct
that fence or supply an endpoint, headers, credentials or an account.

Only `http://127.0.0.1:11434` is addressed. Before metadata and chat dispatch,
and after receiving an answer, Windows checks the expected PID, creation time,
current user/session, executable path/hash and exact IPv4 loopback listener.
The binding must come from the host's admitted process-ownership receipt;
same-user identity or endpoint discovery alone is not ownership.
Version and selected model digest are checked through bounded metadata reads;
missing, inaccessible, changed or ambiguous identity is a terminal refusal,
not discovery or a substitute model. The HTTP client disables proxies,
redirects, cookies, ambient credentials and decompression, and is owned by the
transport. No process is started, killed or installed by this path.

The entire native request, including framing, tool declarations and serial
history, obeys the Core input limit both individually and cumulatively.
Protocol revision 2 supplies the host's remaining `ModelToolRequest.Budget`.
Before any HTTP send, the greater of the native body and complete canonical
request must fit that remaining input budget. Every successful reply echoes
the host provenance and carries actual `ModelToolUsage`: input is the greater
of those complete request sizes; output is the greater of the entire raw
assistant response and its canonical message size. Missing/stub counters are
not a successful integration.

Declared-length and unknown-length responses are bounded by the remaining
output budget before parsing, not just the global maximum; the canonical
assistant charge must also fit before any call is returned. Assistant charges
plus canonical host tool-result messages obey the cumulative Core output
limit. The Application engine already charges each canonical tool result
once; the transport does not report it again as response usage. Native
tool-result framing remains part of the complete outbound request charge.
Metadata observations are separately bounded by the same remaining raw
response limit and are not model/tool messages. Oversize, partial, malformed UTF-8/Unicode,
unknown/duplicate fields, wrong roles/model/IDs/order and abnormal termination
never produce a partial answer. The fully validated native message is mapped
through the authoritative Core parser before any tool call can be returned.
Only the six read-only catalogue actions are declared; the Application
callback, not this transport or provider output, owns their dispatch.

Native calls without an ID receive a turn-local round/index correlation ID.
Explicit provider IDs are validated correlation only. Native assistant
messages are replayed exactly in order; host results use the `tool` role,
exact tool name and result bytes as inert content, with `tool_call_id` only
when the native call supplied an ID. Results are never promoted to system
instructions or caller identity. Prior exchanges cannot be replaced or
replayed as new invocations.

Cancellation, revocation, expiry, failed HTTP and deadline completion have
typed terminal outcomes without retries or fallback. Cancellation/disposal
waits for actual owned HTTP/read work to terminate, including a
non-cooperative platform fake, before disposing the client. Failed stream,
response or client release permanently closes that transport: no answer or
continuation can establish successful release, and repeated disposal remains
faulted with the resource failure retained. Buffered and streamed paths share
this boundary ([transport](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.cs),
[deterministic disposal regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaToolTransportTests.Disposal.cs)).
Closing HTTP is
not proof that a server's model computation physically stopped; actual-runtime
cessation and enablement qualification remain separate and unclaimed.
Maintained tests use fake HTTP, process observations and in-memory listener
tables only; they do not contact a model/server, invoke Windows process
observation, install software or establish runtime qualification.

## Deliberate volatile local context turns

Clipboard, selected-file and fetched-web consumers share [LocalContextTurnWorkflow](../src/Kora.Application/Dependencies/LocalContextTurnWorkflow.cs), not source-specific request/task bridges.
Source workflows retain exact immutable review, fresh source validation, provenance, citations and retirement policy.
Their eligibility fence stays attached across queued work, model callbacks and final disclosure.

The shared bridge does not detect secrets/sensitive content or approve source use.
Each consumer must obtain an affirmative source-specific sensitivity/source-use decision before constructing any envelope or evidence.
Preview permission, a freshness callback, durable task ownership and `LocalOnly` disclosure are not substitutes for that decision.
Missing or unknown source policy remains explicitly unavailable; the shared runner has no permissive source-policy default.

The file consumer's required pre-context secret/sensitive-content detection production contract is currently missing.
Its file-owned policy seam therefore remains unavailable in production; deterministic allow/deny fakes demonstrate behavior only and do not qualify real source use.
That is a concrete file-feature readiness boundary, separate from successful shared lifecycle tests and from model runtime qualification. No generic detector is implemented or claimed here.

Web's [policy contract](../src/Kora.Core/Network/IWebResultModelUsePolicy.cs) is implemented by [LocalSourceUsePolicy](../src/Kora.Application/Context/LocalSourceUsePolicy.cs), which evaluates source content and provenance through the [shared risk policy](../src/Kora.Core/Context/LocalSourceRiskPolicy.cs) before durable admission or context construction.
Detected risk is denied; incomplete or unsupported classification remains unavailable. Retrieval consent does not replace this decision.

Tools and other Core-only consumers use a two-phase host contract, without referencing Application:

```csharp
// IModelContextRunner: no source envelope or body is accepted during durable admission.
Task<ModelContextAdmission> AdmitAsync(
    LocalContextSessionTarget target,
    Func<bool> sourceCurrent,
    CancellationToken token,
    Func<CancellationToken, Task>? validateSource = null);

// IAdmittedModelContextTurn: construct the envelope only after receiving this real host lease.
Task<LocalContextTurnReceipt> RunAsync(
    ModelContextEnvelope context,
    CancellationToken token);
```

The caller reviews either an exact active session generation or a fresh exact session identity using [LocalContextSessionTarget](../src/Kora.Core/Dependencies/LocalContextSessionTarget.cs).
For a volatile source/fetch request, use `ReviewedFresh(sourceRequest, reviewedDurableRequest)` or `Existing(sourceRequest, reviewedDurableRequest, generation)`.
The source request is lineage only: its transient session/task cannot establish durable ownership or be rebound into a new envelope.
Distinct reviewed target requests must preserve original origin and use distinct request/task identities; no target is silently selected by the runner.
Fresh creation is explicitly disclosed as `Local context`; a missing, changed or unavailable existing target never silently creates or selects another session.
Original local UI or activated-voice origin is preserved, not relabelled.

The source workflow first calls [IModelContextRunner.AdmitAsync](../src/Kora.Core/Dependencies/IModelContextRunner.cs) under its exact original live source-input request.
The host creates/resolves the genuine active session, commits intent and typed source dispatch, and verifies current-source/generation/task readback before issuing [IAdmittedModelContextTurn](../src/Kora.Core/Dependencies/IAdmittedModelContextTurn.cs).
Only then does the consumer construct the complete existing envelope and evidence using `turn.Request`. Proposed reviewed target identifiers are not admission authority.
An admission failure returns `ModelContextAdmission.Rejection`, not a substitute task, model or answer.
The durable operation/audit has a causal activity link to the original source input, not fabricated source-session ownership.

The caller owns the lease with `await using`, and invokes its `RunAsync` once under the same original source-input request.
The lease retains the original host, call/privacy/control-revision, cancellation and source fences; the second phase cannot supply replacement eligibility or authority.
Idle cancellation and abandoned-lease disposal close the actual task without model work. Disposal awaits terminal evidence and physical resource quiescence, and `Completion` exposes the truthful receipt.
The former envelope-first Application entry point is removed, not retained as an alternate bridge.

The shared workflow uses real named-session creation and durable control intent/dispatch/terminal records.
It never retains source text, the prompt or model answer as a conversation, draft, history body or diagnostic value.
Only host identities and lifecycle receipts are durable. Trusted `model.context.local` requested and terminal audits are content-free.
A target is single-use, including cancellation or uncertainty; no automatic retry is authorized.

[ILocalContextTaskStore](../src/Kora.Core/Storage/ILocalContextTaskStore.cs) commits exact-generation dispatch and its source-classification receipt in one existing authority-ledger transaction.
SQLite resolves `local-context` ownership only from that typed, hash-validated authority audit and the current host-run task binding.
An arbitrary diagnostic/audit lookalike or an ordinary unclassified control intent is not a current model source. No new body store or schema is introduced.

[ModelContextEnvelope](../src/Kora.Core/Dependencies/ModelContextEnvelope.cs) remains the sole input policy and serialization authority.
Context consumers require `ModelToolMode.None`, nonempty exact-request evidence and `LocalOnly` disclosure. The envelope emits an empty canonical tool catalogue.
The host refuses any tool callback for that envelope and rejects an attempted proposal even if the adapter later returns an answer. Action, grant and question outputs remain invalid.

The local choice uses existing model admission and does not confer model qualification or hosted egress.
The [protocol](../src/Kora.Core/Dependencies/ModelToolProtocol.Context.cs) and [SDK mapping](../src/Kora.Windows/Dependencies/OllamaChatMessages.cs) support the empty tool catalogue; unsupported transports refuse rather than substituting the normal catalogue.
Production profiles remain unavailable until separately qualified. Synthetic success at the model seam is not runtime or containment evidence.

Cancellation closes source authority immediately, but terminal task recording and disposal wait for actual adapter quiescence.
A dispatched cancelled/timed-out task uses durable `Unknown`, not a false claim of unstarted work.
Receipt/audit uncertainty suppresses the answer and holds further admission; inspect the exact existing task rather than replaying it.
The workflow rechecks source, privacy/control and exact active session generation after terminal audit delivery before returning an answer.
Revocation during that delivery suppresses disclosure and records the revised denied/cancelled audit outcome while preserving the already committed task receipt.

Deterministic evidence:

- [Application lifecycle tests](../tests/Kora.Application.UnitTests/Dependencies/LocalContextTurnWorkflowTests.cs).
- [Two-phase admission and abandonment tests](../tests/Kora.Application.UnitTests/Dependencies/LocalContextTurnWorkflowTests.Admission.cs).
- [Audit-delivery and final cancellation tests](../tests/Kora.Application.UnitTests/Dependencies/LocalContextTurnWorkflowTests.AuditDelivery.cs).
- [Envelope policy tests](../tests/Kora.Core.UnitTests/Dependencies/ModelContextEnvelopeToolPolicyTests.cs).
- [Private SQLite ownership/non-persistence tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteLocalContextTurnTests.cs).

No hardware, real-provider, installed-native, offline or containment trial is required or claimed by this implementation slice.
