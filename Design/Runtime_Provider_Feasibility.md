# Runtime and Provider Feasibility: R02 Outcomes and Next Gates

Status: evidence-backed technical direction; production runtime/provider
selection and D-001/D-004 closure remain open.
Historical Node, [actual .NET RT1](../experiments/r02-dotnet-control-proof/README.md)
and [RT2 lifecycle](../experiments/r02-runtime-lifecycle-proof/EVIDENCE.md)
profiles remain distinct from the maintained adapters below.

Related: [Architecture](Architecture.md#hosted-service-integration-proof),
[Decision Register](Decision_Register.md#r02-runtimeprovider-feasibility-outcomes),
[Roadmap](Implementation_Roadmap.md#r02-runtimeprovider-follow-up-gates),
[Security](Security_Data_Flows.md#runtime-egress-enforcement),
[Management Envelope](Work_Management.md#management-operating-envelope-and-degraded-mode).

## Historical Node Baseline and Interpretation

The [runnable experiment](../experiments/r02-runtime-proof/README.md) exercised
the actual Node Copilot SDK 1.0.16, bundled runtime 1.0.90/protocol 3 and
synthetic HTTP/SSE loopback providers. Sixteen focused tests passed; the
[capability matrix](../experiments/r02-runtime-proof/evidence/results.json)
records 13 PASS, 1 FAIL and 3 BLOCKED outcomes. Passing tests include verifying
an expected unsupported approach; they do not mean Gate 0 passed.

The hook-only FAIL disposes of that integration option; it is not a
requirement to make a rejected architecture pass. The path forward is the
final-request-gated profile, for which the remaining required evidence must
pass. Keep the historical failure intact and record acceptance for the
selected profile separately, rather than hiding it or treating the original
experiment's aggregate nonzero exit as a permanent veto on all Copilot use.

| Observation | Technical outcome / required change |
|---|---|
| Initial context and successful tool results were filtered before HTTP; denied-tool effects and denied markers forwarded were zero. | Retain host proposal/tool gates and initial-context selection. Treat these as measured paths, not complete SDK mediation. |
| Success post-tool hooks do not receive failed results; failure hooks cannot replace the failure payload. | Reject hook-only integration. Sanitize every host result status and require a final gate over the complete serialized model request before any send. |
| Supported experimental request handler blocked the unsafe failed-result continuation. | Continue with this control-point architecture, conditional on equivalent pinned .NET evidence. Do not patch private SDK internals. |
| Three SDK retry attempts occurred despite the error-abort hook; all were blocked by the final gate. | Enforce no automatic management retry at the dispatch/request boundary, not through an error-hook setting alone. |
| Empty mode disabled advertised built-ins/discovery; volatile session FS avoided observed context persistence. Runtime initialization still wrote PowerShell startup metadata. | Use explicit minimal runtime configuration and host-owned storage. Prove all startup/session/auth/error/shutdown network and storage paths; an empty tool list is not process containment or no-write evidence. |
| Two blocked execution conversations and a manager on another endpoint remained independent; manager completed in 177 ms. | Preserve separate lane identities/context/tool sets. Verify the same topology in .NET and on the intended account/provider; this is not a production slot, quota or resource-lease proof. |
| Abort was acknowledged, but an already-admitted non-cooperative test tool completed later. | Cancellation closes new dispatch/egress and suppresses late presentation; admitted effects require observed receipts or Outcome Unknown. Never infer rollback, physical stop or replay safety from SDK acknowledgement. |
| Complete model JSON accepted at 32768 bytes and rejected at 32769; typed UTF-8 JSON accepted at 4096 and overflow rejected. Held inference returned deadline at 15011 ms. | Carry the host envelope to .NET, including protocol overhead and asynchronous deadline handling. Do not substitute token counts, character limits, provider timeout or truncated JSON. |
| No hosted account was approved; all-destination observation and .NET parity were not performed in the Node experiment. | Historical Node rows stay unchanged. The separate .NET RT1 outcome below does not prove RT2 or PV1; no approved provider, price ceiling, terms entitlement or production implementation follows from Node evidence. |

The numerical timings are single recorded observations, not reference-machine
SLO acceptance. No microphone, real model quality, worker containment,
protected deployment, encrypted Kora storage or local inference decision was
validated by this runtime branch.

## Implementation Direction

The [ordinary D13 admission](Acceptance_Criteria.md#ordinary-capability-admission---d13)
reuses these maintained SDK/host paths in every build; since 2026-12-04 there is
no Development Preview ([decision](Decision_Register.md#development-preview-removed---2026-12-04)).
Copilot uses the device-flow sign-in and verified-runtime discovery, and Claude
offers the native stored-key sign-in, in every build under the
[persistent provider sign-in decision](Decision_Register.md#persistent-provider-sign-in---2026-12-03).
No account is inferred from ambient sign-in and no sign-in proves all-path
lifecycle or production qualification.

### Qualification scope and maintained-test migration

Apply [I/E/Q](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy):
directly applicable checks gate implementation; exact runtime/account/profile
evidence gates exposure; integrated evidence gates the RC's enabled manifest.
Blocked RT2/PV1 is not a repository-wide implementation veto.

Maintained consumers now include the
[provider-neutral host](Model_Providers_Memory_And_Knowledge.md#delivered-r04-r08-host-controls---2026-10-09),
[shared bounded continuation engine](Internal_Model_Tools.md#bounded-provider-neutral-continuation-implementation---2026-10-20),
native Ollama transport, Copilot SDK boundary and native Claude profile.
Their source inclusion, shared limits and deterministic fake-backed tests do
not qualify production or establish equivalence to historical runtime proofs.

Migrate experiment assertions only against their actual maintained consumer,
with exact subject/assertion and mandatory failure-witness equivalence. Copied
helpers or equal numerical budgets do not replace final-request, transport,
retry, session-I/O, lifecycle, resource or account evidence. Retain the
rejected hook-only witness, unique native procedures and live shared consumers
until the [retirement conditions](Implementation_Roadmap.md#experiment-disposition-inventory)
are met. This cleanup retires no runtime experiment or qualification gate.

### Maintained external MCP SDK boundary

The Windows [external client](../src/Kora.Windows/Mcp/McpHttpConnection.Sdk.cs)
uses official `ModelContextProtocol.Core` 2.5.0 for initialization, correlation,
page requests, tools, resources and prompt retrieval. Core exposes
[typed connection operations](../src/Kora.Core/Mcp/IMcpConnection.cs);
Application no longer constructs external JSON-RPC requests or assigns IDs.
The private in-process Kora MCP projection retains its separate implementation.

The bounded private-server assessment against the same pinned SDK retains
[the stateless dispatcher](../src/Kora.Application/Mcp/KoraMcpServer.cs).
`McpServer.Create` requires an established `ITransport` session, `RunAsync`
and owned disposal; it is not a stateless request-to-response handler.
Replacing this private projection would add transport/session workers,
caller-context binding and shutdown coordination while still requiring raw
envelope admission, canonical schemas/receipts, preference/currentness checks
and complete response-byte bounds. SDK DTO serialization alone would be a
cosmetic facade, not removal of protocol infrastructure. No network listener,
external access or automatically executable tools are introduced.

The SDK does not own host authority. Original bounded response bytes pass
Core's strict parsers before SDK decoding; typed agreement checks return
the original schema/text/structured-JSON evidence and actual response-byte
charge. They do not reserialize SDK content to enforce wire limits. Native
reviews, effect mappings, source freshness, pagination/inventory bounds,
grants, audit and separate result-continuation consent remain host-owned.

The [request gate](../src/Kora.Windows/Mcp/McpSdkRequestHandler.cs) permits
one exact admitted request and the empty initialized notification. SDK
`Mcp-Method`/`Mcp-Name` headers must agree with the body and are not forwarded
physically. Unknown headers, extra parameters (including trace `_meta`),
automatic continuation, cancellation notifications and extra sends are
rejected before egress. Protocol `2025-06-18`, explicit Streamable HTTP,
no standalone GET, no session ownership/DELETE, zero reconnects and no OAuth,
sampling, roots or elicitation preserve the existing stateless JSON profile.
No SDK logger factory is supplied; Kora's evidence listener subscribes only
to its four named layer sources, not `Experimental.ModelContextProtocol`.
Do not enable SDK content-bearing diagnostics through a wildcard listener.
SDK completion is treated as unavailable, not inferred successful from the
completion task's status. Physical work and response disposal precede final
account/currentness checks and resource release.

The [SDK regressions](../tests/Kora.Windows.IntegrationTests/McpSdkTransportTests.cs)
exercise exact wire-byte thresholds, supplementary Unicode, raw hostility,
no retry/continuation, routing-header nondisclosure, cleanup-time authority
withdrawal and cancellation-ignoring physical work. These fake-backed
implementation checks do not qualify an account or enable an unavailable
profile; [the existing MCP restrictions](../docs/mcp-transport.md#supported-profile)
remain in force.

### Device-flow sign-in and runtime discovery - 2026-12-03

The [persistent provider sign-in decision](Decision_Register.md#persistent-provider-sign-in---2026-12-03)
supersedes the 2026-11-14 live-evaluation admission (path entry, SHA-256 review,
one-hour runtime approval and pasted login/token).

The [runtime locator](../src/Kora.Windows/Dependencies/CopilotRuntimeLocator.cs)
checks only the two fixed winget locations (`%LocalAppData%\GitHubCopilotCLI\copilot.exe`,
then the winget portable package folder), never PATH, environment overrides or a
user path. A candidate is admitted only on a fixed volume without reparse
ancestors, with cached Authenticode trust and leaf publisher exactly
`GitHub, Inc.` (no thumbprint pin, because Trusted Signing leaves rotate), and a
1.x product version at least the SDK's declared 1.0.129. It holds the file
read-only and allocates private runtime directories. Each resolution of an
unexpired approval checks the ancestors, reopens the path, compares its file ID
with the held handle and checks expiry again after I/O. The locator returns that
result without a second discovery pass; it never caches path checks across
resolutions. A failed check retires the approval before fresh discovery.
The SDK protocol handshake still gates first use. Missing, untrusted
or unsupported runtimes fail closed with install/update guidance and nothing is
executed during discovery.

The [account owner](../src/Kora.Windows/Dependencies/CopilotAccountBroker.cs)
runs the GitHub App device flow with the committed public client ID
(`KoraGitHubAppClientId` in `Directory.Build.props`; an absent or malformed
value keeps sign-in unavailable). It polls with GitHub's interval and
`slow_down` backoff, then confirms the account through the verified runtime
(`AuthenticateAsync` with `UseLoggedInUser=false`, host github.com) and reads the
eligible models before saving the `ghu_`/`ghr_` pair in Windows Credential
Manager. Device-flow tokens refresh without a client secret; Kora refreshes when
less than 30 minutes remain and never inside a running turn's lease. A definitive
refresh or authentication rejection removes the saved sign-in and requires
sign-in again; transient failures keep it. Stable account IDs and content-derived
catalogue revisions keep saved tuples across restart. Sign-in, refresh, use,
rejection and sign-out are audited without content. An `incorrect_client_credentials`
renewal response is not a definitive user rejection. The saved sign-in remains
in place until the user chooses **Sign in with GitHub** in Settings. That click
authorizes audited removal of only the exact refused grant, rechecked after
the audit request, followed by the normal device flow. Display, navigation
and transient failures never authorize removal. A code that expires during
the wait or poll cannot authorize setup; a new click requests a fresh code.
The stored subject is a reusable GitHub login, not an immutable user
ID. Neither that login nor the derived profile binding proves continuity for
a new authorization. Native device sign-in requires an empty credential slot;
it cannot replace a saved sign-in in place.

The [SDK 2.0.4 client](https://github.com/microsoft/copilot-sdk/blob/v2.0.4/dotnet/src/Client.cs#L2154-L2183)
reads the authenticated user's available models through `models.list`. Its
[policy object is optional](https://github.com/microsoft/copilot-sdk/blob/v2.0.4/dotnet/src/Generated/Rpc.cs#L18175-L18178);
when present, [state is required](https://github.com/microsoft/copilot-sdk/blob/v2.0.4/nodejs/src/generated/rpc.ts#L36575-L36583).
The [shared eligibility rule](../src/Kora.Windows/Dependencies/CopilotCatalogueModels.cs)
requires a positive context limit and either no SDK policy object or an explicit
`enabled` state. The .NET SDK represents both omitted and null policy objects
as null. An empty object, `disabled`, `unconfigured` and unknown states do
not qualify. Discovery and the fresh turn client use the same rule. Model
availability never grants hosted processing, session or transmission authority.

Registrations claim the explicit `UserSignedInCopilotAccount` gate alongside
final-request, account and integrated-host admission, never `AllPathLifecycle`.
Production qualification and Gate 0 remain open. There is no automatic install,
ambient sign-in, monetary cap, proven containment or general hosted fallback.
The [user guide](../docs/copilot-requests.md) owns the complete interaction.

Per the [in-app Copilot setup decision](Decision_Register.md#in-app-copilot-cli-setup-and-sign-in---2026-12-07),
the [CLI setup service](../src/Kora.Windows/Dependencies/CopilotCliSetupService.cs)
offers a user-confirmed, audited install or update from Settings and Readiness:
a fresh per-user `winget install --id GitHub.Copilot`, or the verified older
runtime's own `copilot update stable`. Either path re-runs the locator; nothing
newly written is trusted without the same signature and version checks. Sign-in
runs in place in Settings, Providers, accepts Enterprise Managed User logins
(`handle_shortcode`), and the
[account-setup boundary](../src/Kora.Windows/Dependencies/CopilotSetupRequestHandler.cs)
forwards only a read-only HTTPS `GET` of `/meta` or `/models` on a Copilot API
host. Every other runtime request, including all inference, is refused and logged
with only its method, host and failed check.

The SDK's model request handler is client-global. Both hosted answer paths
install it before authentication and model listing, not just for inference.
The [turn startup exception](Security_Data_Flows.md#copilot-turn-startup)
allows the same bounded metadata and catalogue reads for a user-initiated
turn only, then closes before the first model send. The
[plan-specific inference origins](Decision_Register.md#copilot-plan-specific-inference-origins---2026-12-30)
are separately approved for the two model POST paths. Neither approval
establishes live provider qualification.

### Explicit native Ollama live evaluation

Removed 2026-12-04. Local answers use the installed Ollama model chosen for the
on-device service with [per-provider model selection](Decision_Register.md#per-provider-model-selection---2026-12-04-d11)
and are labelled for the user to check; see
[Local Inference](Local_Inference.md#explicit-native-ollama-live-evaluation).

### Current Copilot SDK compatibility - 2026-11-25

The Windows boundary uses released `Microsoft.Copilot.SDK` **2.0.16**
(`Microsoft.Copilot` namespace), as pinned in
[central packages](../Directory.Packages.props). The obtained package's
`CopilotClient.MinProtocolVersion` is **4** and its packaged
`CopilotCliVersion` is **1.0.129**. This selects the SDK's runtime distribution asset;
using it as the minimum supported 1.x product version is Kora policy, not a
claim that the SDK rejects every older CLI. Keep the locator floor, boundary
tests and setup guidance aligned when the SDK changes. Its MIT nuspec identifies
`github/copilot-agent-runtime` commit
`ecf8083e4444723d3ae0452d5424effe97e0645c`. These are package metadata,
not proof that an installed executable is compatible, trusted or qualified,
or that any account/model is admitted. Historical protocol-3 evidence below
does not qualify these new bytes.

Both [account setup](../src/Kora.Windows/Dependencies/CopilotAccountBroker.cs)
and [turn execution](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.cs)
explicitly select `CopilotClientMode.Empty` and
`RuntimeConnection.ForSpawnedStdio`, never the SDK's default in-process runtime,
an attached server or a shared session. They use the exact host-approved
existing executable, an empty extra-argument list, explicit owned
`workingDirectory`/`baseDirectory` and `sessionIdleTimeoutSeconds: 0`.
The non-null replacement environment is
[restricted to reviewed operating-system paths](../src/Kora.Windows/Dependencies/CopilotExecutionEnvironment.cs),
not inherited credentials or ambient settings. The evaluation source supplies
only `SystemRoot`, `WINDIR`, `TEMP` and `TMP`; an explicitly empty dictionary
also remains empty, whereas the SDK's null environment would inherit.
The [Windows package reference](../src/Kora.Windows/Kora.Windows.csproj)
excludes `build;buildTransitive;contentFiles`, so SDK targets do not acquire a
runtime. No automatic downloader, installation or provider fallback is enabled.

The host still owns exact account/model/session and current-source admission,
immutable final-request review and physical send. Nested `GitHub` options
disable ambient login; `Models.RequestHandler` retains the final HTTP gate.
`CreateSessionOptions` explicitly denies native permissions, built-ins,
discovery, cross-session storage and unselected agents/skills. The only
selected-definition exception remains the separately reviewed single native
skill or tool-free agent described below. Volatile session storage keeps its
64-entry/262144-UTF-8-byte bounds, strict paths and explicit SQL/binary refusals
without disk fallback. Callback, send and runtime cancellation still require
physical join; no stop acknowledgment or cancelled await proves quiescence.

**Typed streaming limitation:** the 2.0.1 `AssistantMessageDeltaData` projects
`DeltaContent` and `MessageId`, not the legacy `ParentToolCallId`.
[`CopilotAnswerStream`](../src/Kora.Windows/Dependencies/CopilotAnswerStream.cs)
rejects nonempty event `AgentId` and foreign/missing message IDs, but cannot
independently inspect an unprojected legacy wire field. Do not equate this
typed check with the older tool-origin check or all-path runtime qualification.
Kora sets `GitHub.Capi.EnableWebSocketResponses=false` before session creation
so models that advertise WebSocket Responses use the reviewed HTTP path from
the outset. The final-request gate still rejects parent-agent requests and
WebSockets. An SDK send task that faults with a wrapped completion error or
session abort is treated as unknown unless the gate denied it before any model
call. The host joins the transport before recording the outcome and never
replays the request. Provisional prefixes remain volatile and must agree with the
validated final answer. Deterministic SDK-seam tests are implementation
evidence only. Compatible installed-runtime setup, current account/model
admission and every source/retention/transmission decision remain independent
([operation guide](../docs/copilot-requests.md#sign-in-with-github)).

### Buffered Copilot conversation tool bridge - implementation only

The [Windows tool-turn lease](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.Tools.cs) implements [the canonical host-loop contract](../src/Kora.Core/Dependencies/ICopilotToolTurnRuntime.cs) without sending at open. It buffers each physical response and holds the complete matched callback batch; only the next canonical host request can supply results. SDK callbacks execute no host tools.

For each interactive round, the [host bridge](../src/Kora.Application/Dependencies/AgentFrameworkModelChatClient.cs)
and the Windows transport independently [validate and serialize the request](../src/Kora.Core/Dependencies/ModelToolProtocol.cs).
Each uses its own final bytes, serializing again if the optional title policy is removed.
The first SDK prompt uses the transport's bytes. Later rounds resume the same pending send.
The input charge is the greater of that round's canonical length and the actual native body
length excluding the exact admitted image payloads. No wire buffer, approval or charge is
shared across rounds. The mutable SDK chat companion is not canonical input.

Opt-in timing follows only the first SDK send to its first POST handler entry, then to
the start of transmission review. Both intervals are recorded together under the restored
host request only when the callback reaches review. They exclude startup GETs, review
itself and the HTTP response; they do not measure provider latency.

The [wire projection](../src/Kora.Windows/Dependencies/CopilotToolTransport.cs) accepts bounded chat-completion JSON/SSE and completed Responses JSON/SSE. Unsupported or incomplete shapes, foreign callbacks, changed call IDs/results and budget overflow fail closed. Every physical request passes the [existing final-send gate](../src/Kora.Windows/Dependencies/CopilotFinalRequestHandler.cs); account identity remains stable throughout the lease.

The complete HTTP body is bounded to 262,144 bytes, including SSE event
framing. For `/responses`, charge the greater of the complete native terminal
`output` array in UTF-8 and the validated canonical message against the
remaining 4,096-byte turn budget. This counts reasoning items, tool arguments
and answer text, not duplicated stream updates or outer metadata. Reasoning
items cannot supply an answer, a tool or authority. Chat completions still
charge the complete native body. A Responses stream must contain one valid
`response.completed` event. It may end with a single `data: [DONE]` marker,
never another data event. The final SDK answer must match the complete
validated text, including any optional session title frame, before display
and title are separated. Only a new host round may send again. On failure
the host reports the first POST's HTTP status (if known) and a closed
`Stage` category, never response text, headers or reasoning.

For a buffered successful HTTP response, the first validation failure in a
turn records a host-correlated `Reason` at the observer (event 11). It
distinguishes stream errors, missing completion, trailing data, unsupported
media, output limits, exchange and call checks, read failure and cancellation.
`Projection` covers other failures converting the response to a host message.
A separate event (12) records a submission blocked because the same round
already entered admission. It does not mean a user refused review or a second
POST was sent. Neither event includes provider identifiers or exception text.
The first POST stage and first refusal remain cleanup diagnostics (10 and 9);
an SDK send failure after submission still leaves the outcome unconfirmed.

[Deterministic seam regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/CopilotSdkTurnRuntimeTests.Tools.cs) cover complete batches, clarification, denial, account loss and joined cancellation/disposal. This is not pinned-runtime scheduling/hold-duration proof or measured-budget enablement.
[Settings and retry routing](../src/Kora.Application/Hosting/SessionConversationService.HostedHistory.cs) admits buffered tools through the [composed exact signed-in profile source](../src/Kora/ProviderProfileComposition.cs), as approved by [D13](Decision_Register.md#signed-in-copilot-conversation-tool-admission---2026-12-05-d13).
The [admission read](../src/Kora.Application/Dependencies/SignedInCopilotConversationToolAdmission.cs) uses only the current cached catalogue; it cannot sign in, refresh credentials, send provider requests or enable a profile.
The [bounded catalogue](../src/Kora.Application/Hosting/SessionConversationService.CopilotTools.cs) includes observations, native Settings navigation and screen/inventory tools; the host separately binds one `ask_user`.
[Resource constraints](../src/Kora.Application/Hosting/SessionConversationService.Resources.cs) add web-page, MCP and metadata tools when their existing permission presenters are available. [Routing tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.CopilotRouting.cs) use deterministic sources, not installed-runtime qualification.
The [tool-turn lease](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.Tools.cs) exposes vision only for its exact live profile from the [resolved model capabilities](../src/Kora.Windows/Dependencies/CopilotVision.cs), omitting the native capture function otherwise. The [host vision check](../src/Kora.Application/Dependencies/ModelTurnHost.cs) remains before permission, capture and retention.
Canonical image results use the SDK binary-result wrapper and [final-send image admission](../src/Kora.Windows/Dependencies/CopilotFinalRequestHandler.cs). The [projection](../src/Kora.Windows/Dependencies/CopilotToolTransport.cs) matches ordered exact PNG data URLs in chat `image_url` or Responses `input_image` blocks, alongside canonical result text. Other image shapes fail closed; this is not pinned-runtime enablement proof.

### Maintained Copilot SDK boundary - 2026-10-23

At this historical baseline, the Windows
[`CopilotSdkTurnRuntime`](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.cs)
first compiled against released NuGet `GitHub.Copilot.SDK` **1.0.26**, rather
than substituting the source-built experiment package. The current package
and typed-streaming differences are recorded above; the maintained host
controls and subsequent optional workflows are described below. The portable
[`ICopilotTurnRuntime`](../src/Kora.Core/Dependencies/ICopilotTurnRuntime.cs)
contract and Application
[`CopilotModelTurnAdapter`](../src/Kora.Application/Dependencies/CopilotModelTurnAdapter.cs)
keep SDK/process mechanisms out of Core and Application.

The default bounded profile uses one owned stdio runtime and fresh host-turn-derived
SDK session per turn; no external server, resume, native tools, MCP, custom
agents, skills, plugins, filesystem discovery, memory, embeddings, session
telemetry, persistent session store or infinite-session compaction is enabled.
Only aliases of the existing six read-only Kora capability callbacks are
advertised. Each callback re-enters captured host context and revalidates the
exact turn/account/session; SDK trace headers cannot choose those identities.
Session state uses a per-turn virtual store limited to 64 entries and 262144
content bytes, with no host-filesystem fallback. SQL and binary requests
are routed to explicit refusal handlers, not native fallback storage.

The separately reviewed [single-customization workflow](../src/Kora.Application/Definitions/CopilotCustomizationWorkflow.cs) adds one immutable request-scoped hosted copy, without changing held context/evidence schemas or local-only invocation routes. Source reading, affirmative exact-source hosted disclosure, original USER retention in one exact Active conversation and every physical-send approval remain separate decisions.

The optional [native selection capability](../src/Kora.Core/Dependencies/ICopilotCustomizationTurnRuntime.cs) binds the reviewed copy to the issued Copilot authorization and current source lifetime. Missing native support is explicitly unavailable, never ordinary-text fallback. The [compatibility reader](../src/Kora.Application/Definitions/CopilotCustomizationSelection.cs) reuses the existing skill/agent parsers and rejects unsupported companions, references, tools and metadata.

The [native configuration](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.Customizations.cs) supplies exactly one custom agent and activates it through `Agents.Selected`, with explicit empty tools and `Infer=false`. A selected skill uses one fixed host agent whose `Skills` eagerly preloads only the selected ephemeral [`ISkillProvider`](../src/Kora.Windows/Dependencies/CopilotSelectedSkillProvider.cs) entry. No native skill tool, slash dispatch, directory, broad discovery, model override or bespoke agent executor is admitted.

Provider callbacks re-enter captured host context, share the runtime callback drain and revalidate source/account authority. Final-send admission also requires the selected content in the actual final JSON, and a selected skill must have been read through its native provider. [Deterministic native-seam tests](../tests/Kora.Windows.IntegrationTests/Dependencies/CopilotSdkTurnRuntimeTests.Customizations.cs) reject unused configuration and omitted selected content, and keep cancellation-ignoring callbacks owned until physical join.

The [canonical conversation regression](../tests/Kora.Windows.IntegrationTests/CopilotCustomizationWorkflowTests.cs) exercises separate source/retention/send decisions and retained genuine answers or denied outcomes. This is I evidence, not installed-runtime activation, live-account/provider or containment qualification. Existing evaluation admission remains required and ordinary production qualification remains unavailable; no deployment or runtime is enabled by selecting a definition.

The final HTTP interceptor admits only the selected model's complete JSON
request to the exact HTTPS Copilot chat/responses endpoints. It rejects
unknown/foreign sessions, subagent requests and WebSockets. Redirects are
disabled. Request bodies are limited to 131072 bytes and buffered HTTP
responses to 262144 bytes; the final serialized answer still has the existing
4096-byte response limit. Every intercepted request, including a later
tool-result request or SDK retry, passes a fresh automatic
[`HostedTransmissionReviewService`](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs)
admission against the current destination, account/profile, session and host
authority, with a Requested and terminal security audit; there is no
byte-review window ([single-Submit decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27)).
Changed authority denies egress. The outgoing body and headers are captured
before admission; changing the SDK's original request afterwards cannot change
the admitted send.
An answer cannot succeed without at least one admitted, successful physical
HTTP transmission in that exact SDK turn.

Tool-free conversation turns consume the pinned SDK's answer-delta events through
[`ICopilotAnswerTurnRuntime`](../src/Kora.Core/Dependencies/ICopilotAnswerTurnRuntime.cs)
and the existing host provisional-answer owner. A bounded
[`CopilotAnswerStream`](../src/Kora.Windows/Dependencies/CopilotAnswerStream.cs)
coalesces complete prefixes, rejects foreign message/agent metadata and
invalid Unicode/content, and checks final text against accumulated deltas.
The current typed tool-origin limitation is recorded above.
Each publication revalidates the reviewed physical send, current account and
host continuation; previews are never independently retained. Publication
failure cancels the owned send and still joins its completion. Tool-bearing
turns remain buffered, and runtimes without the optional streaming seam retain
their existing buffered behavior. HTTP interception still buffers responses;
SDK event publication is not evidence of progressive network delivery or live
provider qualification.

Cancellation closes callback authority, then joins owned process stop, the
outstanding send and admitted callbacks. Late output is discarded. A failed
stop keeps the runtime non-quiescent and unavailable; neither another turn nor
host disposal may report resource release from a cancelled await alone.

**I / E / Q boundary:** deterministic tests compile against the real package
and fake only the SDK/process and HTTP boundaries. They are not live-account,
installed-runtime or paid-provider evidence. The deployment source is the
verified installed-runtime locator described above; no account is inferred from
ambient login and no runtime is automatically installed or bundled. An actual
native sign-in, an exact current profile and a verified runtime remain runtime
inputs; without them the offering stays unavailable. Generic hosted admission
remains denied unless the dedicated original-user Copilot authorization and
independent final-request gate are present. Local-only tool-free paths do not
gain a hosted fallback. Historical RT1/RT2 qualification is not an
implementation prerequisite or lifecycle authority for these new bytes.
See [dependency provenance and licensing](../DEPENDENCY-LICENSES.md).

**Composed original-request path:** Settings > Providers > Accounts offers
**Sign in with GitHub**, gated by
[`ICopilotDeploymentApprovalSource`](../src/Kora.Windows/Dependencies/ICopilotDeploymentApprovalSource.cs),
which the verified runtime locator implements; user preferences and typed paths
cannot supply that authority.
[`CopilotAccountBroker`](../src/Kora.Windows/Dependencies/CopilotAccountBroker.cs)
completes the GitHub device flow, confirms the account with a fresh SDK
authentication and enabled model catalogue, then saves the token pair only in
Windows Credential Manager. Setup cannot create an inference session or send
an inference request. It stops and disposes the management runtime before
publishing the account; cancellation joins late operations before reporting
quiescence. Tokens never enter preferences, SQLite, logs, audit or review
content. Revocation and privacy closure remove the live account/catalogue;
sign-out and definitive rejection also delete the saved sign-in.

Refresh services/models, choose the current account-bound model and save its
exact tuple, with the Hosted preferred provider mode. In Sessions, the single
**Submit** routes through
[`SessionConversationService`](../src/Kora.Application/Hosting/SessionConversationService.SessionInstructions.cs)
to the resolved Copilot profile under the original retained request.
[D13 admission](Decision_Register.md#signed-in-copilot-conversation-tool-admission---2026-12-05-d13) enables the governed catalogue for an exact current signed-in profile, with buffered tool turns; separate tool-free routes retain volatile provisional text. Each physical send is admitted automatically;
privacy loss, cancellation or stale authority denies transmission. The entire
prepared Copilot turn, including subsequent tool-result sends, has a two-minute
deadline; local turns keep their existing deadline. Successful bounded answers
are committed to that same request as distinct ASSISTANT data in the existing
private conversation store. Failed/denied turns retain no assistant answer.
The host cancellation token also owns the SDK completion wait: its independent
60-second default is disabled so the turn uses the original two-minute
deadline. This does not extend that deadline or remove cancellation, stop/join
or late-answer suppression.
Local only sessions and all local-only reviewed-source flows cannot select
hosted execution implicitly. Composition preserves the
existing local resolver/factory and uses the same shared host admission gate.
Deterministic tests cover account setup, final transport, host authorization,
and original-request answer/refusal retention without live inference.

### Native Claude Messages profile - 2026-10-24

**Explicit selected-definition USER copy:** one original-user request can separately approve reading one saved instruction-compatible skill or reference-free/tool-free v1 agent, hosted disclosure of its complete source and exact target/body, then canonical original USER retention ([shared workflow](../src/Kora.Application/Definitions/HostedCustomizationWorkflow.cs)).

The existing Anthropic/MEAI runner serializes unchanged SystemPolicy, a distinct lower-trust source USER message and the unchanged original task as the final USER message. The physical handler validates the actual serialized roles/content before deriving Count Tokens from those bytes. Both POSTs require their own native reviews and share existing byte/token limits ([runtime](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.cs), [handler](../src/Kora.Windows/Dependencies/ClaudeSdkRequestHandler.cs)).

Current-source admission is composed with the existing hosted owner through every send, return and answer commit. Canonical retention/lifecycle/resource joins are reused, and native Copilot and Claude share one selected UI operation. Missing capability stays unavailable; this adds no native Claude agent, discovery, executor pool, implicit text fallback or runtime qualification ([host](../src/Kora.Application/Dependencies/ModelTurnHost.Claude.cs), [submission](../src/Kora.Application/Hosting/SessionConversationService.ClaudeCustomizations.cs), [selected UI owner](../src/Kora/CustomizationWindowController.Copilot.cs)).

The distinct [Claude HTTPS runtime](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.cs)
implements a bounded stateless text-only Models/Messages API profile, pinned to
`anthropic-version: 2023-06-01`. It does not use a CLI, SDK agent, sidecar,
ambient credential, files, attachments, retained history, memory or
provider substitution. The shared hosted authorization and final-review owner
preserves Copilot's public preparation/confirmation semantics. Claude requires
private native-only credential entry and final physical-send consent.

Buffered, separately qualified streaming, observation and clarification paths use official `Anthropic` **13.6.0** and its
MEAI `IChatClient` adapter, with `Microsoft.Extensions.AI.Abstractions`
**11.0.0** ([central pin](../Directory.Packages.props)). The SDK owns message serialization and typed response projection,
not tool iteration or Kora authority. The
[`ClaudeSdkRequestHandler`](../src/Kora.Windows/Dependencies/ClaudeSdkRequestHandler.cs)
derives Count Tokens from the actual serialized SDK input before either
disclosure, then routes both physical POSTs through the existing immutable
final-request gate. Host-selected physical headers exclude SDK metadata,
ambient credentials and incoming trace propagation. Strict raw-response
policy is checked before SDK normalization; valid usage survives a rejected
answer. SDK retry and telemetry defaults are explicitly disabled.
For streaming, the SDK owns SSE decoding and MEAI text projection. The host's
raw-byte guard retains the stricter qualified framing/schema/order/token policy
before SDK normalization, including events the SDK would skip. No synthetic
buffered provider message is reconstructed. Physical EOF and asynchronous
reader/response disposal remain required even after a normal SDK terminal or
failed publication.
Observation and clarification use inert MEAI function-call/result messages and
SDK tool declarations, not function-invocation middleware. The host still
validates the entire batch through the canonical protocol before execution,
retains exact native tool input and call correlation, and owns serial
continuation and cumulative physical/protocol byte accounting. SDK schema
rewriting cannot broaden the advertised domain schemas.
The accepted [portable transport decision](Decision_Register.md#portable-meai-model-transport-contract---2026-11-26) carries the MAF bridge's validated MEAI USER/history companion in [Core's request](../src/Kora.Core/Dependencies/ModelToolRequest.cs). Claude consumes that companion with only native tool-name/result conversion; it does not reconstruct package messages from canonical history ([mapping](../src/Kora.Windows/Dependencies/ClaudeToolMessages.cs)).
The pinned SDK's generic tool validator requires a newer `caller` field that
the qualified four-field `2023-06-01` client-tool envelope does not admit.
Tool exchanges therefore use the existing stricter raw host validator rather
than that incompatible SDK validator; no caller identity is invented or
authority inferred. Text and streaming retain SDK response validation as well
as host policy. Supporting the newer provider envelope requires independent
profile review, not permissive unknown-field acceptance.
Models discovery uses SDK `ModelListParams`, `ModelListPage.Next` and typed
model/capability metadata behind
[`ClaudeSdkModelsHandler`](../src/Kora.Windows/Dependencies/ClaudeSdkModelsHandler.cs).
The host validates the complete raw page and cursor before SDK normalization,
then drives the next page only from validated `has_more`, never the SDK's
`HasNext()` fallback for malformed metadata. Requests remain active-only,
64 records/pages at most, bounded to 262144 response bytes per page, with
fresh approval/credential/workspace checks before every GET and no partial
catalogue publication. Generic SDK catalogue validation is not used to invent
newer unconsumed required metadata; existing consumed-field policy remains
authoritative. SDK retries, credentials/destination and telemetry configuration
are shared in one [factory](../src/Kora.Windows/Dependencies/ClaudeSdkClient.cs).
Account admission, audit, retention and persisted credential custody remain
host responsibilities.
The adapter identity is `anthropic-messages-meai-sdk-v5`
([API profile](../src/Kora.Windows/Dependencies/ClaudeApiProfile.cs)).

**Stored-key sign-in (2026-12-03):** per the
[persistent provider sign-in decision](Decision_Register.md#persistent-provider-sign-in---2026-12-03),
an original native **Sign in** with a Claude API key is the explicit account-use
consent; it replaces the retired deployment approval source and credential/workspace
lease. Read-only Models pagination verifies the key before
[Windows Credential Manager](../src/Kora.Windows/Credentials/WindowsCredentialManagerStore.cs)
saves it; nothing is saved on rejection or failure. The
[account owner](../src/Kora.Windows/Dependencies/ClaudeAccountBroker.cs)
derives a stable opaque account ID from the key digest and a content-derived
catalogue revision, so saved tuples survive restart while the account and
catalogue are unchanged. A one-hour catalogue lease is re-authenticated
automatically with the saved key under a live host operation; a 401 removes the
saved key and requires sign-in again, while transient failures keep it and pause
automatic use for one minute. Sign-in, use, refresh, rejection and sign-out are
audited without content. Requests omit `anthropic-workspace-id`, because an API
key already belongs to one workspace.
Unknown/incomplete/duplicate/oversized capability data fails closed. The first
profile requires native disabled thinking, maps advertised effort options
without substitution, and exposes an exact host input-token ceiling. It
independently bounds output tokens and input/output bytes.

Each content-bearing POST, including Count Tokens, is admitted automatically
against current authority and audited as complete immutable actual
URI/method/body/noncredential headers
([single-Submit decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27)). HTTP redirects, cookies, proxy inheritance and retries are disabled.
Exact account/profile/session/source authority is checked again before every
send and answer publication. Cancellation retains ownership of outstanding
work until joined; transmitted bytes cannot be rolled back.

Deterministic account/HTTP/credential-store seams do not qualify a real account
or provider. Missing E/Q evidence cannot fake-enable Claude or turn it into a
Copilot/local fallback. See the [complete operation guide](../docs/claude-requests.md).

The separately selected [Claude observation transport](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Tools.cs) now translates only an explicit bounded subset of the original six host-owned read-only tools for the [existing host loop](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.cs).
The default text operation remains tool-free. Each round separately reviews Count Tokens and Messages; provider names, call IDs, unknown fields and native blocks confer no host authority.
Strict client-tool-only proposal messages, exact schemas, cumulative physical byte accounting and same-account/catalogue lifetime are deterministic implementation boundaries, not account/provider qualification ([MEAI mapping](../src/Kora.Windows/Dependencies/ClaudeToolMessages.cs), [portable schemas](../src/Kora.Core/Tools/ReadOnlyCapabilitySchema.cs)).

The separately approved [hosted clarification operation](Interaction_And_Sessions.md#explicit-hosted-conversational-clarification---2026-10-29) uses the same account-bound native transport and independent physical-send review, but only in host-selected `HostedClarification` mode.
One isolated `ask_user` response may resume with the canonical stored user answer; observation tools and source evidence are absent ([transport](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Tools.cs)).
Deterministic host/native tests are implementation evidence, not provider/account or deployment qualification ([regressions](../tests/Kora.Windows.IntegrationTests/HostedClaudeSessionRequestTests.Questions.cs)).

#### Native text-stream implementation, not enablement

The explicit native text-only stream requires exact model/reasoning/context/token-ceiling evidence in the [API profile](../src/Kora.Windows/Dependencies/ClaudeApiProfile.cs) in addition to the current signed-in account. Sign-in, buffered use or unknown stream evidence cannot enable it, and no build supplies that evidence ([runtime](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Streaming.cs)).

It preserves `anthropic-version: 2023-06-01`, independently reviewed Count Tokens and `stream:true` Messages POSTs, and the canonical typed provisional conversation presentation. The strict SSE state machine admits only ordered text blocks, cumulative bounded usage and a unique normal terminal followed by EOF; buffered and observation paths remain separate ([decoder](../src/Kora.Windows/Dependencies/ClaudeAnswerStream.cs), [official sequence](https://platform.claude.com/docs/en/build-with-claude/streaming), [version policy](https://platform.claude.com/docs/en/api/versioning)).

The [complete user contract](../docs/claude-requests.md#native-text-streaming-runtime) owns inclusive cumulative byte/event/depth/token/deadline limits. Controlled progressive HTTP tests observe provisional output before terminal bytes, no early retention, revocation/cancellation and failed-disposal quarantine; they do not qualify a live provider or advertise stream availability ([transport tests](../tests/Kora.Windows.IntegrationTests/Dependencies/ClaudeMessagesRuntimeTests.Streaming.cs), [composed retention tests](../tests/Kora.Windows.IntegrationTests/HostedClaudeSessionRequestTests.Streaming.cs)).

### Native Codex stateless text investigation - 2026-10-28

**Outcome: deferred, not implemented.** F08 admits an explicitly selected,
distinct Codex service/account/model for one fresh original-user text-only turn,
without inherited history, workspace context or native tools. Every physical
content-bearing send requires host review of the exact final bytes, destination
and account. This investigation delivered no Codex adapter, account producer
or native transport; it establishes neither implementation nor enablement or
qualification. No native binary, account login or live inference was exercised.

The official source was inspected at
[`rust-v0.165.0`](https://github.com/openai/codex/releases/tag/rust-v0.165.0),
commit `360319d8dee62d87e2d59fc0c21805d79519cfed`:

- The public app-server [server-request enum](https://github.com/openai/codex/blob/360319d8dee62d87e2d59fc0c21805d79519cfed/codex-rs/app-server-protocol/src/protocol/common.rs#L1818)
  has no final model-request body/destination approval callback. Command or
  file approvals are not physical-send consent.
- The native proxy [explicitly rejects body matching](https://github.com/openai/codex/blob/360319d8dee62d87e2d59fc0c21805d79519cfed/codex-rs/network-proxy/src/mitm_hook.rs#L231)
  as reserved for a future release. Its [policy request](https://github.com/openai/codex/blob/360319d8dee62d87e2d59fc0c21805d79519cfed/codex-rs/network-proxy/src/network_policy.rs#L102)
  supplies destination/command metadata, not complete body bytes; neither is
  the required asynchronous final-byte review gate.
- A real in-process [empty native tool ceiling](https://github.com/openai/codex/blob/360319d8dee62d87e2d59fc0c21805d79519cfed/codex-rs/ext/extension-api/src/tool_policy.rs#L5)
  exists, but [public thread parameters](https://github.com/openai/codex/blob/360319d8dee62d87e2d59fc0c21805d79519cfed/codex-rs/app-server-protocol/src/protocol/v2/thread.rs#L62)
  do not expose that policy. An empty dynamic-tools array, ephemeral thread,
  read-only sandbox or approval policy alone does not establish the required
  no-tools/no-inherited-context operation.

Supported [custom CA configuration](https://github.com/openai/codex/blob/360319d8dee62d87e2d59fc0c21805d79519cfed/codex-rs/http-client/src/custom_ca.rs#L185)
makes a process-scoped .NET TLS intermediary technically plausible without
compiling Codex. However, Kora would terminate credential-bearing native TLS.
**The pending security decision is whether to authorize that mediation for the
owned Codex process, without system-wide CA installation.** No approval was
received or inferred. Approval would permit further engineering, not establish
feasibility or qualify the complete operation.

Any such design must preserve [native account-selected HTTPS routing](https://github.com/openai/codex/blob/360319d8dee62d87e2d59fc0c21805d79519cfed/codex-rs/model-provider/src/workspace_routing.rs#L40),
native authentication/privacy boundaries, pre-effect tool denial, absence of
implicit context/retention, independent consent for every physical content send
including retries, and cancellation/disposal joining actual process/socket/
callback work before reuse. A loopback base URL, response filtering or
cancelled await is not proof of those guarantees.

Until that decision and a compliant implementation exist, Codex remains
unavailable; no fake-only adapter or Copilot/Claude/OpenAI API-key substitution
completes F08. Rust is not a Kora integration blocker, and a new OAuth
registration is not an established prerequisite. This is a version-pinned
integration limitation and an unresolved trust decision, not a claim that
Codex is permanently incapable. Existing provider contracts are unchanged.

### RT1 .NET outcome: selected source-built profile passes

The separately implemented [native Ollama tool transport](Local_Inference.md#native-tool-message-transport-boundary)
consumes the host-owned portable tool protocol, not the Copilot SDK. Buffered and
streaming tool-free requests now use community-maintained `OllamaSharp` **5.5.2** through
MEAI `IChatClient`; this is not an official Ollama/Microsoft SDK. The
[SDK path](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.Sdk.cs)
uses typed message/response mapping with the shared physical host gate. The
[final request handler](../src/Kora.Windows/Dependencies/OllamaSdkRequestHandler.cs)
adds mandatory `truncate=false`/`shift=false` controls missing from the package,
rejects extra options/headers, and strips only empty SDK header/options objects.
Only after verifying the selected model's metadata can the host add the
[bounded ordinary chat context option](Local_Inference.md#native-tool-message-transport-boundary).
Strict raw response validation runs before SDK decoding, so permissive field
handling, generated defaults and response normalization cannot admit an answer.
SDK and raw text must agree exactly; only observed raw usage is reported.

Ordinary on-device Model default leaves nullable SDK `ChatRequest.Think` unset,
so the final request gate requires the field to be absent. Off requires literal
false. The [official API](https://docs.ollama.com/capabilities/thinking) delegates
omitted/null thinking to the model default; this does not invent a named level,
request universal true or claim a model is thinking-capable. Separate native
reasoning may accompany buffered ordinary tool/question replies but is never
projected into final answers. Exact native replay remains private to that turn
and fully charged. Strict nonordinary and existing streaming profiles stay Off.

Streaming uses SDK NDJSON decoding and MEAI text projection through the
[raw stream guard](../src/Kora.Windows/Dependencies/OllamaAnswerStream.cs),
not bespoke decoding or a synthetic final provider message. The guard preserves
strict native field/Unicode/order/usage policy, cumulative bytes, a unique
normal terminal and physical EOF. It binds physical reads to the host token
despite the SDK's uncancellable line reads. Synchronous SDK disposal cannot
release the physical source; the host awaits actual disposal and rechecks
authority before committing success. Failure to publish or dispose cannot
produce a final answer or authorize reuse.

Tool/clarification continuations use SDK-native `ChatAsync`, `ChatRequest`,
`Message` and typed `ChatDoneResponseStream`, with
[canonical projection](../src/Kora.Windows/Dependencies/OllamaChatMessages.cs).
They deliberately do not use the package's MEAI tool mapper, which generates
call IDs and wraps tool-result content instead of preserving the admitted
native correlation/result envelope. SDK serialization replaces the bespoke
request writer. Inert Core schemas remain exact; optional call type metadata
is not authority, and null optional SDK fields are omitted. The final request
gate fills the SDK's missing `tool_call_id` field from admitted correlation.
Observation calls with no native ID remain without IDs on the wire; `ask_user`
retains its existing canonical question correlation. Original tool names,
ordered results and exact result strings are preserved. SDK projection must
match whole-batch raw/canonical admission before the host may execute or
continue. There is no automatic function loop or new permission authority.
Turn-time and admission runtime/model probes now share SDK `GetVersionAsync`
and `ListLocalModelsAsync` through the
[metadata gate](../src/Kora.Windows/Dependencies/OllamaSdkMetadata.cs).
Only one exact `GET /api/version` followed by `GET /api/tags` is admitted,
without headers, retries or fallback. Physical host reads remain bounded and
await disposal; strict raw validation precedes SDK decoding, and typed
version/selected digest must agree with the exact host-owned profile.
The SDK's unused `Model.ModifiedAt` property is excluded from typed decoding:
the existing contract validates `modified_at` as an optional string without
interpreting dates. No bytes are rewritten and raw optional-field policy is
unchanged. Process/currentness checks still run before each physical probe
and before chat or admission success. SDK catalogue observations do not grant
selection, tool, process-start or provider-qualification authority.
See released
[client](https://github.com/awaescher/OllamaSharp/blob/a1ce0bd5f1021efd8d9dd1818a319575bb7b31a1/src/OllamaSharp/OllamaApiClient.cs)
and [MEAI mapper](https://github.com/awaescher/OllamaSharp/blob/a1ce0bd5f1021efd8d9dd1818a319575bb7b31a1/src/OllamaSharp/MicrosoftAi/AbstractionMapper.cs).
Strict native JSON, fake HTTP/lifecycle tests and unavailable candidate
composition do not qualify a local runtime or migrate any RT1/RT2/MG1/Node
experiment assertion. Exact-profile enablement remains a separate gate.

The [RT1 disposition](../experiments/r02-dotnet-control-proof/evidence/disposition.json)
records **PASS for the reviewed exact-tag source-built minimal HTTP/stdio
profile**, not released-NuGet byte parity or Gate 0. All 45 actual .NET/native
tests pass: 44 selected-profile PASS rows and one expected rejected hook-only
FAIL. Historical Node evidence remains unchanged and separate.

Public .NET SDK release `v1.0.16`, source
`f8ae645902b74b62cd47aac1fd9b29adaec3aff2`, exposes experimental
`CopilotRequestHandler.SendRequestAsync`/`OpenWebSocketAsync` and public
per-session `SessionFsProvider`. Runtime 1.0.90/protocol 3 uses the same verified
native launcher/payload as the Node witness. SDK 10.0.401/.NET 10.0.12,
source/package/assembly/native/fixture hashes, UTC receipts, separate locks
and dependency/native license review are recorded in the fixture.
Direct NuGet acquisition failed TLS; the user explicitly approved an
unmodified exact-tag source build, distinctly versioned
`1.0.16-rt1.source.f8ae645.1`. A separate clean-source build reproduces identical
package/assembly bytes after ZIP-timestamp-only normalization. Released NuGet
byte conformance remains **Blocked**, not silently substituted.

Measured boundaries:

- Complete final JSON covers initial system/prompt, prior user/assistant
  history and every tested result status: success, failure, denied, rejected,
  unavailable, cancelled, unknown, timeout, blocked, conflict and pending.
  Rich host statuses remain structured receipt facts, not SDK enum claims.
  Denied tool effects and denied markers forwarded are **zero**.
- `rejected` ends the current turn but persists into later history; subsequent
  sends are gated too. Synchronous/faulted tool exceptions both reach final
  denial; their original exception marker is absent from these runtime-formatted
  requests, so omission is not generalized into a privacy guarantee.
- Streaming and scripted 401/429/500/drop/malformed SSE paths are explicit;
  synthetic credentials are in headers, never model bodies. Internal retries
  are observed and blocked after one admitted attempt. Redirects are not followed.
- Two held execution conversations do not block the isolated manager on another
  loopback endpoint. Hostile model IDs/approval fields do not select host identity
  or authorize a tool. This is not a resource-lease/scheduler/account proof.
- SDK abort acknowledgement, request-token cancellation and loopback connection
  termination are separate observations. An admitted non-cooperative owned-file
  effect completes after cancellation and is **Unknown** at cancellation.
  `SendAndWaitAsync` timeout alone does not terminate held inference.
- Empty mode has zero advertised built-ins, failed excluded-tool proposals,
  disabled discovery/collection features and actual volatile session-I/O writes.
  Store write denial produces a real session error. Scoped disk scans show
  zero context-marker persistence; all owned trials clean up. This is not
  all-network/file/diagnostic observation.

Only ephemeral synthetic HTTP/SSE providers and harmless owned scratch were
used. Ambient auth/environment/default routing were excluded; no account,
installed application, provider inference, paid operation, global policy or
other worktree was used. WebSockets, attachments, MCP, built-in agents/tools,
skills/plugins/extensions/canvas, remote export, embedding retrieval, memory,
spill and native SQL/session stores remain unavailable in the tested profile.
The full optional runtime bundle is not admitted for redistribution.

RT1 permits **RT2 and MG1 proof work for these exact bytes**, not production
integration. RT2 must observe complete lifecycle destinations/diagnostics,
optional helper loading, collection and persistence. MG1 still needs its
complete byte/deadline/admission/unknown-termination envelope. PV1 remains
blocked pending intended-account/terms/cost approval. R04 owns durable identity,
audit and trace contracts: SDK IDs/trace headers are correlation only, and an
SDK completion cannot commit host authority or certify durable storage.
No architecture decision is changed, no sidecar is selected and D-001 remains
open. A change to released artifact/transport/runtime/profile requires retesting.

### RT2 outcome: bounded observations pass; all-path gate Blocked

The independent [RT2 fixture/disposition](../experiments/r02-runtime-lifecycle-proof/evidence/disposition.json)
records **Blocked** for the exact approved RT1 source-built minimal profile.
Final primary and independent clean-source package/assembly bytes match RT1's
pins; earlier mismatching builds were rejected and are retained as
reproduction-maintenance evidence. Original RT1/Node sources and historical
evidence are unchanged. The full staged RT1 regressions pass 45/45; RT2 passes
20/20 tests (13 actual runtime trials, six deterministic observer tests and a
live positive control), plus two receipt-locale contracts. None is RT2 closure.

Live scratch notifications, PID/creation-time process/module snapshots,
IPv4/IPv6 TCP/UDP tables, managed network diagnostic event counters and
before-cleanup file inspection cover startup, verified runtime initialization,
session/history/I/O, synthetic authentication/errors/retries, failed/denied
results, cancellation/late effects, disposal and observed quiescence.
The run observes native PowerShell and console-host descendants and transient
PowerShell policy-test files even with zero advertised built-ins. All 52 sampled
owned process identities terminate; provider model bodies have zero denied
markers/credential sentinels. Positive controls see real loopback sockets,
live marker files before deletion and managed diagnostics.

This is **detection plus the original public model/session-I/O mediation**,
not native containment. Directory notifications have no writer PID/content;
socket/module/process snapshots miss short-lived paths. Native stderr/ETW,
DNS/UDP destinations/non-IP transports, transient/deleted/outside-scratch
writes, registry/ADS/crash-dump paths and missed/detached descendants are not
fully observed or controlled. Therefore all-destination and zero unauthorized
native marker persistence/egress claims remain **Blocked**, not inferred from
zero model-handler markers or post-cleanup absence.

The user retained this fail-closed RT2 contract after the separate W2
best-effort transitive dependency discussion. Privileged tracing was deferred
to a dedicated host, not approved/run in the shared parallel environment.
Obtain scoped approval for bounded PID/creation-time-attributed, metadata-only
tracing with loss controls; tracing alone still cannot establish content
prevention. Prove native mediation/isolation for the unchanged approved profile
or return an explicit D-001 decision. R08 remains unavailable; MG1 continues
independently and PV1 still needs technical gates plus intended-account/terms/
cost approval. R04 remains owner of durable correlation/audit admission.

### Host boundaries, not hook-only authority

The candidate architecture is:

```text
Host-selected immutable context / admitted result with provenance
  -> SDK conversation isolated to its task or management request
  -> Runtime constructs serialized model request
  -> Host final request gate checks lane, destination, approved sources,
     byte budget, request generation, cancellation and retry eligibility
  -> Approved provider transport
```

Pre-tool authorization remains a separate boundary before effects. The final
egress gate cannot compensate for an unmediated tool, and tool approval cannot
approve transmission. Result sanitization covers success, failure, denial,
timeout, cancellation, unknown effects and thrown exceptions before they
enter the SDK. A final gate still checks framing, history and runtime-added
content; unknown sources/destinations fail closed rather than relying on
synthetic-marker scanning as a production data classifier.

Use an explicit minimal/empty runtime mode, admitted tool allowlists,
deny-by-default permissions, disabled discovery/memory/export/spill and
host-owned session I/O. Prefer the tested child-process stdio transport for
the next proof: the Node in-process transport does not honor the same
per-client environment controls. Process separation is not a sandbox.
Kora's own permitted durable history remains under its private-profile store; SDK
transcript files are not a replacement or an additional unreviewed copy.

Keep WebSockets, attachments, runtime-built-in tools, MCP, runtime skills,
extension loading, embedding retrieval and remote export unavailable until
their specific control paths pass. Host-bundled skill data and host-gateway
tools remain possible future inputs; the SDK's automatic versions are not
implicitly admitted by those product contracts.

### .NET-first continuation and explicit stop condition

The first isolated .NET conformance proof above is complete for its approved
source-built profile, not R08 production composition. Pin any next actual
.NET artifact and compatible runtime;
do not assume Node's version number or callback inventory applies to .NET.
Reproduce the recorded controls through supported public APIs, including
the final HTTP gate and host-owned session I/O. Record exact versions,
native hashes, installation/deployment implications and API gaps.

If .NET lacks any required control or silently ignores a setting, fail that
candidate. Do not weaken the contract, embed the Node proof as an unreviewed
production bridge, or switch providers. Bring an explicit D-001 decision
back with evidence: a different compatible SDK/runtime, an intentionally
designed contained sidecar, or a separately approved inference adapter using
the host-owned loop. These are decision options, not authorized fallbacks.

### Management remains optional and host bounded

The [independent .NET MG1 fixture](../experiments/r02-dotnet-management-proof/README.md)
records **Pass for a separately approved released NuGet 1.0.16 profile**,
not a relabelling of the historical source-built RT1 evidence. Its initial
source-build reproduction failed the approved package/assembly hashes.
Following explicit user approval, released SDK package
`c5518980b71d0ef0abd39ecdec7834898878222290c7fd1099a9040c8c5bf2ef`
and assembly
`6ed0b19fd2f9cf525074830784bb255245f15b8f08a3d6aa78fb116be5ba668b`
were independently pinned; informational version identifies source
`f8ae645902b74b62cd47aac1fd9b29adaec3aff2`. Native launcher/payload remain
RT1's exact 1.0.90 bytes. All 45 RT1 regressions were rerun in an MG1-owned
copy, preserving the rejected hook-only witness and original source/evidence.
The 22 host component tests and 16 actual SDK/native MG1 cases then pass.
The subsequent user-approved compatible dependency refresh is separately
[recorded](../experiments/r02-dotnet-management-proof/evidence/package-updates.json);
all 45 controls and 22/16 MG1 tests repeated on the refreshed managed closure.
Loaded managed versions/hashes and central locks are retained with the
receipts; approved SDK/native bytes and historical closures remain unchanged.
No source-built/released byte equivalence or lifecycle/account parity follows.

Implement deterministic ledger/status/choice/cancellation services without
model-assisted management. In the isolated .NET envelope proof:

- Bound both selected request/ledger context and the full serialized outbound
  model body to 32768 UTF-8 bytes, including system/framing/history overhead.
  Use a fresh isolated management conversation per request; reuse would need
  separate cumulative-history/budget evidence.
- Bound the complete typed proposal JSON to 4096 UTF-8 bytes. Streaming is
  provisional; overflow/schema failure produces degradation, not a truncated
  proposal or committed ledger mutation.
- Start the 15-second host inference deadline at dispatch, independent of
  provider completion or SDK send/abort acknowledgement. Keep setup/sign-in
  outside inference and separately cancellable; do not hide their latency.
- Admit one management request at a time and at most 30 remote attempts per
  rolling hour per profile, including failures. Forward at most one provider
  inference attempt for that request; block SDK retries and continuation/tool
  calls. Explicit user retry creates a new bounded request.
- Quarantine a request/conversation with unconfirmed termination. Do not
  release its inference slot on abort acknowledgement alone or borrow an
  execution lane. Deterministic local controls remain available.

The experiment's status-only schema is a test fixture, not the production
management protocol. R13 must implement the admitted typed routing/ledger
proposals and revision/target checks without task tools or approval authority.

## Next Work and Go/No-Go Outcomes

The [roadmap follow-up gates](Implementation_Roadmap.md#r02-runtimeprovider-follow-up-gates)
assign owners, prerequisites and exit evidence. Execute in this order:

1. **R02-RT1:** selected exact-tag source-built profile passes; preserve its
   conformance/negative tests and artifact pins. Released NuGet parity remains
   blocked. Passing allows RT2/MG1, not production exposure. Failure triggers
   an explicit D-001 architecture decision; stop that integration path.
2. **R02-RT2:** bounded user-mode trials are complete; all-path observation/
   prevention is **Blocked**. Follow the dedicated-host approval and native
   mediation handoff above. Any unexplained or uncontrollable content path
   keeps the runtime unavailable; do not weaken this gate to W2 best-effort
   script dependency discovery.
3. **R02-MG1:** released 1.0.16 / unchanged RT1 native minimal profile passes
   its complete UTF-8, dispatch deadline, native stalled acknowledgement,
   admission/window/race, no-retry, topology and Unknown-quarantine tests.
   Preserve the [actual receipts](../experiments/r02-dotnet-management-proof/evidence/runtime-results.json).
   RT2 must qualify the applicable released profile's lifecycle paths before
   live trials; MG1 allows only a management-provider trial proposal, not a
   hosted budget, entitlement or production scheduler.
4. **R02-PV1:** prepare account/terms/model/region/cost evidence, then obtain
   explicit account and usage-budget approval before live inference or
   provisioning. Test execution eligibility for R08; additionally test the
   two-execution-plus-management profile and budget for R13.

RT1/RT2 and relevant PV1 results feed R08; model-assisted R13 additionally
needs MG1 and the management-specific PV1 results. Local R06/R07 and
deterministic R12/R13 work remain governed by their own prerequisites, not
unperformed hosted trials. Passing this branch does not close other R02
feasibility areas.

The intended user authenticates through the selected service's supported
secure flow. Credentials remain host-only opaque references; never borrow
the developer's ambient CLI account. Record plan/organization policy,
permitted SDK/assistant use, actual concurrency, quotas/rate limits and
hard spending controls. The experiment's [provider notes](../experiments/r02-runtime-proof/PROVIDER.md)
are public-source assumptions, not account authorization. Cancellation
does not guarantee zero provider billing; byte bounds do not bound billable
reasoning. If no defensible usage envelope is available, keep management
inference disabled with deterministic choices, not a guessed price ceiling.

## Acceptance and Maintenance

Partial experimental evidence and this technical direction may merge without
closing D-001/D-004 or enabling the candidate. The
[deferred-validation register](Deferred_Validation.md#runtimeprovider-follow-up)
owns the later-session handoff, including required .NET fixtures,
instrumentation and separate account/usage approval.

Re-run the relevant conformance evidence for any change to SDK/runtime bytes,
transport, authentication method, endpoint/model, result format, storage,
automatic collection or admitted feature. Maintain version-bound capability
availability and explanation; production failures disable the affected path.
R08/R13 integration still needs common host authority, resource coordination
and installed-app acceptance, not just isolated provider tests.

Keep the experiment in source control as a reproducible regression and
failure witness. This page owns the technical interpretation and continuation;
the roadmap owns execution order, the decision register owns selection/
closure, and the experiment owns raw measurements and commands.
