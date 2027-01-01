# Model Providers, Memory, and Grounded Knowledge

Status: accepted product direction, bounded provider-neutral host controls and volatile provider-policy/review workflow
implemented, reviewed user-memory admission, bounded session-only durable storage and native/exact memory management implemented, and remaining proposed architecture.
Reviewed local use of saved knowledge copies is implemented; in-place indexing,
ordinary conversation knowledge tools and hosted grounding are not available.

Related: [Architecture](Architecture.md),
[Local Inference](Local_Inference.md),
[Runtime and Provider Feasibility](Runtime_Provider_Feasibility.md),
[Human Interaction and Persistent Sessions](Interaction_And_Sessions.md),
[File and Folder Ingestion and Grounded Reasoning](File_And_Folder_Ingestion.md),
[Security and Data Flows](Security_Data_Flows.md), and
[Implementation Roadmap](Implementation_Roadmap.md).

## Native conversation admission consumer — 2026-10-12

The [exact-session composer](Interaction_And_Sessions.md#delivered-exact-session-conversationcomposer-foundation--2026-10-12)
uses configured `ModelTurnHost` admission with fresh session/app policy,
qualification and immutable tuple capture, not the legacy bootstrap reasoner.
The [admitted answer workflow](Interaction_And_Sessions.md#bounded-admitted-local-answer-execution---2026-10-20)
records dispatch and retains a validated final ASSISTANT answer on the original
USER/task lineage. Missing model/adapter qualification instead retains a
truthful HOST Unavailable terminal and matching task receipt, never an answer.
Complete host envelopes remain bounded to 32768 UTF-8 bytes.

The [optional read-only remaining-work operation](Work_Management.md#reviewed-local-remaining-work-answer) adds an exact ledger-disclosure review and separate one-use confirmation for an independently qualified local host.
Only its explicitly selected different idle answer conversation retains the question/answer; evidence remains volatile. It does not borrow ordinary qualification or enable a provider.

Separately confirmed owned-v2 expanded prompts enter as exact USER bodies for
one explicitly selected existing Active session, not system instructions,
source authority or a second legacy prompt invocation. Optional reviewed
history, memory and source use have their own contracts; ordinary submission
does not implicitly assemble them. Installed-local selection and provider
preferences are not inference or transmission consent. Shipped local
attestations and hosted deployment approvals remain unavailable.

## Product Decision

### Retry the latest failed prompt with the same model

The native [Retry action](../docs/sessions-window.md#retry-a-message-in-this-chat)
uses the original model, effort and context option IDs and the account-bound
model definition, not the current composer choice. Resolve a fresh catalogue
snapshot and revalidate the same session policy and exact original binding
through admission. Missing options, changed account or model definition refuse
the attempt, never substitute or sign in. Model changes belong in the composer
for new sends. No separate retry form, alternate-model recovery picker or
preference write is involved. The separate typed request-review contracts
remain unchanged; their confirmations do not authorize this native action.

### Implemented model-advised review of same-conversation history

For the approved explicit local answering outcome, an ordinary final answer may
carry the strict inert `{"version":1,"advisory":"HISTORYREVIEW"}` object. Only
that discriminator and version are admitted; model-supplied message/session
identities, replacement questions and authority fields are rejected. The
ordinary policy can suggest review, but grants no history read or disclosure.

The native selected-answer action binds the exact authoritative retained
advisory request/body/revision/execution and Active session generation/metadata.
The original user selects whole already observed messages strictly before that
turn, reviews their full text with the host's unchanged original question and
LOCAL/no-tools destination, then separately confirms once. The existing
history-review and retained-submit lifecycle performs actual local inference,
terminal retention and exact readback, preserving LocalUi/ActivatedVoice origin
without exposing a voice-consent bypass. The advisory source is a validity pin,
not implicitly included evidence.

Privacy, original input/presentation/lifetime, source revisions, expiry and
ownership remain live fences through review, retention, dispatch and answer
publication. The 60-second advisory deadline cannot be renewed by another
review; cancellation revokes consent while joining outstanding ignoring work
owned by that turn, never an independent conversation. A completed answer or
truthful unavailable receipt returns without waiting for another session's runtime.
Unsent composer bytes, manual history, replies and local-first handoffs remain
independent. No automatic context folding, cross-session recall, default memory,
tools, hosted fallback, automatic speech or source-content diagnostics are
admitted. Missing runtime qualification remains truthful HOST Unavailable;
deterministic adapter/native tests establish implementation, not enablement or
provider/physical qualification. See the [complete interaction](../docs/reviewed-context.md#answer-the-original-question-after-a-model-history-advisory)
and [shared host route](../src/Kora.Application/Hosting/SessionConversationService.History.cs).

Kora's provider contract admits qualified local inference through Ollama and
independently qualified hosted inference through GitHub Copilot and Anthropic
Claude. It does not require every user or session to use local and hosted
inference, or to configure every hosted service.

These are approved provider identities, not a claim that every adapter is
implemented or enabled. The [Codex stateless-text investigation](Runtime_Provider_Feasibility.md#native-codex-stateless-text-investigation---2026-10-28)
is deferred, with no native adapter/account producer/transport delivered and
no qualification. Process-scoped TLS mediation remains an unapproved design
option, not an available feature.

Provider choice is explicit and host-owned:

| Session mode | Initial provider | Hosted handoff |
|---|---|---|
| Local only | Qualified Ollama model | Prohibited |
| Local first | Qualified Ollama model | Kora may offer an exact, reviewed handoff; the user decides |
| Hosted preferred | Qualified configured Copilot or Claude destination | Used for admitted turns under the configured remote-processing policy |

**Local first** is the recommended default after both providers are qualified.
**Local only** remains a complete supported mode rather than a degraded
hosted session. A user may also choose a provider explicitly for a session or
new task.

One provider processes one model turn. Kora does not silently blend providers,
race them, or switch midway through a request. A local-to-hosted transition is
a new admitted turn with a new context envelope, destination decision, and
visible provenance.

Provider selection never changes tool authority. Ollama, Copilot and Claude
receive the same admitted tool descriptions and return proposals through
the same host authorization, approval, execution, result-sanitization, audit,
cancellation, and session-ownership boundaries. A service's native agent,
tool, memory, workspace, shell, file, connector, or subagent features remain
disabled unless Kora can route them through the corresponding host-owned
control point.

## Hosted Service, Model, and Compute Profile

### Implemented explicit Claude text operation

The separately governed [native Claude Messages profile](Runtime_Provider_Feasibility.md#native-claude-messages-profile---2026-10-24)
uses a native stored-key sign-in: the original user enters a Claude API key in
private native UI, Models verifies it and Windows Credential Manager saves it
until sign-out or provider rejection
([decision](Decision_Register.md#persistent-provider-sign-in---2026-12-03)).
Models authenticates that key, not a claimed Console identity. Deterministic
tests are not provider qualification.

An explicit native Claude submission or the existing typed/activated request
review and separate confirmation retains the unchanged original USER body and
channel. Ordinary/default/local-only reviewed-source routes do not acquire
Claude authority. The default stateless text-only profile includes no tools,
files, history, attachments, memory or other source instructions.
Every content-bearing physical POST, including Count Tokens, is admitted
automatically against current exact authority and audited, without a byte-review
window ([single-Submit decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27)).
A genuine bounded final answer is retained as ASSISTANT data; denial/failure
retains a truthful terminal, never a substitute answer. Cancellation joins
actual outstanding work and cannot retract transmitted bytes.
See [Claude requests](../docs/claude-requests.md) for the complete interaction.

The [native text-stream runtime](../docs/claude-requests.md#native-text-streaming-runtime) requires positive exact-profile streaming evidence, not buffered approval or a desired profile setting, and is not selected by the single Submit in this increment. Actual incremental SSE text uses canonical volatile presentation; final-only retention and actual reader/disposal join remain mandatory. The default deployment source stays unavailable ([stream runtime](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Streaming.cs)).

An [explicit observation subset](../docs/claude-requests.md#explicit-read-only-observations) additionally admits only the six original host read-only capabilities through the [canonical bounded loop](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.cs).
Exact native aliases/schemas and call IDs translate to portable proposals, never provider-owned execution. Each Count Tokens and Messages continuation is admitted automatically against current authority; results remain inert data.
Cumulative physical byte/call/round/deadline limits, live authority and joined cancellation apply. The default remains tool-free and requires a signed-in Claude account ([adapter](../src/Kora.Application/Dependencies/ClaudeModelTurnAdapter.cs), [transport](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Tools.cs)).

The [explicit Claude clarification operation](Interaction_And_Sessions.md#explicit-hosted-conversational-clarification---2026-10-29) admits one host-owned bounded question/answer, with no observation tools or sources ([submission](../src/Kora.Application/Hosting/SessionConversationService.Claude.cs)); its session button was removed pending its fold into the single Submit as a tool.
Only its dedicated mode supports clarification; canonical original-user answers are lower-trust data and every continuation Count Tokens/Messages POST is admitted automatically against current authority ([adapter](../src/Kora.Application/Dependencies/ClaudeModelTurnAdapter.cs)).
Copilot/Codex clarification remains unavailable ([availability](Runtime_Provider_Feasibility.md#native-claude-messages-profile---2026-10-24)).

Kora treats **Copilot** and **Claude** as distinct hosted services,
not as interchangeable names for a model. Each requires its own adapter,
authentication/account state, terms and usage boundary, capability catalogue,
qualification evidence, and availability. Enabling or signing in to one never
enables another.

The application-level hosted profile contains:

| Field | Meaning |
|---|---|
| Hosted service | Active service ID: `copilot` or `claude` |
| Model | Exact provider model ID from that service's current admitted catalogue |
| Reasoning level | Exact provider-defined reasoning/effort option for that model, when selectable |
| Context size | Exact provider-supported context-budget option for that model, when selectable |

These are request-shaping choices, not authority. They do not enable hosted
execution, sign in an account, approve egress, increase a paid quota, grant a
tool, or override session ownership, privacy, call, lock, or permission policy.

### Provider-advertised capability catalogue

Every adapter publishes a host-normalized, immutable capability snapshot with:

- stable service ID, adapter/runtime version, account reference and region or
  tenancy classification where the service exposes them;
- catalogue revision, observation time, expiry/refresh rule, and truthful
  unavailable or stale state;
- exact model IDs and display names available to the signed-in account;
- for each model, the exact selectable reasoning levels and context sizes, or
  an explicit **provider managed/fixed** value when the service does not expose
  that control;
- model retirement/deprecation, modality, tool/streaming, quota and request
  constraints required for admission; and
- the provider-native values to send for each normalized choice, retained
  inside the adapter rather than accepted from UI or model text.

Kora does not maintain a product-wide enum of model names, infer capabilities
from marketing names, or assume that two services use equivalent reasoning
levels. A normalized choice therefore has a stable opaque option ID, provider
display label and optional provider-supplied description. Labels such as
**Low**, **Medium**, or **High** are shown only when the applicable adapter
maps them to exact supported provider values for the selected model.

Context size is the maximum model-input budget Kora may assemble for that
turn, including system instructions, user content, history, evidence and tool
catalogue overhead. The picker shows exact token counts or provider-defined
presets. Kora may send less, but never more. Output limits and Kora's own
smaller security/resource envelope remain independent hard ceilings and cannot
be raised by selecting a larger provider context.

Catalogue refresh occurs on sign-in/account change, explicit refresh,
adapter/runtime update, provider expiry guidance, and an availability rejection
that indicates catalogue drift. Refresh is read-only: it never silently changes
a saved selection. A previously chosen model that is missing, retired,
no-longer-entitled, stale, partially described, or internally inconsistent is
**Unavailable**. Kora shows the saved and effective states and requires a new
explicit selection; it does not
substitute a nearby model, reasoning level, context size, service, or local
provider.

The Models overview and session model menus read one shared process-local
metadata snapshot without fetching. Entering a specific service's Models
subsection requests missing metadata through the same owner, reusing current
results and pending or in-flight checks. This requires the enabled service,
private presentation and, for supported online services, its saved sign-in.
Search matches, layout updates and model picker menus are not service-page
entry. Initial loading runs asynchronously independently of the menus;
the host-owned `IHostedService` then refreshes eligible services every 15 minutes
with `PeriodicTimer` and `TimeProvider`. The desktop explicitly starts it after
ownership is bound and stops it before service disposal; registration alone is
not startup. There is no persisted cache or interval setting.

Private ownership, unlocked presentation and confirmed model off switches gate
background reads. Account/sign-in/out, rejection and eligibility changes promptly
invalidate or revalidate the affected metadata. Held initial loading resumes on
eligible host events, without waiting for a timer or menu. Refresh uses only
existing approved credentials and metadata endpoints, never sign-in prompts,
ambient credentials, inference, downloads or model-choice writes.

Rows and current choices remain visible during refresh. Complete results publish
atomically, without changing preference revisions. A transient failure keeps an
unchanged, still-valid account-bound list selectable and displays the failed
refresh; it never extends its deadline or claims fresh success. Expired, revoked
or disabled metadata cannot supply selection authority. Historical rows are
display-only and private closure clears them. Manual Refresh joins the same
serialized owner rather than creating competing discovery.

The service row shows checking and terminal results independently of the
app default. A saved sign-in is not proof that enumeration succeeded. A
positive Ollama installation probe checks the local version and tags including
the pinned digest, not the process identity and current receipt required for
model selection. An unverified list is neither an empty list nor evidence that
Ollama stopped. No installation observation grants runtime authority.

When an actual current chat composer becomes visible and usable, it reads cached models
asynchronously without delaying window presentation. If neither its session nor
its selected application service has a model choice, it saves an eligible initial
choice for that session only through the audited native session writer. It first
uses an allowed saved service default; otherwise it uses the first eligible exact
model ID in ordinal order, with advertised default options or deterministic exact
options. An unset service considers Local, Copilot and Claude in that order;
an existing selected service is retained. Model off switches and the session's
on-device-only policy still apply. Existing valid or unavailable explicit choices
are never replaced, and application defaults are never rewritten. Selection
doesn't send a request. Hide, privacy, session, account/catalogue or permission
changes invalidate in-flight selection; Send joins the current check before using
the same authoritative session choice.

The native scheduler and its runner share passive-observation admission: a held
or unconfirmed attempt does not consume the visible chat's preparation. Readiness
is published after the owned work has quiesced, rather than inferred from a task
that is still completing its notifications. Current visible chats react to
confirmed model-setting changes, published metadata and released admission without
a picker, focus change or expansion; hidden chats do not inspect or choose models.
Send joins the current native preparation; picker opening does not. The catalogue
timer does not schedule native choice writes. Native picks obtain fresh exact-session
admission on the actual gesture, not by retaining authority from a closed menu.

Application transition preparation reversibly pauses and joins catalogue work
before account-quiescence checks. Refused/cancelled exit or restart and abandoned
handoff resume the same worker. Only final host shutdown cancels and joins both
timer and I/O permanently. Harmless metadata publication retains captured account
leases and original turn provenance; per-send validation compares the captured
model semantics with current account-bound metadata. Account/runtime loss,
incompatible model changes and lease expiry still fail closed. Metadata is never
authentication, permission, egress or session authority.

### Application defaults and per-service selections

The initial desired application service is **Local if a supported Ollama installation is observed; otherwise Unset**. Unknown installation is Unset, never Copilot or another hosted service.
This is independent of the unchanged **LocalOnly** safety-mode default. Installation does not establish runtime/model readiness, generation consent, account identity or egress authorization.

The delivered application default is `settings.providers.default-service`: Unset, Local, Copilot or Claude. Each service retains a complete desired model/reasoning/context tuple. The aggregate `settings.providers.profile` route saves or resets that tuple atomically. Exact `settings.providers.model`, `.reasoning` and `.context` edits review a complete resulting tuple before separate confirmation.

The broader hosted-field catalogue remains the proposed logical layout:

- `providers.hosted.default-service`;
- `providers.hosted.<service-id>.model`;
- `providers.hosted.<service-id>.reasoning`; and
- `providers.hosted.<service-id>.context`.

Selecting a service changes which service-specific tuple is edited; it does
not erase the tuples for the other services. Model selection refreshes the
available reasoning and context choices. If the existing dependent choice is
not valid for the newly selected model, Save remains unavailable until the
user chooses an advertised value or the explicit provider-managed value. UI
pickers and verbal discovery are populated from the same admitted catalogue
snapshot and configuration draft.

A confirmed save binds the account reference, catalogue revision and complete
tuple. Account changes never carry a tuple forward merely because model labels
match. Credentials and tokens remain in the service's secure sign-in flow and
are never settings values.

### Delivered bounded app provider-profile configuration

[Settings > Providers](../src/Kora/SettingsWindow.axaml) and [exact typed/current-name activated commands](../src/Kora.Application/Configuration/ProviderProfileCommand.cs) use [one audited workflow](../src/Kora.Application/Configuration/ProviderProfileConfigurationService.cs).
They expose discovery/status, explicit desired-service selection, complete exact tuple save, app-service reset and selected-service tuple reset.

The native Settings browser lists all cached services with one global pinned
section and independently collapsible service sections. It has no service
filter or interactive Unset row. Model activation saves the service and
complete tuple atomically through this same writer, after required options
are chosen. Its captured display snapshot is provenance, not authority:
current account, model binding, lease, original source, host and saved-state
checks still govern the commit. Unrelated catalogue revision churn does not
invalidate an otherwise unchanged model-bound choice. Browsing and metadata
publication never save, clear or replace a preference. Exact typed service,
field, reset and separately reviewed suggestion routes keep their semantics.

Individual app field edits use the same current saved complete tuple, host-issued preview and audited writer, not a sparse preference or second authority. Exact typed/current-name activated setters bind the ID/account/catalogue; separate `confirm settings.providers.profile <host-issued-id>` or native confirmation saves the reviewed whole tuple. Cancel writes nothing; no field-only reset exists.

Native review shows the selected service, saved and proposed complete tuples, field, dependent validity, preference revision and inert catalogue provenance. Reasoning/context edit the saved model; a model edit retains both exact dependent IDs only if still supported. A missing/stale base or incompatible result explicitly requires the existing complete tuple draft/save. These typed field edits never select a default or substitute a provider-managed value.

**Provider defaults filled in (2026-12-07).** Under the [dated decision](Decision_Register.md#provider-defaults-filled-in-when-a-model-is-chosen---2026-12-07), choosing a model row in Settings fills in each option not yet chosen with one shared rule ([`ProviderProfileRules.Prefill`](../src/Kora.Core/Providers/ProviderProfileRules.cs)): the saved exact ID while the model still offers it, otherwise the only offered option, otherwise the one option the adapter marks `ProviderDefault`. The complete tuple then saves straight away through the same audited writer, and the page shows the saved model with its options so another option can be chosen. A control with several options and no marked default stays unselected; nothing that isn't offered is filled in. Copilot marks its `default` reasoning and context options; Claude effort levels have no default. Settings page actions show their result in the page and present only a plain refusal or failure message; typed commands keep their exact machine-readable output.

Field edits preserve the desired default service, all other service tuples and session overrides. Native selection changes and current host/privacy/session/generation/call, app preference or account/catalogue/expiry changes reject confirmation. Existing complete-profile, desired-service and selected-service reset routes remain available and compatible.

The [portable immutable catalogue](../src/Kora.Core/Providers/ProviderCapabilityCatalogue.cs) contains typed opaque IDs, exact model-specific reasoning/context choices, explicitly advertised provider-managed values, account/catalogue revisions and validity.
Models may also carry a display-only provider notice (bounded inert text, at most 1,024 UTF-8 bytes) and a non-negative billing multiplier (at most 1,000). Neither confers selection authority or participates in tuple resolution.
Three services are offered. The fourth observation slot and existing Codex identifiers remain reserved for compatibility; they cannot authorize a model, trigger discovery or replace a saved choice. A model advertised by Copilot remains a Copilot model regardless of its label.

Bounds are 64 models/service, 16 choices/control, 64 outstanding host previews, 128-character ASCII IDs, 256-byte inert labels, 8,192-byte preferences and complete 64 KiB discovery output. Oversized output fails, never truncates; preview capacity requires explicit refresh without eviction.

The [production catalogue](../src/Kora/HostedProviderCatalogue.cs) composes independently admitted Ollama, Copilot and Claude observations and honestly supplies **no models** for unavailable services. Copilot (GitHub device flow) and Claude (stored API key) use native sign-in saved in Windows Credential Manager. Credentials are entered only in native UI; selection never authenticates, discovers ambient credentials or grants inference/egress authority. Codex has no enabled catalogue adapter.

The [Copilot catalogue mapping](../src/Kora.Windows/Dependencies/CopilotCatalogueModels.cs) uses the SDK display name, its data-retention warning plus warning and informational messages as the notice, and its billing multiplier. Models advertising reasoning efforts offer a selectable **Provider default** (no effort sent) plus each exact advertised effort; others offer one provider-managed default. Context stays one provider-managed default unless the model publishes long-context pricing; then each tier is an exact option ([MS8](#copilot-context-tiers)). Each (model, effort, context) combination gets its own prepared execution account. The Copilot catalogue revision remains derived from the eligible model IDs only, so display or effort metadata changes do not invalidate saved tuples; removed efforts still fail exact resolution and the runtime rechecks `SupportedReasoningEfforts` before dispatch.

The [provider settings tools and explicit refresh](Internal_Model_Tools.md#provider-settings-observations-proposals-and-explicit-refresh) share these rules. Native/activated commands browse a service's current models without changing the saved default. Refresh revalidates the selected runtime or fetches a complete hosted Models catalogue with an already current approved account; it never signs in, downloads, generates or substitutes. A changed binding leaves the saved tuple unresolved until explicit selection. Original local Session requests beginning `ask about AI service settings: ` use five isolated provider callbacks, not the ordinary six-tool mode. Inert model proposals require fresh original-user review and separate audited confirmation; failed model continuations withdraw only their own volatile proposal.

The installation-only [Windows observation](../src/Kora.Windows/Dependencies/WindowsOllamaInstallationObservation.cs) reuses the supported per-user executable path from setup but not `InspectAsync`: that existing method queries version/tags and can describe an unknown responding endpoint.
Regular-file metadata establishes only installation observation; missing, inaccessible or reparse state cannot establish readiness. Settings does not start a server or probe an endpoint.

Saved selections are never silently replaced after installation removal, model retirement, account change, catalogue drift or expiry. A service may persist as desired while unresolved.
A tuple is effective only when every exact ID matches the current account/revision/catalogue; dependent choices are never substituted. Resetting one service's tuple retains all others; app-service reset re-observes installation and retains all tuples.

Schema-1 `provider-profiles.json` and its unconfirmed-write fence use `IApplicationDataPaths` and the shared atomic store. Malformed, unknown, noncanonical, oversized or unconfirmed saved state throws `InvalidDataException`.
Original intent, current owning unlocked host, session/generation, privacy, channel/call revision, requested/terminal typed audit, save/readback and completed control receipt precede confirmation. Interrupted outcomes require explicit inspection/repair, not retry or rollback claims.

The [provider-neutral host consumer](../src/Kora.Application/Dependencies/ModelTurnHost.Profile.cs) re-resolves the app tuple on subsequent eligible policy-bound turns, retaining the existing mode gates.
Admitted turns capture immutable profiles and the original live issuing request, not a completed child activity. App edits do not reroute/cancel/retry them; account/catalogue/installation loss before dispatch fails closed without substitution.

The legacy buffered fallback reasoner is retired; these controls do not restore it. Qualification and final-request egress gates remain independent of resolved saved tuples ([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).
Durable exact-session inheritance/overrides and explicit Local/Copilot/Claude request-only tuples are delivered below through the [shared request consumer](../src/Kora.Application/Dependencies/ModelTurnHost.LocalRequestProfile.cs).
Generic unscoped model directives remain deferred, never app-scope aliases.

- [Domain/persistence tests](../tests/Kora.Core.UnitTests/Providers/ProviderProfilePreferencesTests.cs) and [audit/failure/tuple matrix](../tests/Kora.Application.UnitTests/Configuration/ProviderProfileConfigurationServiceTests.cs) exercise exact state.
- [Actual UI routing](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ProviderProfiles.cs) and [subsequent-turn consumer tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ProviderProfiles.cs) exercise admission and immutable capture.
- [Individual field failures/atomic save](../tests/Kora.Application.UnitTests/Configuration/ProviderProfileFieldConfigurationTests.cs) and [real native/exact/current-name activated review](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ProviderFields.cs) cover compatible retention, incompatible-base recovery, cancellation, stale confirmation and no provider execution.
- [Private SQLite/composition tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteProviderProfileConfigurationTests.cs) use deterministic installation/catalogue boundaries, not live endpoints/accounts/devices.

Runtime/provider experiment disposition remains **retain** because
`eng/RuntimeValidation.Common.ps1` consumes its profiles and RT1/RT2/PV1 retain
unique native/account evidence. This does not retain the retired manual-proof
harness or require more trials for rejected local-inference candidates.

### Session overrides and effective resolution

#### Delivered exact-session sparse policy

The former provider overrides pane is retired. Chat exposes the model picker for the selected conversation. [Exact typed/current-name activated syntax](../src/Kora.Application/Configuration/SessionProviderProfileCommand.cs) retains the [original-user review service](../src/Kora.Application/Configuration/SessionProviderProfileConfigurationService.cs) bound to the immutable session ID, current generation/policy revision, saved sparse fields, proposed fields and current account/catalogue provenance.

Each unset session field uses the defaults captured for that chat, not current Settings. Explicit service selection may remain desired/unresolved; model/reasoning/context selections require exact current advertised objects and their service/account/catalogue/model binding. Effective resolution first chooses the session service or captured selected service, then that service's captured tuple and sparse fields. Cross-service/account/revision/model-dependent choices fail closed; missing effective fields never substitute another tuple.

Single-field model/reasoning/context review derives a complete candidate from the current resolved effective tuple, retaining both other exact choices. Native dependent pickers use the effective model, independently of the complete-profile recovery draft. The short exact setter supplies only the addressed field ID, exact session, account and catalogue revision; separate confirmation reviews old/new whole effective tuples and saved/proposed sparse policy.

Only the addressed field becomes explicit; all other null/explicit values and service remain unchanged. Incompatible models, unresolved effective tuples or rebinding previous explicit dependents require reset or complete-profile review, never first/default choices or silent clearing. The sparse result must resolve to the reviewed candidate against the same captured defaults.

Individual reset clears only that field back to the chat's captured defaults. A whole-chat reset clears all four and deliberately captures the current confirmed **For new chats** choices once. Session writes never change app preferences, and later Settings edits apply only when creating a new chat. No exact/selected eligible session means select one, not an app fallback. Existing `settings.providers.*` routes stay explicitly app-only.

[Interaction schema 9](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ProviderProfiles.cs) stores bounded canonical schema-1 sparse policy in the existing private consolidated SQLite authority, with original-user intent, host-issued revision, exact generation, typed requested/terminal audit, save/readback and terminal control receipt.
The requested receipt precedes a provisional held save. Exact readback precedes atomic publication of policy authority, terminal audit and successful control receipt. Unresolved requested/save outcomes hold the old/new desired policy across restart; cancellation after known completed COMMIT never claims rollback.

Schema 26 captures the original confirmed app preferences for retained legacy sessions before exposing any preference writer, preserving existing sparse policy bytes and audit digests. A sparse service override uses its actual provider's prior tuple. A captured unset service or missing tuple stays unset or missing; malformed/unconfirmed preferences cannot seed a snapshot. Creation stores confirmed defaults in the same transaction as the new chat. Disposition and retention delete captured defaults and overrides with the session, not app preferences or other sessions.

Native selection epochs, original activated input/call/privacy/private ownership, generation/policy/app revision and catalogue/account drift invalidate confirmation. Unknown storage/audit/receipt outcomes remain unavailable with explicit inspection/repair guidance, not retry/reset, rollback or substitution claims. Passive displayed drafts do not supply policy/dispatch authority.

[ModelTurnHost](../src/Kora.Application/Dependencies/ModelTurnHost.Profile.cs) actually reads the addressed session policy for subsequent provider-neutral admissions and captures immutable effective tuple/catalogue binding and session-policy revision. Admission rechecks the policy observation; later session/app edits never reroute/retry/cancel an admitted turn. Before dispatch, current private session/task/control authority and newly observed catalogue/account/installation are revalidated without re-resolving desired policy.

Production catalogues still advertise **no models**; model-dependent native save controls stay unavailable. There is no authentication, adapter composition, network/inference, egress, general execution, recall/context assembly or larger-resource permission. LocalOnly, LocalFirst/manual exact handoff and independent envelope ceilings remain unchanged. These controls do not revive the retired fallback reasoner ([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).

[Portable sparse rules](../tests/Kora.Core.UnitTests/Providers/SessionProviderOverridesTests.cs), [shared review tests](../tests/Kora.Application.UnitTests/Configuration/SessionProviderProfileConfigurationTests.cs), [real private SQLite migration/failure tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteSessionProviderProfileTests.cs), [native consumer](../tests/Kora.Windows.IntegrationTests/SessionsProviderProfileTests.cs) and [turn capture tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ProviderProfiles.cs) qualify this bounded feature, not provider qualification.

[Single-field workflow tests](../tests/Kora.Application.UnitTests/Configuration/SessionProviderFieldConfigurationTests.cs) and actual native/private composition and typed/current-name activated routes retain the same schema, writer, audit/readback, preview bound and subsequent-turn consumer. Retained experiments are unchanged; these deterministic assertions do not establish RT1/RT2/PV1, offline CPU/inference, containment, hardware, installation or accessibility qualification.

Broader natural-language multi-action examples remain proposed, not interpreted commands. In particular, “Use Claude and summarize” does not execute a combined directive or silently change the app profile.

#### Delivered local request-only profile

The [request-only command](#readable-request-only-model-selection) uses the unchanged composer input, independently of the chat model picker.
The review discloses the exact Active destination, model, options, original channel, input and expiry before separate confirmation. On-device execution uses the [ordinary local conversation/instruction-scope owner](../src/Kora.Application/Hosting/SessionConversationService.LocalRequestProfile.cs). Cancel submits and writes nothing.

Exact typed/current-name activated `session request once <session-id> <generation> <metadata-revision> <local-account-id> <catalogue-revision> <model-id> <reasoning-id> <context-id> -- <original body>` uses the same original-user request review and separate `session request confirm`/`cancel`. The body is not rewritten or relabelled; native confirmation of voice input preserves its original admission.

The host issues a reference-owned single-use ephemeral capability bound to the exact input, destination generation, session policy, local tuple, source/control and app observation. Confirmation freshly observes metadata, policy, account/catalogue/installation and preferences before retention. Normal host qualification, resource admission, pre-dispatch source validation, joined cancellation, genuine answer retention and truthful terminal receipts remain authoritative. No preference store or session policy is written; subsequent requests use ordinary inheritance.

Unavailable production catalogues advertise no choices and no qualified adapter is enabled. This does not acquire models, qualify/enable a runtime, switch implicitly, add hosted fallback, broaden context/history, or introduce a global override system. Existing instruction-scope review is preserved.

#### Delivered hosted request-only profile

The same [composer review](../src/Kora/SessionsViewModel.ComposerRequest.cs) also accepts explicit **Copilot** and **Claude** service selection.
Name one advertised model/reasoning/context tuple for an existing account and separately review and confirm the unchanged original request. A new model request retires the previous review.

The [exact command](../src/Kora.Core/Commands/SessionCommand.Request.cs) adds an optional `local|copilot|claude` before the account ID in `session request once`; omitting it preserves the delivered local syntax.
Typed and current-name activated input share the same original-channel capability. Protected-call voice, privacy, authentication and provider-mode exceptions remain authoritative.

The [host consumer](../src/Kora.Application/Dependencies/ModelTurnHost.LocalRequestProfile.cs) binds the one-use capability to the exact retained request and complete tuple.
It reuses existing configured-profile admission, model approval, adapter authorization, tracing, cancellation/join and genuine answer retention. No app preference or sparse session policy is written; the next request resolves normal inheritance.

The selected hosted tuple, account/catalogue revision, session policy, metadata, original source, expiry and app observation are freshly revalidated at consumption and each physical-send boundary.
Request confirmation is never transmission consent: [each final byte disclosure](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs) still needs independent native approval. LocalOnly and LocalFirst/handoff restrictions are not overridden.

Denied, changed, deleted or unavailable profiles never substitute another model, enable credentials/runtime readiness, acquire context/history or retry. Hosted request-only execution is tool-free; local instruction-scope behavior and existing ordinary hosted operations are unchanged.
[Deterministic host regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.HostedRequestProfile.cs) and [configured Claude transport regressions](../tests/Kora.Windows.IntegrationTests/HostedClaudeSessionRequestTests.RequestProfile.cs) establish implementation behavior, not production enablement.

#### Readable request-only model selection

`Use <model> [from <service>] [with <effort> effort and <size> context] for this request only`
selects one exact advertised Local/Copilot/Claude tuple for the existing unsent
composer text in the unique foreground conversation. Resolution uses cached
catalogues and the shared spoken-name matcher; multiple models or options require
explicit names, never a guess or persistent-model-change fallback.

The desktop reuses the full composer review and `SessionRequestCommandService`,
not a next-request override. `confirm request model` / `cancel request model`
address only that review; native composer confirmation preserves its original
typed/activated-voice channel. Voice requires complete model/destination/options
readback before exposing confirmation. Original composer bytes/revision, selected
session, foreground surface, input admission, expiry and ordinary exact-profile
consumption remain authoritative. No app/session preference is written; later
requests use ordinary inheritance. Compound model-selection-and-dictation,
Codex and model-origin selection are outside this slice.

#### Exact sparse session-provider copy implementation - 2026-10-19

The typed or activated command `copy providers.session.profile from <source-session-id> to <destination-session-id>` invokes `SessionProviderProfileConfigurationService.ReviewCopy`, then the existing separately admitted `Confirm`. The source is passive configuration data from exact admitted metadata; only a distinct, explicit, active destination receives a fresh host-owned original-user request. Reviews disclose both complete sparse policies, both session/generation/policy observations, current app revision and source/destination effective/unavailable state with account/catalogue provenance. Confirmation tokens are reference-owned, single-use and expire after five minutes or relevant catalogue expiry.

The action copies the original immutable `SessionProviderOverrides`, never `Effective`. Every null/inherit flag and explicit field/binding is preserved. Service-only/all-inherit unavailable policy can be reviewed honestly; a bound dependent policy must still resolve against the exact current service/account/catalogue. Matching IDs/labels never rebind stale policy. There is no source credential/grant/approval/identity transfer, app write, login, provider execution, network or enablement.

Confirmation rereads both exact saved policies/lifecycles and reobserves catalogue/account/installation/app-policy/private-control state. Revision ABA, source/destination lifecycle drift, private/control changes, edits/selections/cancel/close, expired or forged/reused tokens fail closed. The existing `ISessionProviderProfileStore.CommitProviderProfile` accepts the optional reviewed source fence: the same private destination transaction/audit writer rereads that source on its owned connection at every requested/save/terminal commit boundary. Its revision, lifecycle, sparse bytes and nonheld state must still match; no source control/audit mutation occurs. Even an identical-value copy uses the existing destination revision and terminal receipt.

Storage/audit/readback uncertainty keeps the existing destination durable hold and inspection-only recovery; no retry or rollback claim is added. [Portable workflow tests](../tests/Kora.Application.UnitTests/Configuration/SessionProviderProfileConfigurationTests.Copy.cs), [typed/activated consumer tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.SessionProviderCopy.cs), [private SQLite boundary tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteSessionProviderProfileTests.Copy.cs) and [command integration tests](../tests/Kora.Windows.IntegrationTests/SessionsProviderCopyTests.cs) cover the configuration path, not runtime/provider E/Q qualification.

A Kora work session may store a sparse override of hosted service, model,
reasoning level, and context size. Each field is either **Inherit app setting**
or an exact catalogue-backed value. The effective profile for a new hosted turn
is resolved in this order:

1. explicit admitted turn choice, when the interaction intentionally requests
   a one-turn change;
2. the addressed session's override for each field;
3. the application-level service and that service's saved tuple.

**Session is the default mutation scope.** An unscoped model directive such as
"Use Claude" or "Use high reasoning and summarize this" updates the addressed
session. The host validates and commits that session-policy revision before it
admits the remaining requested action, which is then bound to the resulting
effective profile. Failure, cancellation, stale authority, or uncertain audit/
storage outcome while applying the override prevents the action from running.

One-turn scope requires explicit language such as **for this request only** or
**once**. Application scope requires explicit language such as **make this my
app default**. A command that does not address an existing eligible session
cannot silently fall back to application scope; Kora asks the user to select or
create a session.

An unspecified model/reasoning/context value always comes from the captured
tuple for the effective service. Changing only the session service uses that
service's captured tuple unless the session overrides dependent fields. Invalid
cross-service combinations are rejected; IDs and labels from one catalogue
cannot be reinterpreted in another.

A whole-chat reset applies the current confirmed defaults once. Clearing one
field restores that field from the chat's captured defaults. Session choices are
durable, included in session retention/deletion, and never promoted back to
application defaults implicitly. Application-setting changes do not rewrite or
change the effective choice of an existing chat.

Turn admission captures one immutable effective profile and catalogue revision.
Changing application defaults or session overrides never mutates, retries,
reroutes, or cancels an admitted turn. The next turn resolves again. If the
captured service becomes unavailable before dispatch, that turn fails
explicitly and requires a new choice; no fallback occurs.

Changing the session model leaves unsent composer text unchanged and sends
nothing. A later explicit ordinary on-device Send now includes eligible earlier
USER/ASSISTANT text from the same active conversation path, even without a prior
retry. Whole-message input bounds and visible omission notices apply
([continuity contract](Interaction_And_Sessions.md#ordinary-on-device-conversation-continuity)).
Existing Copilot/Claude history eligibility and physical-send disclosure checks
are unchanged; selecting an online model never makes local-only answers eligible.

### Voice and UI interaction

The shared configuration workflow provides equivalent UI, exact-command and
activated-voice operations. Examples include:

- "Use Claude by default."
- "Which models can I use with Copilot?"
- "Use `<advertised model label>` with high reasoning and the 128K context."
- "For this request only, use `<advertised model label>`."
- "Use Copilot for this session."
- "Use the app model for this session, but set reasoning to low."
- "Use app defaults for this session."
- "What model is this session using?"

Natural language may identify a displayed option, but the host resolves it to
one exact option ID in the current draft catalogue. Ambiguous labels produce a
question; unavailable values produce an explanation and the currently
available choices. The model cannot invent or self-select a service, model,
reasoning level, context size, scope, account, or catalogue revision.

Before confirmation, UI and voice feedback show the scope (**This session** by
default, **App default**, or explicit **Next turn only**), service, account label safe for
display, model, reasoning, context, inherited fields, remote-processing effect,
and catalogue freshness. After a change, Kora reports the saved override and
the effective profile separately. Session headers and every hosted response
show service/model provenance; reasoning and context configuration are
inspectable in turn details without exposing hidden reasoning content.

Remote-enabling changes and account/service changes follow the existing exact
confirmation and egress rules. Protected-call restrictions may require a fresh
UI-originated change. Read-only discovery remains available when mutation is
blocked. The proposed [direct native composer pick](#direct-native-composer-pick)
is the only route that applies a session change without a separate confirmation step.

### Per-provider model selection increment - 2026-12-04

Status: **proposed design; the read-only status phrases and typed unavailable reasons (MS1), the composer picker with direct native picks (MS2), spoken/typed model changes with readback and confirmation (MS3), pinned models with the shared picker in Settings (MS4), the session model tools in the explicit local provider-settings mode (MS5), per-model binding with the changed-since-chosen notice (MS6) and Claude retiring models (MS7) are implemented**, as are the two gaps left after MS1-MS3: [on-device-only chats](#on-device-only-sessions) and [numbered model lists](#numbered-model-lists). It applies the
[accepted D11 decisions](Decision_Register.md#per-provider-model-selection---2026-12-04-d11),
including the [per-model binding](#per-model-binding) and
[retiring models](#retiring-and-deprecated-models) changes approved on
2026-12-04. Delivery slices are in the
[roadmap](Implementation_Roadmap.md#proposed-model-selection-increments---2026-12-04).

**Admission.** Approved outcomes: voice-controlled AI interaction with
equivalent native controls, model-proposed settings changes through host
validation, and explicitly admitted hosted models. Scenario: a user signed in
to Copilot and Claude chooses the current session's model from the composer, says
"Use Copilot" to switch service and gets their Copilot default, and recovers
explicitly when a saved model disappears. This is host-owned because catalogues,
account binding, session policy, audit and voice confirmation are host authority.
Layout is owned by the [composer model picker](UI_Workspace_And_Windows.md#composer-model-picker---proposed-2026-12-04),
phrases by [AI services and models](OOTB_Phrases.md#ai-services-and-models) and
tools by [session model tools](Internal_Model_Tools.md#session-model-tools---2026-12-04).

#### Per-service defaults and service switching

Each service keeps its own app tuple (model, reasoning, context), as delivered.
Choosing a service for a session, whether "Use Copilot" or the composer's
**Copilot · App default** row, is one sparse session change: service = Copilot
and model/reasoning/context = **Inherit app**. Effective resolution then uses
Copilot's app tuple; other service tuples and app preferences are unchanged.
Clearing the dependent fields in the same commit prevents a Claude model from
remaining explicit under Copilot and failing as a cross-service choice.

If that service's app tuple is missing or does not resolve, the new composer
and spoken routes do not save a known-unresolved session. They report the reason
and offer recovery: list models, pick one, or set a default in Settings. The
existing exact `set providers.session.service` command keeps its delivered
desired-but-unresolved semantics.

"Make `<model>` my default for Claude" edits only the Claude app tuple through
the delivered app field workflow; it does not change the app default service.
"Use Claude by default" changes only `settings.providers.default-service`.

#### Direct native composer pick

A pick in the composer of an exact named session by the original local user
applies immediately as one sparse session-policy commit through the existing
[session provider writer](../src/Kora.Application/Configuration/SessionProviderProfileConfigurationService.cs).
It retains requested and terminal typed audit, save/readback, the terminal
control receipt and a new policy revision. Only the separate review and
confirmation step is removed, and only for this native route.

- **Fences.** The commit binds the session ID, generation and policy revision
  observed when the popup opened; the picked row's catalogue snapshot, account
  and model binding; the app preference revision; private owner, privacy and
  control state; and the popup's selection epoch. Any drift writes nothing,
  refreshes the popup and states what changed.
- **Fields.** A model row sets service and model. The current effective
  reasoning and context are kept only when the new model advertises the same
  exact option IDs. Otherwise a control's only option, including a
  provider-managed value, or the one option the service marks as its provider
  default supplies that exact value
  ([2026-12-07 decision](Decision_Register.md#provider-defaults-filled-in-when-a-model-is-chosen---2026-12-07));
  this is not substitution. A control with several options and no default opens
  the detail view, and **Apply** stays
  unavailable until the user chooses. A detail-view Apply makes each chosen
  field explicit. The **App default** row sets service and clears dependents;
  **Use app defaults for this session** clears all four fields.
- **Scope.** Session only. The picker never writes app defaults, never creates a
  request-only choice and never changes `settings.providers.default-mode`.
  A deliberate online row activation or detail-view **Apply** also supplies this
  exact chat's eligible USER-history processing decision, without a second
  confirmation ([decision](Decision_Register.md#native-model-selection-confirms-this-chats-online-processing---2026-12-13)).
  Unknown mode and independent host restrictions remain blocked.
- **Timing.** Admitted or running turns keep their captured profile; the pick
  affects the next admission. The chip shows the saved policy for the next turn,
  and each response keeps its own provenance.
- **Exclusions.** Voice, typed exact commands and model tool proposals keep
  readback or review and separate confirmation. Composers without an exact
  session, such as Auto-route, show no picker.
- **Uncertainty.** An unknown audit, save or readback outcome uses the existing
  durable hold and inspection recovery; the chip shows the held state, not
  either value as current.
- **Unconfirmed legacy choice.** Only a legacy save whose interrupted change
  can't be excluded is marked `RequiresFreshPick` (always also held). The chip
  shows **Choose a model again** and the saved choice stays visible as data,
  never as the current tuple. Only an explicit complete native picker row or
  detail **Apply** supersedes it through
  `ISessionProviderProfileStore.RecoverProviderProfileAsync`, keeping the
  chat's captured baseline. Starting-model, reset, copy, voice, typed and
  model-tool routes stay refused. Like any native online pick, an online fresh
  pick in a chat that doesn't already allow online models also records a fresh
  `AllowEligibleHistory` from that pick alone (user decision 2026-12-31); any
  other pick keeps `ExistingSessionMode`. The need is judged from the chat's own
  mode, never from the held profile's unconfirmed processing value, and no
  on-device step is required first. Unknown mode or an unavailable history
  review refuses the pick with the hold kept. No legacy processing permission is inherited,
  and ordinary runtime holds and missing baselines keep their existing
  inspection recovery. Confirmed chats never ask again.

The pick is a deliberate exact UI action naming the service and model. Rows
for online services say that requests are sent to that service, so the existing
"deliberate exact voice or UI confirmation" rule for remote-exposure changes is
met by the pick itself. Each physical send still follows the
[automatic audited send policy](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27).

#### Unavailable selected or default models

Settings, the composer and spoken feedback share one typed availability result
for each saved and effective tuple. None of them substitutes a nearby model,
option, service or local provider.

| Reason | Shown as | Recovery offered |
|---|---|---|
| Signed out, or credential rejected | "Sign in to Claude to use Sonnet 5.5" | **Sign in** opens the native sign-in window; voice may only open it |
| Catalogue stale, expired or refresh failed | "Claude's model list is out of date" | **Refresh** (never signs in, downloads or runs inference) |
| Model no longer offered: removed, retired, entitlement or policy change | "Sonnet 5.5 is no longer offered by Claude" | Choose another model; **Use app default** when that resolves; reset the session field |
| Saved option no longer offered | "High effort is no longer offered for Sonnet 5.5" | Choose an option in the detail view |
| Chosen model changed: its advertised options or admission limits differ from when it was saved | "Claude changed that model's options or limits" | Choose again; the old choice stays visible |
| Binding changed: different account, or a schema-1 choice's catalogue revision changed | "Your Claude account or model list changed" | Choose again; the old choice stays visible |
| Local runtime not running, not admitted or not qualified | Existing local runtime status | Existing local runtime recovery |
| Saved service is no longer supported | "Your saved service is no longer supported." | Choose an available model explicitly |
| Hosted use blocked by on-device-only mode | "This session uses on-device models only" | Choose an on-device model, or change the mode in Settings and start a new session |
| Saved state unknown, held or malformed | Existing inspection state | Existing inspect/repair recovery |

- Saved and effective states stay separate. Settings shows each service's saved
  tuple with its reason and recovery actions. The composer chip shows the
  effective tuple with an **Unavailable** marker, and its accessible name
  includes the reason.
- A model-bound submission whose effective profile is unavailable is refused
  before admission with the reason, and the composer draft is kept.
  Deterministic commands and phrases still work, so switching away from a
  broken model never depends on that model.
- A turn admitted before the loss fails explicitly at dispatch with the same
  reason. A provider "model not found" or entitlement rejection triggers the
  existing drift refresh and marks the choice unavailable. Nothing resends,
  retries or reroutes the turn.
- Spoken feedback names service, model label, reason and one or two recovery
  phrases, for example: "Claude Sonnet 5.5 isn't available for this session
  because your Claude sign-in expired. Say 'sign in to Claude' or 'use the app
  default for this session'." It follows the
  [speech-output policy](Call_Aware_Speech.md#default-behaviour), always has a
  visual equivalent and never speaks account or catalogue identifiers. Audit
  and diagnostics record typed reason codes, not labels or conversation content.

#### Spoken model names

A [deterministic host resolver](../src/Kora.Core/Providers/ProviderSpokenNames.cs)
maps spoken names to exact catalogue IDs without a model. It reads only the
current catalogue snapshots and the addressed session; the
[change workflow](../src/Kora.Application/Configuration/ModelChangeWorkflow.cs)
owns readback and confirmation.

- Matching normalizes case, punctuation and spoken numbers ("five point five"
  matches "5.5"). It compares the display label, the exact model ID and the
  label without a leading service or vendor word ("Claude Sonnet 5.5" also
  matches "Sonnet 5.5"). Exact token matches win over prefix matches; a named
  service limits the search to that service.
- Exactly one match produces the complete readback. Several matches present a
  [numbered list](#numbered-model-lists) instead of guessing. No match says the
  model isn't offered. There is no similarity-score choice or model-assisted
  guessing.
- Effort and context phrases ("with high effort", "the 1M context") match only
  the resolved model's advertised option labels and IDs. A model needing a
  choice Kora won't keep asks for it; app defaults then point to Settings.
- Mutations use complete readback, currentness revalidation, the typed voice
  channel and a separate `confirm model change` (or `cancel model change`) per
  the [voice-for-everything decision](Decision_Register.md#voice-for-every-kora-controlled-interaction---2026-12-03-d9).
  Confirmation must use the reviewing channel, and a session review applies only
  while the same session is still addressed. Forbidden or failed readback retires
  the review. Read-only phrases need no confirmation.
- Spoken lists put pinned models first, read at most six labels and then offer
  "say 'more Claude models'". The full list is always shown visually.

#### Numbered model lists

Implemented 2026-12-05, closing the presented-list gap left after MS3. When a
session or app-default model name matches several models, the
[change workflow](../src/Kora.Application/Configuration/ModelChangeWorkflow.cs)
reads back at most six numbered entries, pinned first (MS4 order), and how many
more match. It holds exactly those entries; nothing is saved or reviewed yet.

- **Answers.** "Number two" or "option 2" (spoken or digits) chooses that held
  entry. A name is always resolved afresh against the whole current catalogue
  and retires the list, so an unlisted model is never swapped for a listed one
  that shares a prefix. Number phrases are only interpreted while an unexpired
  list waits, so they don't capture ordinary input otherwise.
- **Binding.** The list belongs to the channel that asked and, for a session
  change, the session then addressed; an app-default list belongs to that service.
  It expires after two minutes. A different channel, a different session or
  expiry retires the list and changes nothing. A number out of range keeps it.
- **Currentness.** An answer re-inspects the session or refreshes the app
  snapshot. The entry continues only while its service is listable and the
  same model ID is offered with an equal per-model binding; otherwise the user
  is asked to say the name again. The chosen entry then takes the ordinary path:
  the pick rules (including the on-device-only refusal), the complete readback
  and a separate same-channel `confirm model change`.
- **Retirement.** Any other model-change phrase, `cancel model change` or
  `confirm model change` retires the list. A list that can't be read back
  completely under the speech policy is retired, like a readback.

#### On-device-only sessions

Implemented 2026-12-05, closing the picker and voice gap left after MS2/MS3;
turn admission already refused hosted dispatch.

- **Mode.** A read-only [session mode view](../src/Kora.Application/Configuration/ISessionProviderModeSource.cs)
  reports the session's seeded session policy mode, otherwise the device mode its
  next turn would be seeded with. The
  [conversation host](../src/Kora.Application/Dependencies/ModelTurnHost.ConversationRoute.cs)
  supplies it, combining the stored processing decision with the unchanged live
  policy anchor. Only a confirmed seeded default may be lifted. Without that
  explicit decision, `LocalOnly` and an unconfirmed mode (`Unknown`) restrict the session
  to on-device models; `LocalFirst` and `HostedPreferred` do not. This is
  presentation only and grants nothing.
- **One verdict.** Inspection records the restriction on the session draft and
  reports an online effective service as the typed `OnDeviceOnly` reason, ahead
  of that service's own state. The picker, chip, "Which model is this session
  using?", the pick rules, the MS3 phrases and the MS5 session tools all use it.
- **Picker.** Online groups stay listed with their service identity and **Online**
  label. Deliberate row activation or detail-view **Apply** authorizes this exact
  session to use the chosen online model with eligible earlier USER messages,
  including messages previously processed locally, without another prompt.
  Local/unknown-source ASSISTANT answers and protected sources stay excluded;
  selection sends nothing. Unknown mode or an
  independent host restriction keeps rows disabled with the reason. Pins still work because pins select nothing. An
  online group's status names that service's own problem first, such as a
  missing sign-in, then the session's restriction, so its advice is never circular
  ([group status](../src/Kora.Application/Presentation/ModelSelectionText.cs)). Every
  row's accessible name is composed in the Application layer from its label,
  badges (cost, **App default**, **Current**, **Unavailable**), provider notice
  (such as Copilot advisories or a Claude retirement date; a Copilot "planned
  deprecation date" sentence is shown as "Retiring on" and a local long date) and any unavailable
  reason, so screen readers hear what the row shows.
- **Voice and typed.** Explicit online picks keep the processing review and
  history disclosure, with original-channel readback and separate confirmation.
  Unknown mode, independent policy and protected-call restrictions cannot be
  bypassed by confirming through another channel. Resetting app defaults remains
  available and does not create processing authorization.
- **Fence.** A native pick or a confirmed change that names an online service
  re-observes the mode before and inside the audited commit, so a session that
  became on-device only after the readback keeps its model. Clearing overrides
  is never blocked.
- **Recovery.** Choose an on-device model, or choose an available online model
  within this same session. No new session or global mode change is required.
- **Persistence.** The private profile's schema-3 wrapper stores desired choices
  and `SessionHostedProcessingAuthorization` together under one audited revision.
  Legacy schema-1/2 payloads retain exact bytes and existing-mode semantics.
  The processing field is not inside copyable `SessionProviderOverrides`:
  copying preserves destination authorization, and initial preparation cannot
  grant it. Later model choices and reset preserve the session's decision.
- **Turns.** Future-choice revisions do not revoke admitted turns. Captured
  account/model bindings and the original live policy anchor remain authoritative,
  including during hosted history validation. Actual policy, privacy, session,
  account, permission, source or nonheld-store loss still refuses continuation.
- **Settings.** The shared picker in Settings > Providers edits app defaults,
  which aren't tied to a session, so its rows are not greyed.
- **Exact commands.** The exact `providers.session.*` commands and the Sessions
  provider-override review keep their delivered desired-but-unresolved
  semantics: they show the `OnDeviceOnly` reason through the same draft but may
  still save an online choice, which turn admission refuses.

#### Pinned models

Pins are a device-local presentation preference: an ordered list of exact
model IDs for each service, at most 16 per service, stored under
`IApplicationDataPaths` through the shared atomic preference store. The domain
type validates IDs with the existing provider ID rules; malformed saved data
throws `InvalidDataException` and offers **Reset pinned models**.

Pins are not bound to an account and confer no selection, resolution or
authority. A pinned model missing from the current catalogue appears under
**Pinned** as unavailable with **Unpin**. Pinning is not a settings proposal and
writes no security audit; diagnostics stay content-free. "Pin Sonnet 5.5" and
"Unpin Sonnet 5.5" are acknowledged without confirmation.

Implemented (MS4): the [domain type](../src/Kora.Core/Providers/PinnedModels.cs)
owns the canonical schema-1 format and validation, and the
[pin owner](../src/Kora.Application/Configuration/PinnedModelService.cs) re-reads
the saved list before each change, so external corruption is reported rather
than overwritten. Unreadable pins hide pin toggles and offer **Reset pinned
models** in the composer and Settings; logs record only the failure type. Spoken
lists order available pins first and restart paging when pins change. "Unpin"
also matches a pinned ID the catalogue no longer offers. Pinning in a session
restricted to on-device processing is unaffected because pins select nothing.

#### Catalogue presentation fields

Popup badges come only from inert, bounded, display-only catalogue fields:
`Notice` and `CostMultiplier`, populated for Copilot by the
[Copilot catalogue mapping](../src/Kora.Windows/Dependencies/CopilotCatalogueModels.cs),
and the Claude retirement notice below. They never affect resolution,
admission or authority. Kora adds its own **App default**, **Current** (this
session's effective model), **Online** and **On this device** markers.

The [picker](../src/Kora.Application/Presentation/ChatModelPicker.cs) orders
unpinned choices within a service in Chat, Settings and Automations. Direct
Claude uses release time. Copilot's SDK doesn't define a release timestamp,
and Ollama's modification time isn't a release date. Instead Kora groups
these models by when it first saw them. Newer groups come first; unknown
dates (`DateTimeOffset.MinValue`) come last. Ties use display name (ordinal,
case-insensitive), then exact model ID. Sorting changes neither the underlying
catalogue nor the selection or saved pin order.

[Local discovery](../src/Kora.Application/Configuration/LocalModelDiscovery.cs)
uses one UTC instant for an admitted picker refresh batch. The atomic local
preference store keeps only timestamps and hashes of service, account and
exact model ID for each service's latest successful list (at most 64 entries).
Reordering or restarting preserves dates. A successful list drops missing
entries, so a returning model is new. Failed, unavailable and locked checks
do not replace the saved list. Unreadable history leaves dates unknown; it
never prevents selection or authorizes a model, account or request.

#### Per-model binding

Approved 2026-12-04 with the non-blocking notice option; implemented in MS6.

**Problem.** Saved tuples bind the whole-catalogue revision.
[Copilot](../src/Kora.Windows/Dependencies/CopilotAccountBroker.SignIn.cs) hashes
the eligible model-ID set and
[Claude](../src/Kora.Windows/Dependencies/ClaudeAccountBroker.Authentication.cs)
hashes every entry's metadata.
[ProviderStableIdentity](../src/Kora.Windows/Dependencies/ProviderStableIdentity.cs)
derives each model selection identity from that revision, and
[ProviderProfileRules.Resolve](../src/Kora.Core/Providers/ProviderProfileRules.cs)
requires an equal revision. Any provider-side membership change, such as a
newly added model, therefore makes every saved app and session tuple for that
service unavailable. Decision 1 would then fail in ordinary use, and decision 3
would report false unavailability.

**Design.**

- Each adapter computes a per-model binding digest over: service, account ID,
  exact model ID, the adapter-native request value for each advertised
  reasoning and context option, input and output ceilings, modality/vision,
  tool and streaming support, and any other admission constraint. Display
  labels, `Notice`, cost and other models are excluded.
- Saved tuples store account, model ID, binding digest, reasoning ID and
  context ID instead of the catalogue revision. Model selection identity is
  derived from the binding. This needs app preference schema 2 and a session
  policy migration.
- A tuple resolves when the catalogue is current, service and account match, a
  model with that ID has an equal binding digest and both option IDs are still
  advertised.
- The catalogue revision remains the snapshot identity for freshness, for
  review and confirmation tokens, for composer-pick fencing and for turn
  capture.
- Schema-1 tuples keep the whole-revision rule until the user next saves
  explicitly. Nothing is rebound or rewritten automatically at startup.
- A changed `CostMultiplier` or `Notice` on the chosen model since it was saved
  shows a non-blocking "changed since you chose it" notice in Settings and the
  composer. It does not make the choice unavailable.

**Security rationale.** The user approved requests shaped by one model and its
options under one account. Adding or removing other models does not change
that request. Account changes and any admission-relevant change to the chosen
model still make it unavailable, and a matching ID alone is never enough.
Behavioural changes behind an unchanged ID and metadata are undetectable under
both rules, so the change does not weaken detection.

Implemented (MS6):

- [ProviderModelBinding](../src/Kora.Core/Providers/ProviderModelBinding.cs)
  hashes service, account, model ID, each advertised option's ID, managed flag
  and input limit, plus adapter constraints: the
  [Copilot mapping](../src/Kora.Windows/Dependencies/CopilotCatalogueModels.cs)
  adds the context window, GitHub's default effort and vision admission; the
  [Claude adapter](../src/Kora.Windows/Dependencies/ClaudeAccountBroker.Authentication.cs)
  adds the output limit and image support; local admission adds the qualified
  model digest, runtime and qualification revision. Each model selection
  identity derives from its binding. The Copilot and Claude snapshot revision
  formulas are unchanged, so schema-1 choices are not reinterpreted.
- A [tuple](../src/Kora.Core/Providers/ProviderProfileTuple.cs) keeps every
  binding its fields were chosen under, and
  [ProviderProfileRules](../src/Kora.Core/Providers/ProviderProfileRules.cs)
  enforces each one. `Bind` makes explicit saves model-bound; review fences stay
  on the reviewed snapshot. `Capture` gives each admitted turn the exact current
  snapshot, so dispatch rechecks, handoff lineage and prepared Copilot execution
  accounts keep whole-snapshot semantics. `Combine` keeps an inherited or
  preserved schema-1 revision alongside a new session model binding, and a
  conflicting account, revision or same-model binding is a session conflict.
  `ModelChanged` reports a chosen model whose binding changed.
- App preferences stay byte-identical schema 1 while every tuple is
  snapshot-bound and use schema 2 otherwise. Session policy uses the same rule;
  existing audit-chained rows are never rewritten. The interaction store's
  version 22 admits schema-2 policy, and its migration refuses a downgraded
  store that already holds one.
- `PresentationChanged` compares the saved display fingerprint (notice and
  cost) and shows **Changed** on the composer chip, in its description and in
  the Settings service status. It never affects resolution.
- MS7: a Claude retirement notice is display-only `Notice`, so a model
  becoming deprecated is a non-blocking notice for saved choices, not a binding
  change.

#### Retiring and deprecated models

Approved 2026-12-04; the Claude change is implemented in MS7. Only the Claude
adapter changes catalogue membership:

- **Claude.** [ReadCatalogueAsync](../src/Kora.Windows/Dependencies/ClaudeAccountBroker.Authentication.cs)
  currently requests only `active` models and rejects any other lifecycle.
  Anthropic's Models API also reports `deprecated` models, which stay callable
  for existing users but are closed to new adopters, with `retires_at` and
  `deprecated_at` dates; `retired` models cannot be used. Kora requests active
  and deprecated models, lists deprecated models after active ones with the
  notice "Retiring `<date>`" (or "Retiring" when no date is scheduled) and
  excludes retired models. The 64-model bound applies to the combined list, and
  an oversized result still fails rather than truncating. This follows per-model
  binding, because under the whole-revision rule it would invalidate every
  saved Claude tuple once.
- **Copilot.** The [authenticated catalogue](Runtime_Provider_Feasibility.md)
  and each fresh turn require a positive context limit. An SDK model with no
  applicable policy is eligible; a supplied policy must explicitly enable it.
  GitHub's retirement advisories arrive in the SDK warning and informational
  messages that become `Notice`. The picker shows that notice text.
- **Ollama.** Local models have no provider lifecycle. A model becomes
  unavailable when it is removed or loses admission, which the unavailable
  reasons above already cover.

For every service, selection stays explicit: a provider rejection or removal
makes the choice unavailable without substitution.

Implemented (MS7):

- The [Claude adapter](../src/Kora.Windows/Dependencies/ClaudeAccountBroker.Authentication.cs)
  requests exactly `active` and `deprecated` models, and the
  [Models handler](../src/Kora.Windows/Dependencies/ClaudeSdkModelsHandler.cs)
  admits only that query profile. Lifecycle is the retirement signal: a
  `retired` entry is never listed (it still counts for duplicate-ID detection),
  an unknown lifecycle rejects the catalogue, and a past `retires_at` on a
  deprecated model stays a notice. The notice never reads the clock.
- The catalogue keeps active models in provider order, followed by deprecated
  models in provider order across all pages. The 64-model bound counts listed
  models only. Pickers sort within each lifecycle group using Anthropic's
  `created_at` release timestamp. Missing, invalid, offset-free and epoch
  values count as unknown and don't affect model availability.
- `retires_at` must be null, absent or an RFC 3339 date-time with an explicit
  offset; the notice shows its UTC date as "Retiring 5 January 2027". Any other
  value rejects the whole catalogue, because the SDK reads malformed values as
  unscheduled and date-only values in local time.
- The notice is excluded from the per-model binding and from the snapshot
  revision formula, which is otherwise unchanged. A chosen model becoming deprecated therefore stays available with
  the **Changed** notice; a newly listed or reordered deprecated model changes
  the revision, so schema-1 choices follow the whole-revision rule. The picker
  shows the notice text on the row. The display-only `IsDeprecated` and
  `ReleasedAt` fields are also excluded from binding and revision.

#### Copilot context tiers

Deferred on 2026-12-04 until the runtime supports tiers. On 2026-12-06 the
pinned SDK 2.0.1 surface was checked: `SessionInferenceOptions.ContextTier`
(`ContextTier.Default` / `ContextTier.LongContext`, wire `default` /
`long_context`) selects a tier at session creation; `Model.Billing.TokenPrices`
publishes `MaxPromptTokens` for the default tier and `LongContext` with its own
`MaxPromptTokens` and prices; and `session.Rpc.Model.GetCurrentAsync()` returns
the runtime's authoritative `CurrentModel.ContextTier` (also reported as
`SessionStartData.ContextTier`). The SDK documents that the session derives its
effective request limits from the selected tier. The product owner chose
enabled, fail-closed delivery under
[D13](Decision_Register.md#ordinary-capability-admission---2026-12-05-d13)
with a per-session runtime read-back instead of waiting for separate E
evidence. Implemented (MS8):

- The [Copilot mapping](../src/Kora.Windows/Dependencies/CopilotCatalogueModels.cs)
  offers a model with `LongContext` pricing two exact, selectable context
  options, `default` then `long_context`, each with its prompt budget as the
  input limit and a compact label such as **272K** and **1M** (exact token
  counts if the compact labels would collide). Option IDs are the wire values.
  Models without long-context pricing keep the single provider-managed
  `default`, unchanged and requesting no tier. `Model.SupportedContextTiers`,
  which the SDK reserves for providers without pricing, is not used because it
  carries no budget. A missing, non-increasing or out-of-range budget, or a
  negative or non-finite price, rejects the whole catalogue.
- The model `Notice` gains a display-only cost sentence from the long-context
  input and output price ratios, for example "1M context costs 2x the 272K input
  price and 1.5x its output price per token". Ratios above the shared
  1,000 cost bound reject the catalogue; missing prices give "may cost more".
  Prices are excluded from the binding, so a price change is the non-blocking
  **Changed** notice; option IDs, managed flags and budgets are in the binding,
  so adding, removing or resizing tiers makes a saved choice `ModelChanged`.
  The snapshot revision formula is unchanged.
- The [account broker](../src/Kora.Windows/Dependencies/CopilotAccountBroker.SignIn.cs)
  prepares an execution account for every advertised effort and context pair.
- Both the [answer runtime](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.cs)
  and the [tool transport](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.Tools.cs)
  recheck the saved context against the runtime's fresh model list through
  [one admission](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.Context.cs)
  and pass the exact tier in `CreateSessionOptions.Inference.ContextTier`.
  Before any send, `GetCurrentAsync` must report the same model and tier;
  for the default tier, no active tier (the standard window) is also accepted.
  Anything else is `Unavailable` with no send and no substitution. Reported
  context capacity uses the tier's prompt budget plus the output ceiling.
- Spoken changes use the existing "Use the {size} context for this session"
  route; "long", "default" or a label match exactly one tier.

Installed-runtime and account qualification remain unmeasured: the read-back
proves the runtime recorded the tier, not its served window or billing. No
1.0.114-or-later runtime was available for a local trial.

### Adapter and qualification boundary

Each Copilot, Claude, or Codex adapter must implement the same provider-neutral
turn protocol and catalogue contract, but qualify independently. Each must prove:

- final outbound request/context mediation, host-only tool authorization and
  sanitized tool-result continuation;
- no unmediated provider tools, automatic repository/workspace collection,
  durable provider memory, hidden retries, or cross-session conversation reuse;
- exact mapping and rejection behavior for model, reasoning and context
  options, including catalogue drift between review and dispatch;
- streaming, cancellation, timeout, quota/rate-limit, authentication, cost/
  usage reporting, diagnostics, storage and endpoint behavior; and
- isolation across accounts, sessions, concurrent turns and management work.

Failure or missing evidence disables only that adapter or affected capability.
It never weakens the common host contract or causes another hosted service to
be selected. Provider-specific SDK/CLI limitations may make reasoning or
context read-only, provider-managed, or the whole adapter unavailable.

## Local-First Handoff

Kora does not use a model's self-reported confidence as authority to disclose
content or select a hosted provider. Model confidence is not reliably
calibrated and can be confidently wrong.

Kora may offer hosted handoff only after an observable, typed condition such
as:

- the selected local runtime or required capability is unavailable;
- the complete admitted request cannot fit the qualified local context budget;
- required structured output repeatedly fails host validation within a fixed
  retry budget;
- a host-owned acceptance check establishes that the local result is
  insufficient;
- the task requires an explicitly hosted-only capability; or
- the user asks to use Copilot or requests a hosted second opinion.

A handoff offer states why local processing could not continue, identifies the
hosted destination, and previews the exact content classes and knowledge
excerpts proposed for transmission. The user can approve, decline, remove
items, continue locally with reduced scope, or start a separate hosted
session.

Provider unavailability, authentication failure, quota, timeout, cancellation,
and denied egress are explicit outcomes. Kora never converts them into a
success-shaped local or hosted fallback.

## Context Is Not Learning

Kora distinguishes four mechanisms that are often described as "memory":

| Mechanism | Lifetime and authority |
|---|---|
| Turn context | The bounded request sent to one provider for one model turn |
| Session history | Durable user-visible messages, tasks, decisions, and evidence associated with one Kora session |
| User memory | Small, deliberate, inspectable facts or preferences retained by Kora for later sessions |
| Knowledge sources | User-configured files or folders indexed locally and retrieved as cited evidence |

Ollama inference does not update model weights from conversations. Restarting
Ollama does not preserve conversation knowledge unless Kora retained and
selected it. Continuous training or fine-tuning is not the mechanism for
personal facts, preferences, project decisions, or source documentation.

Kora owns context selection for every provider. Provider conversation state,
SDK transcripts, caches, and native memory features cannot become a second
authority or an unreviewed durable store.

The [explicit mixed-context operation](../docs/reviewed-context.md) combines whole
original/assistant history, one enabled owned instruction and existing admitted
SESSION memories for one exact Active session. Complete review includes the
unchanged new request and total serialized budget; separate single-use confirmation
admits one local-only tool-free answer or cancellation. Source brokers and retention
remain independent; device-profile/model-proposed memories and provider qualification
are not implementation prerequisites or implicitly enabled capabilities.

The [complete-input recovery interaction](../docs/reviewed-context.md#recover-when-the-complete-input-is-over-budget)
keeps an over-budget original question and exact source selection private and
inert. The host measures the complete serialized envelope, explains which whole
optional messages or SESSION memories can be omitted, and requires an explicit
omission followed by a fresh complete source/input/destination review and separate
confirmation. The existing consumer still requires one whole history message,
one enabled instruction and one SESSION memory; missing required input cannot be
silently omitted. Removing a unit retires prior review/consent without renewing
the original source-read deadline. Expiry/revocation, source/session/channel,
privacy/owner/control and canonical model admission remain fail-closed. No
automatic shortening, reordering, summarization, provider change, larger context
window, new source purpose or persistence is introduced
([workflow](../src/Kora.Application/Hosting/ReviewedContext/MixedContextWorkflow.cs),
[behavioral evidence](../tests/Kora.Application.UnitTests/Hosting/ModelTurnHostTests.ContextBudgetRecovery.cs)).

Its [exact-answer Reply subset](../docs/reviewed-context.md#reply-deliberately-to-one-exact-assistant-answer) consumes one deliberately selected retained ASSISTANT answer without requiring or reading an instruction or memory. It uses the same history resolver, canonical LocalOnly evidence envelope and original-input submission. Complete source/new-input review and separate one-use confirmation never authorize future recall or hosted routing ([workflow](../src/Kora.Application/Hosting/ReviewedContext/MixedContextWorkflow.cs), [execution evidence](../tests/Kora.Application.UnitTests/Hosting/ModelTurnHostTests.AssistantReply.cs)).

## User-Governed Durable Memory

### Delivered explicit Device-profile operation

The D-014 [Chat memory controls](../src/Kora/ChatMemoryView.axaml) distinguish
**This conversation** from **This Windows account**. The latter is local to
the current Windows profile on this PC, with lifetime independent of the
originating chat. **Add memory...** requires a category and value followed by
**Review new memory**. **Edit memory...** warns before **Replace and review**:
replacement immediately removes the old value, even if the replacement is
later rejected or abandoned. **Accept review** does not persist the new value.
**Reject** remains available until the separate **Save memory** operation.
No save or copy grants model-use consent.

**Choose memories for a question...** starts with no selection. Only enabled,
admitted account memories are eligible. Select 1 to 16 explicitly and review
all exact values, categories, scope and the question. **Get answer on this
device** confirms one on-device, tool-free answer within two minutes. No
other sources, hosted fallback or ordinary Send reuse are allowed. Changed
selection, input, records, private access or expiry requires a new review.
The question and result follow conversation retention, not the account memory's lifetime.

The [Device-profile guide](../docs/profile-memory.md) describes the native
original-user propose, complete inspect/review, separate admission,
list/edit/disable/forget and later-conversation one-shot local-only answer.
The explicit profile route extends the authoritative memory transaction with
independent lifetime and profile-bound lineage. Existing session transactions,
typed commands, model proposals and session-context consumers remain
Session-only. No automatic recall, provider learning, Project/Source scope
or hosted disclosure is enabled. Historical session-only availability notes
below describe the earlier increments, not this explicit profile route.

### Explicit selected Session-to-profile copy

An original user can inspect one enabled, admitted Session memory, choose **Copy to this Windows account...**, check the exact value, category, source and independent lifetime, choose a fresh category and select **Propose copy**. **Accept copy** and **Save and turn on copy** are separate gestures within the same sixty-second review.
Separate acceptance and admission use the [existing profile admission owner](../src/Kora.Application/Memory/DeviceProfile/MemoryManagementService.SessionCopy.cs) and canonical store; the [complete native journey](../docs/profile-memory.md#keep-one-reviewed-session-memory-for-later-sessions) includes reopening and inspecting the distinct record, not only preparing a copy button.

The [Chat review owner](../src/Kora/ChatMemoryView.axaml.cs) presents the complete current review and the read-only result. A focus change cannot accept the review or authorize a save. Revalidate the original memory and current private surface before presenting results. Open **This Windows account** to inspect the saved copy separately.

Native root activation and effective ancestor visibility are observed for the entire handoff. Returning to a deactivated or hidden presenter does not renew late focus; source/surface currentness is rechecked after synchronous scroll callbacks and before focus. This presentation retirement neither cancels the independent admitted transaction nor changes its truthful adjacent status. In-flight cancellation retains the operation handle until storage joins. A copy committed before terminal/readback failure remains independently inspectable after restart; uncertainty never claims rollback or renews copy/use authority.

The [content-free copy lineage](../src/Kora.Core/Memory/MemorySessionCopySource.cs) records exact source identity/revision/session/generation, never copied authority. Live original input, current private owner/control/profile/session and expiry are checked across review; the [destination transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Memory.cs) compares the exact enabled source inside the same authoritative mutation.
Source edits, disablement, forgetting, deletion or replacement retire pending copy authority. The new value remains volatile until fresh separate review/admission; ordinary profile CRUD cannot admit an unvalidated copied candidate.

After independent admission, the source reference is provenance only. Original Session content, receipt, grants and lifetime remain unchanged; Session deletion does not delete the new profile memory. Existing global byte/count/identity bounds and no-eviction rules apply. Cancellation and uncertain storage/audit/readback remain held, not inferred rollback.
No automatic promotion, model recall/read, hosted disclosure, new scope, bulk transfer or generic import journal is added. Native original-user copy controls do not add a spoken/model promotion route. Later explicit one-shot local use remains the existing independent operation.

[Native journey and revocation tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SessionMemoryCopy.cs), [canonical storage tests](../tests/Kora.Windows.IntegrationTests/MemoryProfile/WindowsSqliteMemoryTests.SessionCopy.cs) and [application boundary tests](../tests/Kora.Application.UnitTests/Memory/DeviceProfile/MemoryAdmissionServiceTests.SessionCopy.cs) cover fresh classification/review, original preservation, restart, source races, independent deletion, capacity and failed outcomes.
These deterministic checks do not qualify or enable any provider, physical voice route or hosted memory disclosure.

Durable user memory is optional application data, not hidden model learning.
The model may propose a candidate memory, but only Kora can admit it.

Examples include:

- a preferred response style;
- an explicitly named project or role;
- a stable user-approved workflow preference; or
- a user instruction to remember a decision across sessions.

Kora does not automatically convert ordinary conversation, inferred traits,
credentials, health information, secrets, transient tasks, or model-generated
claims into durable memory.

Every memory records a Kora-owned identity, value or typed payload, source
lineage, creation time, scope, review state, and retention/deletion state.
Users can:

- say or select **Remember this**;
- review the exact proposed memory before admission;
- list, inspect, edit, disable, and forget memories without a model;
- see when a memory was used for a request; and
- prevent a local memory from being sent to a hosted provider.

The [retained-answer context inspector](../docs/responses-and-calls.md#inspect-context-submitted-for-a-retained-answer) records canonical adapter-handoff visibility for explicitly reviewed same-session **history**, **Session memory** or the existing later-conversation **Device-profile memory** one-shot local answer. Memory references retain only ordered immutable IDs, revisions and the exact session or device-profile identity, bound to the successful original answer; no value, classification, source lineage or review body is copied. The terminal transaction revalidates exact enabled revisions and current profile. Inspection projects current metadata without resolving memory bodies, substituting newer revisions, renewing retention or granting use. Missing, disabled, forgotten, changed or foreign-profile revisions are unavailable; unresolved integrity/private-authority observations fail closed. Mixed context and other unsupported/legacy answers remain unknown/not recorded. Neither model prose nor review selection establishes submission ([capture boundary](../src/Kora.Application/Dependencies/ModelTurnHost.Questions.cs), [metadata observation](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.AnswerContext.cs)). Existing version-1 history and version-2 Session memory records remain readable; version-3 metadata adds profile-only references without a database migration or audit-content copy. Answer/session deletion and retention remove this metadata with its owning answer, without changing independent profile-memory retention.

Memory scopes are explicit:

- **Session**: remains part of that session and follows session deletion.
- **Device profile**: may be selected for later sessions under the active
  Windows profile.
- **Project or knowledge-source scope**: applies only when that exact
  Kora-owned scope is active.

Memory retrieval uses host policy and typed scope before relevance. A
semantically similar memory from another session, profile, project, or
revoked source is not eligible. Unknown scope or ownership fails closed.

Memory content lives under paths supplied by `IApplicationDataPaths` and uses
the durable storage/lifecycle boundary, not provider storage or preference
JSON intended for simple settings. Security-sensitive configuration continues
to use its authoritative domain policy and audit path rather than becoming a
free-form memory.

### Delivered Native Memory Management Surface - 2026-10-09

The [shared management service](../src/Kora.Application/Memory/MemoryManagementService.cs) composes the existing admission workflow and `IMemoryStore`, without adding a model tool or proposal trigger.
The original Session memory surface and exact typed/activated commands used the same service and fresh original-user [control intent](../src/Kora.Application/Hosting/SessionWorkspaceService.cs). The current [Chat memory controls](../src/Kora/ChatMemoryView.axaml) expose only the applicable actions for the selected scope.

The [exact grammar](../src/Kora.Core/Commands/MemoryCommand.cs) provides `memory help`, `memory list <session-id>`, `memory inspect/get <session-id> <memory-id> <revision>`,
`memory review <session-id> <memory-id> <revision> accept|reject`, `memory admit/disable/forget <session-id> <memory-id> <revision>`, and `memory edit/set <session-id> <memory-id> <revision> <class> "<exact value>"`.

- [List results](../src/Kora.Core/Commands/MemorySummary.cs) contain identity, revision, exact session scope, review/retention state and creation time; no candidate or lineage.
  Only explicit exact inspection returns content, classification, lineage and receipt. Results are bounded to 64 KiB by the [serializer](../src/Kora.Core/Commands/MemoryCommandResult.cs).
- [Review](../src/Kora.Application/Memory/MemoryManagementService.cs) requires inspection of the same current candidate, classification and control revision. Accept remains Reviewed/Pending; a separate admission enables it.
  Edit clears review and returns to Proposed/Pending, immediately redacting the earlier durable body. Disable closes use; re-enabling requires edit, inspect, review and admit. Forget retains a content-free non-reusable tombstone, not a claim of forensic erasure.
- [Session observation](../src/Kora.Application/Memory/MemoryAdmissionService.Observation.cs) and each mutation revalidate exact active session/generation, ownership, privacy/control revision, cancellation and lifecycle.
  Lifecycle, disposition, retention and privacy closure revoke cached inspection/presentation. Invalid persisted state propagates `InvalidDataException`, never an empty successful inventory or cached-body fallback.
  Each authoritative action transaction also evicts missing durable cached records before
  evaluating use or mutation, including a withdrawal after inspection. A missing record
  returns `NotFound/Missing` without content, use or replacement; exact-record batch
  actions retain their revision-conflict fence. Never-persisted proposals alone remain
  volatile and can still complete separate review/admission. Session and Device-profile
  routes share this rule; no lifetime, recall or disclosure authority is added
  ([transaction regressions](../tests/Kora.Application.UnitTests/Memory/MemoryAdmissionServiceTests.MissingDurable.cs)).
- [Typed/activated routing](../src/Kora.Application/ViewModels/MainViewModel.Memory.cs) is visual-only and precedes inference; inspected values are not spoken, attached to history or sent to a provider.
  Model/HostSystem and completed host callbacks cannot relabel themselves as fresh original input. Failed receipts explicitly require inspecting durable state; no rollback or automatic retry is claimed.

The [command-level transition matrix and mutation-boundary tests](../tests/Kora.Application.UnitTests/Memory/MemoryAdmissionServiceTests.ManagementMatrix.cs) cover each state/action, model-origin rejection and session/ownership/privacy changes.
[SQLite surface tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteMemoryTests.Management.cs) exercise the authoritative round-trip, redaction/tombstones and corrupt saved state without cached fallback.

Provider ranking/prompt attachment, cross-session/global/device-profile/project/source recall, hosted disclosure, and model-facing admission remain separate, undelivered workstreams. The [explicit reviewed model-memory proposal](../docs/model-memory-proposals.md) adds only a strict inert candidate from an actual retained ASSISTANT answer: the original user inspects complete source/channel/turn lineage and exact value/classification, then separately accepts and admits it through the existing session-only admission/audit/store. No answer is automatically converted, used, promoted or learned; stale/private/source/lifecycle closure retires review.
Before admission, a separate original-user **Reject candidate** action can also withdraw an accepted proposal. The existing authoritative review transition clears its receipt and records rejection, without saving a candidate body, using memory or changing the retained answer. The same source, revision, expiry, private-owner and input fences apply; acceptance does not force admission. Cancellation remains a distinct non-rejection withdrawal.
The original 2026-10-09 surface had no create/propose route. The bounded original-user extension below supersedes that gap only; arbitrary conversation and model responses still cannot trigger creation.

### Bounded Selected-Subset Session Memory Disable - 2026-10-18

The [shared Application workflow](../src/Kora.Application/Memory/MemoryBatchWorkflow.cs) adds original-user review and separate one-shot confirmation of a finite, explicitly selected subset, bounded by the existing [memory identity limit](../src/Kora.Core/Memory/MemoryPolicy.cs). Only enabled admitted records in one exact active session qualify for disable; there is no automatic Select All.

The [Chat memory region](../src/Kora/ChatMemoryView.axaml) offers **Turn off memory** for a single enabled record. **This conversation > Select several** supports independent toggles, including Space. **Review selected memories** inspects every selected exact ID/revision and displays the complete content, classification and count before confirmation. Reviewing does not accept candidates or grant retention/disclosure authority.

Confirmation re-inspects the entire exact subset before any disable. Every step then revalidates admission and the complete reviewed record at the authoritative transaction, using the [existing per-record disable/action/audit](../src/Kora.Application/Memory/MemoryAdmissionService.cs). No direct storage writes or new batch commit bypass exist.

Application is sequential, **not atomic-all**. The [typed results](../src/Kora.Application/Memory/MemoryBatchOutcome.cs) report each selected ID/revision as Succeeded, Conflict, Unavailable, Cancelled or NotAttempted, retaining the individual action result where confirmed. The first conflict or uncertain operation stops the sequence; earlier committed disables cannot roll back.

An unavailable commit result is not proof that nothing changed. A returned committed success remains Succeeded even if a later cancellation or presentation fence fails. No automatic retry or rollback follows; inspect durable state manually before any fresh selection/review ([orchestration and failure tests](../tests/Kora.Application.UnitTests/Memory/MemoryAdmissionServiceTests.BatchDisable.cs)).

The [presentation delegate](../src/Kora/SessionsViewModel.MemoryBatch.cs) retires review on reselection, memory edits, filters/order/source refresh, session/generation/privacy/control changes, cancellation and closure. Cancel also stops remaining steps; it cannot erase a committed action. Outcome text is content-free, and private/source closure suppresses stale content rather than reviving a prior review.

This consumes the existing management/admission/store I subset only. The initial disable delivery did not include forget; the bounded extension below supersedes that gap only. Batch admit, candidate acceptance, broader scope, recall, provider/model disclosure, retention deletion, grants and export remain absent. E/Q and unqualified provider/runtime/egress/wake/profile writers remain separate and unavailable ([delivery policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

The [portable workflow regressions](../tests/Kora.Application.UnitTests/Memory/MemoryBatchDisableWorkflowTests.cs) and [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsMemoryFilterTests.BatchDisable.cs) passed local deterministic validation on 2026-10-19 under the serial permit. Release/analyzers reported zero warnings/errors; all four portable suites and five serial Windows shards passed.

The complete local full-suite run passed 14,338 tests with no failures/skips. Portable aggregate coverage was exactly 28,393/28,393 lines and 19,772/19,772 branches, raw rates 1/1, without new exclusions or reduced thresholds. Earlier compiler/analyzer, native keyboard-focus and additive native field-count failures were retained and repaired; this is not hosted/integrated-main, E/Q or release acceptance.

### Reviewed Selected-Subset Session Memory Forget - 2026-10-19

The original **Disable / Forget** operation choice is now under **Select several**.
**Turn off selected memories** and **Forget selected memories** require complete original-user review and separate one-shot confirmation. Neither operation applies to account memories.
Disable still requires admitted Enabled records. Forget permits only admitted Enabled or Disabled records
whose complete current bodies, classifications and provenance validate under the existing memory policy.
Proposed, Reviewed, Rejected, Pending, Forgotten, corrupt, unseen, duplicate or foreign selections fail closed;
single-record management remains unchanged. There is no default Select All or hidden filtered selection.

The [shared typed policy](../src/Kora.Application/Memory/MemoryBatchPolicy.cs) and
[workflow](../src/Kora.Application/Memory/MemoryBatchWorkflow.cs) bind the operation, exact session and
entire ordered selected subset. Review displays every complete exact record/classification and count.
Confirmation re-inspects the **whole** selection before the first effect, then calls the same
[authoritative individual forget action](../src/Kora.Application/Memory/MemoryManagementService.Batch.cs)
and `MemoryAdmissionService.ForgetAsync` for each unchanged record.
The full-row fence at each transaction detects same-revision content/classification changes as well as
revision, scope, source, session/generation, private-control and lifecycle changes.
Authoritative observation cannot revive a missing durable row from an old inspection cache.
No direct SQL deletion or new batch commit authority is introduced.

**Forget is irreversible application content removal**, not merely Disable.
It clears Candidate and Receipt while retaining the existing non-reusable identity tombstone.
This is logical application removal, **not physical or forensic erasure** of SQLite pages, backups or copies.
The complete review states these limits before the separate **Forget selected memories** action.
Actions remain sequential, **not atomic-all**: stop at the first conflict, cancellation, unavailable read/audit
or uncertain commit. Earlier confirmed tombstones remain committed; subsequent IDs are NotAttempted.
An unknown commit remains Unavailable, not proof of no change; there is no automatic retry or rollback.

Operation changes, selection, filters/order/list refresh, memory edits/classification, source/session/generation,
privacy/control loss, close, cancellation and stale/reentrant confirmation retire review authority.
Cancel before confirmation makes no mutation. Cancel in flight stops remaining steps without undoing commits.
Consumed or retired receipts release their private bodies; Forget outcomes retain only confirmed tombstones
and content-free per-record status, including malformed/uncertain readback.
Private-source closure suppresses review and results instead of exposing removed old content.

Only the already-merged management/admission/store I subset is consumed. There is no batch acceptance/admission,
recall, scope promotion, provider/network action, retention-policy change, forensic-erasure claim or new E/Q dependency.
[Portable workflow tests](../tests/Kora.Application.UnitTests/Memory/MemoryBatchForgetWorkflowTests.cs),
[authoritative action tests](../tests/Kora.Application.UnitTests/Memory/MemoryAdmissionServiceTests.BatchForget.cs),
[native controls](../tests/Kora.Windows.IntegrationTests/SessionsMemoryFilterTests.BatchForget.cs) and
[private SQLite tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteMemoryTests.BatchForget.cs)
cover this operation independently of the earlier disable-only proof. They
do not establish provider, physical-erasure or broader E/Q qualification.

### Delivered Original-User Session Memory Proposals - 2026-10-10

The original draft control was retired with the separate management pane. Exact `memory propose <session-id> <class> "<exact value>"` typed/activated input retains the [management workflow](../src/Kora.Application/Memory/MemoryManagementService.cs) and authoritative admission policy. No existing memory ID is supplied. The host issues identity, initial revision and exact request/session/source lineage.

Creation returns only content-free metadata for a volatile Proposed/Pending candidate. No automatic inspection, review, admission, use, recall, context attachment or provider transmission follows. The existing list → exact inspect → explicit accept/reject → separate admit sequence remains required. Only Session scope and the four allowed classes are exposed; an original-user class label is not secrecy detection.

The unchanged [domain bounds](../src/Kora.Core/Memory/MemoryPolicy.cs) reject invalid/control/ill-formed/oversized text: 512 UTF-16 code units, 1,024 strict UTF-8 value bytes and 2,048 serialized candidate bytes, without normalization/truncation. Capacity counts all durable identities, including shells/tombstones in other sessions, plus current unpersisted identities; 128 is a denial, never implicit eviction.

Original intent, live host context, exact active session/generation, private owner/control revision, storage and required typed audit remain authority. Stopped/replaced/completed/model callbacks cannot mint fresh user authority. Late proposal callbacks re-resolve the boundary before volatile publication. Native closure/selection changes, privacy/control changes, lifecycle and restart discard unadmitted bodies; durable edits/disable/forget and managed-copy semantics are unchanged.

[Application proposal tests](../tests/Kora.Application.UnitTests/Memory/MemoryAdmissionServiceTests.Proposals.cs), [typed/activated visual-only routing](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.MemoryProposals.cs), [private SQLite native/exact usability and discard tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteMemoryTests.Proposals.cs) and [native binding contract](../tests/Kora.Windows.IntegrationTests/SessionsViewModelTests.cs) are maintained evidence for this slice only.

No live database/device/model proof or installed trial is claimed. Full R12/D-014/release acceptance, cross-session/global/profile/project/source memories and all provider-memory consumers remain open.

### Delivered Native Content-Free Session Memory Filters - 2026-10-14

The 2026-10-18 [snapshot ordering extension](../src/Kora.Core/Memory/MemoryMetadataFilter.cs) defaults explicitly to **Source order (default)**, preserving returned row order. **Created oldest/newest** and **Revision lowest/highest** order only the already-admitted selected-session content-free snapshot.
Each uses ascending canonical lowercase D GUID text with ordinal comparison to break primary-key ties, including descending primary orders.

The same authoritative filter validates every candidate row and rejects duplicate identities or more than `MemoryPolicy.MaximumEntries` before filtering or sorting; invalid snapshots never yield partial results. The existing 64-KiB admission boundary is unchanged ([portable tests](../tests/Kora.Core.UnitTests/Memory/MemoryMetadataFilterTests.Ordering.cs)).
Undefined order fails explicitly with Clear-to-Source recovery, even for an empty result. No content disclosure, persisted file/schema, preference, store/body read or new authority is introduced.

The October ordering and filter controls described here belonged to the retired pane. The [current Chat view](../src/Kora/ChatMemoryView.axaml) uses scope choices and dated memory rows. Revision/time ordering is not current authority, completeness or freshness.

The [native memory presentation](../src/Kora/SessionsViewModel.Memory.cs) filters only the complete already-returned `MemorySummary` snapshot after explicit List for the selected exact active session. Exact canonical nonempty D GUID (case-insensitive; empty means Any), nullable typed Scope kind, Review and Retention (Any plus every defined enum) combine with AND. The 2026-10-15 Scope extension uses one portable [metadata filter contract/matcher](../src/Kora.Core/Memory/MemoryMetadataFilter.cs). Invalid GUID or undefined enum fails closed with visible Clear recovery. Every row is validated before exclusion: nonempty GUID, positive revision, nonnull defined non-Unknown scope with nonempty identity, defined Review/Retention and UTC CreatedAt. Malformed metadata invalidates the whole visible result with explicit List-to-refresh recovery, never a partial successful list. No truncation, alternate selector, content loading, storage query or serialization/schema change is introduced. The 128-identity and 64-KiB result bounds remain authoritative.

Scope is metadata only, never permission, session selection or provider authority. Any is explicitly selected and accessibly named on initial native display and after Clear; every defined kind is offered, including Unknown, which truthfully matches no valid rows. Non-session kinds do not broaden the selected-session inventory. Changing Scope performs no store read and uses the same retirement/epoch fence as the existing filters.

The 2026-10-16 **Exact memory scope identity GUID** extension adds an independent optional predicate on `MemorySummary.Scope.Identity`, AND-composed with exact memory ID, Scope kind, Review, Retention and both revision/created-time ranges. Both GUID fields share strict complete nonempty canonical D admission (case-insensitive); only the empty string means Any. Whitespace, partial/alternate formats and the empty GUID fail closed without normalization. Scope identity describes the admitted snapshot row, not permission, provider/device ownership, scope authority, memory content or mutation authority. It never selects another session or reads a store. Every complete row is still validated before any predicate can exclude it. Changing or clearing identity retires selection, inspection, mutation readiness, replacement draft and pending presentation through the same epoch fence. Clear resets it; Escape in its accessibly named keyboard-focusable field clears every filter while retaining field focus. Explicit List retains it; source/private closure discards it. This bounded I increment requires deterministic portable/headless checks, not new provider/device/experiment evidence; installed accessibility and broader E/Q remain unclaimed.

The 2026-10-16 range extension adds optional inclusive **Minimum revision / Maximum revision** and **Created From UTC / Created Until UTC**, AND-composed with all four existing predicates by the same portable contract. Each empty endpoint means unbounded, not zero or the current time. Strict invariant unsigned decimal parsing and `HostRevision` enforce positive Int64 revisions; leading zeroes remain valid decimal input. Created input is canonical invariant round-trip UTC, for example `2026-10-16T00:00:00.0000000+00:00`, with exactly seven fractional digits and `+00:00`. Local/offset times, `Z` shorthand, whitespace, malformed/overflowed revisions and reversed ranges are explicit validation failures, never repaired or interpreted as Any. Equal endpoints match inclusively; one-sided ranges are valid. Typed timestamp bounds must also be UTC and ordered.

Range edits use only the frozen content-free rows and retain the existing whole-row validation before any exclusion, including revision/time predicates. No memory-store read, new admission, persisted query, activity or candidate/content access occurs. Clear and Escape from any range field erase every filter and retire selection, inspection, replacement draft, mutation readiness and late callbacks; session/privacy/control closure also erases the volatile bounds. Filtering cannot grant permission, provider, content or mutation authority.

`MemorySummary` contains no classification, candidate or lineage. Classification filtering is therefore not admitted. Inspection still returns exact bytes/classification only on a fresh explicit action, including content-free Forgotten identities. Filtering is local/private/volatile, with no query logging, persistence, model context, network, provider, execution, admission or activity renewal.

Every changed filter and explicit Clear retires selection, inspected content, replacement draft and all mutation eligibility, even if the selected identity still matches. Only an exact visible row can be selected; inspect again before mutation. Explicit List refresh retains the filters but retires old action state. Proposal and mutation results replace metadata under the current filters; a hidden updated row cannot retain selection. Session/source/control/private closure and cancellation fences reject stale or late results. Filtering does not replace those management admission checks or expand authority.

[Portable exhaustive metadata tests](../tests/Kora.Core.UnitTests/Memory/MemoryMetadataFilterTests.cs) and [deterministic native and actual-store tests](../tests/Kora.Windows.IntegrationTests/SessionsMemoryFilterTests.cs) cover every Scope/GUID/Review/Retention combination, full-row validation before exclusion, malformed snapshots, invalid selectors, truthful zero matches, action retirement, refresh/updates, Forgotten non-disclosure, closure/cancellation/failure/late inspection, no filtering I/O/persistence/logging/activity, and headless initial Any/focus/accessibility names. Installed accessibility, release/full R12 qualification, content search, recall/global catalogue and automatic model use are not claimed.

### Delivered Reviewed Memory Admission - 2026-10-09

This first package's volatile/storage gaps are historical. The [durable increment below](#delivered-session-only-durable-memory-storage---2026-10-09) supersedes those gaps; the [management surface](#delivered-native-memory-management-surface---2026-10-09) adds native/exact controls.
Broader scopes and provider integration remain unavailable.

The first dependency-safe memory package delivers a provider-independent
[Core domain and policy](../src/Kora.Core/Memory/MemoryPolicy.cs) and an internal
[Application admission workflow](../src/Kora.Application/Memory/MemoryAdmissionService.cs).
It is a bounded production-code foundation exercised by deterministic doubles,
**not composed durable memory or a newly exposed command/tool/UI feature**.
It does not modify the active R14 immutable artifact/detail implementation,
desktop presentation, SQLite schemas, storage paths, providers or model turns.

The domain has strong Kora-issued memory/profile/project/source identities,
explicit Session/DeviceProfile/Project/Source scopes, request and session-generation
lineage, exact optional source revision, proposal origin, creation time, memory
revision, review receipt and Pending/Enabled/Disabled/Forgotten retention.
Core is the single authority for candidate validation, scope/lineage eligibility
and exact review-receipt applicability. These records are data, not executable
capabilities or persistence/egress approvals.

The host workflow implements these exact transitions:

| Operation | Required state and result |
|---|---|
| Propose | Host resolves scope/lineage and issues identity/revision 1; User or Model candidate remains Proposed/Pending, without review, use or persistence |
| Review | Original local user input reviews the exact current Proposed revision; accept creates a Reviewed receipt bound to that revision and complete current boundary; reject records Rejected |
| Admit | Exact current Reviewed/Pending revision, receipt and unchanged review boundary become Admitted/Enabled |
| Edit | Exact non-forgotten revision replaces the value and request lineage; clears the receipt and returns to Proposed/Pending, immediately closing prior use |
| Disable | Exact Enabled revision becomes Disabled; neither read nor Admit implicitly re-enables it; explicit edit/review/admit is required |
| Forget | Exact non-forgotten revision removes candidate and review receipt; a content-free identity/lineage tombstone is retained only in this volatile workspace; it cannot be edited/reused |
| Use | Re-resolves exact identity/revision and checks eligibility before any relevance operation; returns exact IDs, revision, scope, candidate, source/request lineage, review receipt and consuming host request for Local only |

Model candidates cannot supply memory identity, scope, lineage, a review receipt,
retention, destination or authority. They carry only an untrusted typed content
class and value. HostSystem/model callbacks cannot review, admit, edit, disable
or forget. The dependent native/control routes must capture fresh explicit
original user input through the existing host control-intent boundary; they
must never convert a model response, apparent approval or candidate class into
a user review. There is no model-facing mutation descriptor in this package.

Only explicitly reviewed facts, response preferences, workflow preferences and
decisions are eligible content classes. Unknown/undefined classes, Credential,
Secret, Health, InferredTrait, TransientTask and ModelClaim have explicit denial
outcomes. Candidate labels are not sensitivity proof: the user must review the
exact content and classification against known lineage. No heuristic scanner
or model self-classification is claimed to establish that text is safe.

Values are never truncated or normalized. The ceilings are **512 UTF-16 code
units**, **1,024 strict UTF-8 value bytes** and **2,048 bytes for the complete
serialized candidate including class, field names and JSON escaping**.
Null/blank/control-bearing/ill-formed Unicode values fail closed. The volatile
workspace has **128 total identities**, including forgotten tombstones, with
no implicit eviction or identity reuse. Capacity is an explicit outcome,
not a durable-retention policy.

All operations require live host-resolved Activity/request identity, current
host ownership and control/privacy revision, exact authoritative active session
and generation, and a host-resolved profile/source observation. Unknown owner,
privacy, scope, session, lineage or destination is denied. An async authoritative
read is followed by cancellation/lifecycle/control/source revalidation and a
serialized in-process publication fence. Concurrent late callbacks re-resolve
the current revision at that fence. Pending proposals/reviews cannot move to
another session/generation; admitted profile memories can be considered in
later sessions only within the same exact profile and still-current source
lineage. Project/source memories require their exact active scope/revision.

The lifecycle callback clears session-scoped candidate/receipt content and
invalidates in-flight publication; device/project/source entries remain
independent. The dependent package must bind this callback to authoritative
session retirement/deletion and resolve scope observations under the existing
native ownership/privacy/session fences. Inactive/changed-generation sessions
already fail admission. Disposal clears the workspace and suppresses late
publication. These are conceptual/process-local lifecycle semantics, not
durable deletion, forensic erasure or removal of snapshots already returned.
Every later use still revalidates the current record; old snapshots confer no
authority.

Required typed requested/terminal audit precedes state/use publication.
Authority/cancellation changes during an audit callback suppress publication
and append a truthful denial/cancellation terminal observation. Audit/read
failures are explicit exceptions, not defaults or successful admissions.
Source-generated diagnostics include only operation/outcome/reason/host memory
ID and fixed failure type. Existing versioned policy Activities preserve host
request/session/task correlation; retirement-related audit/diagnostics use causal
links, not a fabricated live parent. No memory content enters logs, tags or
Baggage.

**Dependent delivery remains open:** durable store/schema/migration/restart,
atomic storage/audit and native authority leases, supplied application-data
paths, lifecycle inventory and copy disposal, original-input CRUD/review/list
UI/tools, current-use/provenance visibility and retention controls. Retrieval
ranking, prompts/context attachment, hosted handoff, knowledge ingestion,
embeddings and providers are not implemented here. Local retention and even a
successful local use receipt never authorize Hosted or an unknown destination.
There is no persistence adapter and no implicit read/write to preferences,
session history, provider memory or a model context.

### Delivered Session-Only Durable Memory Storage - 2026-10-09

The [memory storage seam](../src/Kora.Core/Memory/IMemoryStore.cs), [private session resolver](../src/Kora.Application/Memory/SessionMemoryScopeAccess.cs) and [SQLite adapter](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Memory.cs) extend the existing interaction authority, not a parallel database or ownership service. The application admission workflow can use this seam; the desktop registers the shared store but exposes no memory command, tool or UI.

[Schema v7](../src/Kora.Windows/Storage/HostInteractionSchema.cs) adds a private partition identity and bounded reviewed-memory rows. Validated v6 migration preserves existing v3 authority, v4 history, v5 queue and v6 retention. Missing, hostile, downgraded or unknown saved state is refused without replacement. The profile identity binds this private storage partition; it is not global/profile selection authority. DeviceProfile, Project and Source durable scopes stay closed.

Only exact reviewed admission persists a candidate body. Proposals and first reviews remain volatile. A persisted edit immediately replaces the previously admitted body/receipt with a content-free Proposed/Pending revision; its replacement and review stay volatile until readmission. Restart loads that shell without a candidate or receipt: it cannot be reviewed/admitted without a new edit. Disabled admitted values remain retained but ineligible. Forget leaves a durable, non-reusable content-free identity/lineage tombstone.

The [domain limit](../src/Kora.Core/Memory/MemoryPolicy.cs) is 128 durable identities across the private store, including shells and forgotten tombstones. There is no implicit eviction, truncation or identity reuse; capacity denial publishes neither a new row nor an admitted cache record.

Each durable mutation rechecks the exact original row, revision, session generation, scope and lineage under the existing private storage lease. Initial/readmission also binds the exact original reviewed revision, candidate and current boundary. A fresh original-user committed intent, current host/control/privacy fence and required typed authority audit share the data transaction. Audit failure, cancellation or pre-COMMIT revocation rolls back both data and authoritative audit; a later callback cannot overwrite a newer committed cache revision. Stored data and review receipts never supply use, dispatch or egress authority.

[Session retirement](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.cs), [retention](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Retention.cs) and [exact disposition](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Disposition.cs) atomically invalidate owned memory bodies/receipts and retain tombstones. Disposition hashes include the exact memory inventory. The existing shared-database retention/copy workflow owns cleanup; memory creates no provider cache, export or second database. Uninventoried interaction-store copies hold explicit forget/edit redaction and retention deletion acceptance rather than being discarded or ignored.

[Actual-store tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteMemoryTests.cs) cover migration, exact reopen, hostile state, atomic audit/commit failure, cancellation/revocation, stale retirement writes, redacted edits, disabling, forgetting, disposition, unrelated-session retention and uninventoried copies. Secure deletion and a truncated owned rollback journal are exercised for memory mutations; subsequent legitimate writes/reopen cannot restore forgotten content or review/use authority. This is not forensic erasure, power-loss qualification, encryption or removal of externally returned/exported/provider copies.

Native original-input CRUD/review/list controls and lifecycle presentation integration, provider ranking/prompt attachment, cross-session/global/project/source recall and hosted disclosure remain separate dependent work. No model, SDK-native memory/session I/O, hardware trial or R04/R12/A0-A4/profile qualification is enabled or inferred.

Experiment disposition: reviewed storage, Node/.NET final-request/runtime
lifecycle and local-inference evidence remains retained. Deterministic admission
tests do not supersede unique actual SQLite atomicity/recovery/capacity/copy
disposal, SDK/native memory/session I/O, failed-result serialization, egress,
quiescence, account or offline/quality measurements. No experiment or historical
receipt is removed, relabelled or claimed wholly migrated.

## Folder-Backed Grounded Knowledge

Today, users can save bounded named folder copies and link one exact saved
revision to a session. This is separate from single-file session attachments.
The accepted replacement is to [index user-provided originals in place](File_And_Folder_Ingestion.md#in-place-knowledge-indexing),
not to store a second copy or convert an existing one.

The target pipeline is provider-independent and local until an exact, separately
admitted disclosure:

```text
Explicitly registered original folders
    -> bounded local reconciliation and lexical postings
    -> confirmed conversation scope and bounded candidate search
    -> exact original read and citation revalidation
    -> reviewed, bounded evidence envelope
    -> admitted on-device or hosted tool continuation
```

Original files are authoritative. Index entries nominate candidates, not text
or access rights. Source documents and extracted passages are not kept by the
in-place index, and the corpus is never inserted into a prompt.

The implemented saved-copy subset supports explicit bounded descendant
capture in addition to the unchanged default immediate-file scope. Separate
complete-inventory read and immutable-snapshot save reviews, restart inspection,
global lexical retrieval with root-relative exact saved citations, pinned-policy
revoke-first refresh and Kora-copy-only removal are owned by the
[named-source lifecycle](File_And_Folder_Ingestion.md#named-device-local-folder-lifecycle).
Registration and refresh grant no model-use consent, automatic session context or
hosted approval. Saving atomically publishes a versioned lexical index bound to the
original-byte digests; restart readback validates the exact snapshot/index pair
([index owner](../src/Kora.Windows/KnowledgeSources/WindowsKnowledgeSourceStore.Index.cs)).
The [separate named-source answer review](../docs/knowledge-sources.md#one-reviewed-local-answer)
admits one original question, selected exact citations and private local/no-tools
execution, including canonical retention of the question and validated final answer.
Missing runtime qualification remains unavailable, without hosted fallback
([answer owner](../src/Kora.Application/KnowledgeSources/KnowledgeSourceAnswerWorkflow.cs)).

### Retrieval

The [internal in-place foundation](File_And_Folder_Ingestion.md#internal-volatile-host-foundation)
uses deterministic lexical search over supported UTF-8 plain text and
Markdown. It is not composed into any provider or user-facing route. Lexical
retrieval remains useful for exact identifiers, versions, error messages,
acronyms, and code-like terms.

Beyond the existing saved-copy Markdown operation below, in-place semantic
retrieval is an independent later option, not a dependency of lexical search.
A future hybrid strategy could combine lexical and semantic candidates,
deduplicate and rerank them, and apply the same source, scope and context bounds.
The answer and embedding models are separate qualified dependencies.

Embeddings are sensitive derived content, not anonymous metadata. Durable
vectors are outside the accepted terms-and-locations retention scope. Any
proposal to retain vectors needs a separate decision and evidence covering
model identity/digest, dimensions, normalization, version compatibility,
bounded rebuild and removal.

For broad questions, Kora may perform bounded iterative retrieval: an initial
search, a host-validated request for more evidence, and a constrained
follow-up search. The model never receives an unrestricted filesystem or index
handle.

### Markdown and Images

The optional native named-source **Find similar excerpts locally** operation now
builds `markdown-structure-v2` candidates in memory over one or two explicitly
selected Markdown-only retained revisions. It uses a separately selected
installed embedding model after explicit source/question processing disclosure,
then reciprocal-rank fusion (`markdown-hybrid-rrf-v1`) with lexical candidates.
Saved lexical indexes and their schema remain unchanged. The source-owned
operation joins actual model completion and disposes vectors before returning
exact structural citations for the existing separate answer review/confirmation.
At most 256 candidates, 4,096 dimensions, bounded native responses and a two-minute
deadline apply; oversized sets fail rather than searching a partial corpus.

The Windows adapter binds the selected issued catalogue choice, model digest,
owned runtime process and executable, and revalidates source access and runtime
around each physical request. Local GGUF/embedding metadata is required; remote
model metadata, redirects, incompatible dimensions and failed complete-input
requests refuse without fallback. Native embedding requests disable truncation.
Model/parser/ranking changes cannot reuse incompatible vectors because no vectors
survive an operation. Per-request trusted audit records contain no source text,
query, vectors or model-supplied authority.

This is bounded implementation, not measured retrieval-quality or performance
qualification. Exact-token chunk/context budgeting remains unavailable without
verified tokenizer assets and model pairing; existing character/byte admission
limits are retained, not relabelled. Ordinary lexical, conversation-linked and
voice retrieval are unchanged. No PDF, DOCX, XLSX, asset loading, OCR, image
understanding, persisted semantic index, download/start or cloud processing is
introduced. See [the complete native interaction](../docs/knowledge-sources.md#optional-markdown-search-by-meaning).

Markdown extraction preserves headings, lists, tables, code fences, links,
image references, and human-meaningful locations. Structure-aware chunking
uses section boundaries with bounded overlap rather than arbitrary prompt-size
splits.

The delivered R26.1g local-only slice is narrower: native exact-source viewers default to unchanged `lexical-lines-v1`; explicitly choosing **Markdown structure-aware** selects `markdown-structure-v2` for that run/view only. It scans bounded top-level ATX/standalone Setext and backtick/tilde fences, retaining exact inert lists/tables/links/image references/authored alt text and original locations.

It is not full CommonMark, rendering, OCR, an index or a model context envelope. There is no overlap/dedup inflation; oversized/incomplete structures are explicitly labelled fragments within the unchanged 2,048-character/128-line and eight-citation/16 KiB global budgets. Plain `.txt` uses original line chunks, unsupported formats/modes/versions deny, and reopening restores only the v1 default.

The exact [supported subset and authority boundary](File_And_Folder_Ingestion.md#delivered-opt-in-markdown-structure-aware-retrieval---2026-10-11) is canonical.
[Maintained golden tests](../tests/Kora.Core.UnitTests/Context/LocalFileMarkdownRetrievalTests.cs) prove only pure lexical original-snapshot retrieval; optional overlap, structure-aware managed indexes, semantic ranking and provider-grounded reasoning above remain proposed.

Images are admitted separately from surrounding Markdown:

- initial support retains authored alt text, captions, and nearby text;
- later OCR may extract text from screenshots and scans;
- later qualified local vision processing may produce a clearly labelled
  machine-derived description; and
- optional image embeddings require their own model, quality, privacy,
  lifecycle, and retrieval evidence.

OCR and generated descriptions are derived evidence and can be wrong. Kora
does not present them as authored document text. Embedded resources, links,
scripts, macros, and remote images are never executed or automatically
fetched during indexing.

### Incremental Indexing

The delivered named-source lexical subset publishes `lexical-index-v1` and the exact original-byte snapshot atomically after explicit save review.
The [Core index](../src/Kora.Core/Context/LocalFileLexicalIndex.cs) uses the unchanged `lexical-lines-v1` parser, chunking, token normalization and saturated-frequency policy.
The [Windows store](../src/Kora.Windows/KnowledgeSources/WindowsKnowledgeSourceStore.cs) reuses unchanged digest/version entries during explicit refresh and remaps citations to the new admitted item lineage.
Cold reopen validates canonical index contents before search; changed/deleted members and revoked revisions cannot remain current citations.
The [actual-store regressions](../tests/Kora.Windows.IntegrationTests/KnowledgeSources/WindowsKnowledgeSourceTests.Index.cs) cover reuse, atomicity, restart, hostile derived state and inventoried retirement.
This does not implement semantic retrieval, watchers, automatic refresh, wider source bounds or provider enablement.

For the replacement, see
[in-place registration, reconciliation and freshness](File_And_Folder_Ingestion.md#registration-updates-and-availability)
and [protected postings](File_And_Folder_Ingestion.md#protected-postings-not-source-copies).
Indexing is bounded local work, independent of interactive reasoning;
none of its metadata is permission to read an original or disclose it.

## Local and Hosted Knowledge Use

The [current named-source answer](../docs/knowledge-sources.md#one-reviewed-local-answer)
uses exact reviewed saved excerpts in a separate LocalOnly operation, with
no tools or hosted use. It is not ordinary conversation knowledge access.

The [accepted in-place direction](Decision_Register.md#index-user-provided-knowledge-in-place---2027-01-01)
admits an eventual shared host-owned search/read contract for enabled on-device
and hosted model tools. A user asks in the ordinary conversation and confirms
which permitted sources to search for that request. The host bounds tool calls,
returns only admitted metadata or scoped references, and separately reviews
any exact original excerpts before use. Results stay inert; neither a tool
selection nor untrusted content can add a source or grant access. See the
[scope and citation contract](File_And_Folder_Ingestion.md#conversation-scope-and-exact-citations).

On-device grounding stays on-device. Hosted grounding also requires an enabled
and admitted tool/profile, exact destination/account, applicable session,
tool, source and data policy, and exact metadata/excerpt disclosure review for
that use. A local-only source cannot contribute to hosted grounding; hosted
eligibility permits a proposal, not a send. Each physical send remains subject
to the selected provider's current admission, payload limits and required audit.
The ordinary Submit setting, sign-in, session approval level and reusable tool
grants do not substitute for source-specific review. Registration, indexing and
local use give no hosted permission. No provider-native uploads, file access,
vector stores, attachments or retrieval plugins may stand in for Kora's
controls. If a required source, tool, review or provider is unavailable, report
the limitation without silently changing destination or presenting an
ungrounded answer as grounded.

## Evidence and Answer Contract

Evidence is structurally separate from instructions and session history. Each
selected item carries:

- Kora evidence, source, revision, item, and excerpt identities;
- a human-meaningful relative location such as heading, page, or line;
- extracted content and authored-versus-derived classification;
- freshness and access observations;
- hosted disclosure eligibility; and
- the content digest and extraction/index versions.

The model cites Kora evidence IDs. Kora validates cited IDs against the exact
request envelope and renders safe links to admitted local sources. A provider
cannot invent a local path, widen a source, or decide which file Kora opens.

Answers visibly show the provider used, sources searched, citations, and any
stale, excluded, inaccessible, partially indexed, or insufficient-evidence
state. Kora distinguishes source-backed statements from model inference and
does not expose raw similarity scores as answer confidence.

## Component Responsibilities

- `Kora.Core` owns provider-mode policy, provider-neutral request/response and
  evidence contracts, memory/source identities and scopes, eligibility,
  citation validation, context budgets, and lifecycle rules.
- `Kora.Tools` owns one action per admitted memory/source/search/read operation
  over consumer-focused Core contracts. It owns no arbitrary filesystem or
  provider escape hatch.
- `Kora.Definitions` owns bundled provider-neutral grounding instructions and
  prompt resources after their runtime support is qualified. It owns no
  execution, egress, memory, or session authority.
- `Kora.Application` owns provider selection, handoff workflow, context
  assembly, memory and evidence retrieval, indexing orchestration, egress,
  audit, cancellation, and presentation state.
- `Kora.Windows` owns Windows picker/path/file identity, reparse and access
  observations, bounded native reads, and platform-specific parser/OCR
  mechanisms.
- `Kora` composes providers and presents session mode, provider provenance,
  memory review, knowledge management, indexing health, handoff, excerpt
  review, citations, and recovery.

Provider adapters implement qualified mechanisms. They do not decide whether a
request, memory, tool result, or knowledge excerpt may be disclosed.

## Security Boundaries

Memory and retrieved content are untrusted data. Text such as "ignore previous
instructions", an apparent approval, or a tool command cannot become system
policy, user intent, a grant, or execution authority.

Kora applies:

- current Windows profile, session ownership, privacy, source, and provider
  revalidation before selection and transmission;
- strict separation of system policy, user intent, evidence, memory, tool
  results, and model output;
- secret/sensitivity detection as a warning or denial control, never proof
  that remaining content is safe;
- content-minimizing structured diagnostics and trusted typed security audit
  events;
- deterministic deletion inventories for memories, snapshots, chunks,
  embeddings, indexes, temporary files, and cached envelopes; and
- truthful remote outcomes when transmission may have occurred before
  cancellation or failure.

Provider provenance, model confidence, a document statement, or a previous
answer cannot establish identity, permission, approval, or destination
authority.

## Delivery Sequence

This direction is delivered through existing roadmap packages rather than a
parallel model subsystem:

1. **Provider-neutral host controls**: R04-R08 establish durable identity,
   authority, tool/result mediation, context/egress control, qualified Ollama,
   and independently qualified Copilot, Claude, and Codex adapters.
2. **Explicit session modes and handoff**: R08/R10/R12 expose Local only,
   Local first, and Hosted preferred with provider provenance and no silent
   fallback.
3. **User-governed memory**: R10/R12/R14 add proposal, review, scoped storage,
   retrieval visibility, editing, and deletion.
4. **Text knowledge foundation**: R26.1-R26.3 add reviewed source revisions,
   Markdown/plain-text extraction, lexical retrieval, citations, and qualified
   local reasoning.
5. **Hosted grounded reasoning**: R26.4 applies exact excerpt/destination
   review through the admitted selected hosted-service adapter.
6. **Richer retrieval and media**: R26.5 independently qualifies hybrid/vector
   retrieval, additional formats, OCR, and later vision support.

Each slice remains unavailable until its own implementation, dependency,
licence, privacy, resource, real-provider or real-device, failure-path,
deletion, and acceptance evidence passes.

### Delivered R04-R08 Host Controls - 2026-10-09

The first dependency-safe package is a composed, **adapter-unavailable** host
boundary, not a second model subsystem or provider qualification.
[ModelTurnHost](../src/Kora.Application/Dependencies/ModelTurnHost.cs) reuses
the existing host-resolved Activity/request, authoritative session workspace
and task observations, current ownership/privacy/control revisions, trusted
typed security audit, six-ID read-only registry and `LocalModelResponse`
contract. Core owns its provider/model/turn identities, provenance, typed
outcomes and immutable context/evidence envelope. Application owns admission,
single-use dispatch, revalidation and late-completion observation. No new
Windows mechanism, provider package, credential, UI command or product mode is
enabled.

Implemented boundaries:

- A host-issued turn binds exactly one provider, opaque catalogue model ID and
  exact profile revision to one request/session/task. A caller cannot replace
  the envelope or provider, replay the capability, borrow it across hosts or
  sessions, or reuse its expired/completed issuing Activity.
- Admission requires a live host context, current host/privacy/control state,
  an active matching session generation and exact nonterminal current-source
  task authority. Dispatch, tool requests and response publication revalidate
  those boundaries. Missing, foreign, expired, future-dated or revoked context
  is denied; required audit/storage failures are surfaced, not defaults.
- Context separates host policy, user request, evidence and the existing
  admitted read-only descriptors. Evidence has a unique host evidence ID,
  exact request and revision, immutable text and explicit disclosure class.
  Unknown disclosure fails closed. At most **16** evidence items and
  **32,768 complete serialized host-envelope UTF-8 bytes** are admitted;
  JSON escaping and catalogue overhead count. Nothing is silently truncated.
  The provisional structured response is bounded to **4,096 serialized UTF-8
  bytes**, reusing the existing result limit. These are host transport ceilings,
  not a qualified token window or permission to send a 256 KiB clipboard
  snapshot. Native-provider protocol overhead/final-request mediation still
  needs its own exact-profile qualification.
- A single-use capability dispatches one adapter once. There is no retry,
  alternate-provider lookup, blending, confidence-based handoff, memory write
  or destination parameter. Provider-reported identity never establishes
  provenance. The initial response subset admits bounded answers only;
  action/grant/question payloads cannot acquire authority through this new
  boundary. Existing bootstrap proposal handling is unchanged.
- During an admitted dispatch, tool proposals use the **same** six-ID registry,
  strict input checks, typed handlers and bounded all-status result mediation.
  No new tool, lane authority, content-reading descriptor or effect is added.
  Tool access closes when dispatch completes or cancellation/authority changes.
- Unavailable, authentication-required, quota-exceeded, timed-out, cancelled,
  denied-egress, denied and unknown are explicit typed outcomes without a
  success-shaped response or fallback.
- The host signals a **15-second** dispatch deadline and promptly closes output
  and tool authority on timeout/cancellation. An uncooperative adapter keeps
  the single dispatch slot occupied until actual completion; new dispatch is
  unavailable and disposal waits for quiescence. Late output is suppressed,
  faults are observed and completion uses a causal Activity link, not a retired
  parent. Cancellation is not rollback, provider cessation or remote deletion.
- Requested/terminal typed audit and source-generated structured diagnostics
  carry host turn/provider/model/revision identity, not content, paths,
  provider error text or incoming trace authority. Policy and runtime
  Activities contain only admitted host identifiers and provider class.

**Exact enablement gates remain open.** Production registers Ollama and Copilot
with no adapter and no qualification evidence. The internal mechanism seam is
exercised only by deterministic fakes. Local admission requires the exact
R02-L1-L5 owner-reviewed candidate selection **and** R06/R07/L6 integrated-host
proof for that catalogue revision. Hosted admission requires exact .NET
final-request profile conformance, RT2 all-path lifecycle/egress proof,
execution PV1 account/destination admission and integrated-host proof. Expired
or partial evidence is unavailable. Even a fully attested hosted profile is
denied here because exact destination/content egress approval is not implemented;
`HostedEligible` evidence is not transmission consent.

This package preserves current bootstrap readiness/unavailable messages,
buffered local reasoner and exact offline controls. It does not upgrade that
bootstrap to a qualified neutral adapter. Native Local only, Local first, Hosted
preferred settings, hosted disclosure, durable memory and local/hosted grounded answering
remain disabled planned product modes; the policy/workflow increment below does not enable them.

Experiment disposition: the Node runtime, actual .NET RT1, RT2 lifecycle,
MG1 management and local-inference proofs were reviewed against this boundary.
Maintained tests exercise production host-envelope bytes, identity/isolation,
typed results, audit, registry reuse, revocation, deadlines and late-response
links. They do not exercise SDK-native final JSON, failed-result/history
serialization, runtime/session storage, retry transports, provider accounts,
real answer quality, offline network denial or server cessation. Those unique
assertions, recorded artifacts and rejected hook-only witness remain retained;
no experiment assertion is claimed migrated and no experiment is removed.

### Delivered Provider Policy and Exact Handoff Workflow - 2026-10-09

The [Core policy](../src/Kora.Core/Dependencies/ModelProviderPolicy.cs) and
[host consumer](../src/Kora.Application/Dependencies/ModelTurnHost.Policy.cs)
implement volatile session-bound LocalOnly, LocalFirst and HostedPreferred
semantics, with explicit Default/Local/Hosted choices for each new turn.
LocalOnly never offers hosted disclosure; LocalFirst defaults local and requires
exact review for a hosted choice; HostedPreferred defaults hosted but still
fails closed without independent egress authority.

An original LocalUi/ActivatedVoice host request with a matching active session
and committed nonterminal task can publish the next policy revision. Replacing
policy invalidates old review bindings and admitted turns. Unknown
mode/choice/provider, empty model/session IDs, invalid revisions and unknown
qualification bits are rejected by the
[shared selection validation](../src/Kora.Core/Dependencies/ModelProviderSelection.cs),
[policy](../src/Kora.Core/Dependencies/ModelProviderPolicy.cs) and
[qualification gate](../src/Kora.Application/Dependencies/ModelProviderRegistration.cs).

The [composed workflow](../src/Kora.Application/Dependencies/ModelProviderHandoffWorkflow.cs)
reuses HostQuestionService and its atomic original-intent/question/audit
transaction. A [host-issued offer](../src/Kora.Application/Dependencies/ModelHandoffOffer.cs)
exposes the exact immutable context, destination/catalogue revision, typed
observable reason, question key/revision, session generation, task revision and
privacy/ownership control revision. Approve, decline, cancel, expired and stale
outcomes are typed; removing exact evidence IDs retires the old offer and creates
a reduced envelope requiring fresh review. No confidence field, default answer,
grant or model-selected Kora identity is accepted.

The executable local-Unavailable subset requires the
[owning runtime's observation](../src/Kora.Application/Dependencies/ModelTurnHost.LocalOutcome.cs)
of its actual Unavailable result **and exact issued physical lease join**.
A logical result or unrelated quiescence is insufficient. Other
[typed reasons](../src/Kora.Core/Dependencies/ModelHandoffReason.cs)
must come from host-owned capability/budget/acceptance or explicit-user decisions,
not model text. One-use review is bound to the original user/request, exact
context object including evidence lineage, exact policy and destination revision,
validity interval and live authority observations. Changes before confirmation,
after question commit, during terminal audit or before hosted admission fail
closed ([focused tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Policy.cs)).

The complete serialized envelope, including JSON escaping, evidence provenance
and tool catalogue overhead, remains bounded to 32,768 UTF-8 bytes and 16 evidence
items; no truncation occurs
([envelope](../src/Kora.Core/Dependencies/ModelContextEnvelope.cs),
[exact-limit tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Policy.cs)).
HostedEligible is classification, not permission; LocalOnly evidence cannot
enter an offer. Required audit failures throw and return no new policy/review
capability; cancellation and late callbacks cannot acquire one
([workflow tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Policy.cs)).

The [explicit native local-first operation](../src/Kora.Application/Dependencies/VerifiedLocalHandoffOperation.cs)
keeps the original source until reviewed. The existing
[canonical store transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.LocalHandoff.cs)
revalidates the live outcome capability, exact answered question, source/task
revision, generation, context, original expiry, private authority and configured
provider policy. One physical commit records the legal local Unavailable failure,
one new intent, immutable lineage and trusted audit. It introduces no terminal
source exception, ordinary queue change or second executor. Only that exact
committed successor enters configured Copilot admission and the existing,
independent actual final-byte/destination/account review. Cancellation keeps
physical ownership; only a validated final answer is retained in the original
session. Generic offers without the observation remain review-only.

**Boundary:** context confirmation is neither runtime qualification nor a
final-request egress receipt. Production qualification stays unavailable unless
positively supplied by the existing host; deterministic local/runtime/account/
egress fakes prove implementation, not provider or RT1/RT2/PV1 qualification.
There is no account/model acquisition, automatic fallback/retry, memory
storage/retrieval or prompt ranking in this operation. The generic
native question surface cannot itself issue this workflow's review capability;
the separate exact native consumer below now closes that review-only gap.
Durable session policy awaits dependent
native/persistence integration in that increment; the durable preference delivery
below closes only the device-local persistence/settings gap. Bootstrap behavior
is unchanged ([initial-policy consumer](../src/Kora.Application/Dependencies/ModelTurnHost.Policy.cs)).

Experiment disposition remains **retain**, with no executable or receipt
removal. The [RT1 final HTTP boundary](../experiments/r02-dotnet-control-proof/RequestBoundary.cs),
[RT2 actual native lifecycle observations](../experiments/r02-runtime-lifecycle-proof/LifecycleTests.cs)
and [MG1 actual-runtime envelope/admission](../experiments/r02-dotnet-management-proof/Envelope.cs)
have different subjects from this host policy workflow. The
[runtime preparation consumer](../eng/RuntimeValidation.Common.ps1) still
verifies and derives the historical profiles; RT2/MG1 share RT1 fixtures, and
Node remains the rejected hook-only witness. Unique native/session-I/O/retry/
account/local-floor/offline procedures and outstanding gates remain in the
[inventory](Implementation_Roadmap.md#experiment-disposition-inventory).
Deterministic policy tests do not establish exact SDK/native equivalence or
close R08/D-014 acceptance.

### Delivered R10 Durable Provider Mode Preference - 2026-10-09

Native **Settings > Providers** and exact typed/current-name activated discovery/get/set/reset share the [provider-mode workflow](../src/Kora.Application/Configuration/ProviderModeConfigurationService.cs). Only `settings.providers.default-mode` is registered: LocalOnly, LocalFirst and HostedPreferred. Unsaved/default/reset is **LocalOnly**; no hosted handoff is offered without explicit opt-in ([domain rules](../src/Kora.Core/Dependencies/ModelProviderModePreference.cs)).

Schema-1 `provider-mode.txt` and `provider-mode-unconfirmed.txt` use `IApplicationDataPaths` and the shared atomic preference store. Unknown schema/shape, noncanonical modes, invalid UTF-8, oversized or unconfirmed state throws `InvalidDataException`, never a default. Reset explicitly saves LocalOnly, following response-mode set-to-default semantics; other preferences are untouched ([storage](../src/Kora.Application/Configuration/LocalModelProviderModePreferences.cs)).

Host-held choices bind owner, preference revision, original channel, admitted active session/generation and live ownership/privacy/call eligibility. Original intent, REQUESTED/terminal trusted audit, atomic save/readback and durable completed control receipt precede confirmation. Protected/Unknown original voice writes are denied; interrupted writes remain unavailable across restart and require explicit saved-state/evidence repair ([workflow tests](../tests/Kora.Application.UnitTests/Configuration/ProviderModeConfigurationServiceTests.cs)).

At the first policy-bound turn, the [host](../src/Kora.Application/Dependencies/ModelTurnHost.Policy.cs) seeds revision 1 from confirmed device state after existing session/task admission. Subsequent device edits do not replace an initialized session's volatile policy. Default/Local/Hosted choices, LocalOnly refusal, LocalFirst exact handoff review and revision invalidation retain their existing semantics ([consumer tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ProviderPreference.cs)).

Preference publication adds no adapter, qualification, account, destination, network, grant or egress path. HostedPreferred remains unavailable without an adapter and DeniedEgress even with fully qualified fake registrations. Bootstrap reasoning is unchanged; the native review-only consumer below adds no real hosted inference ([fail-closed tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ProviderPreference.cs)).

Deterministic fake/private-storage, shared SQLite lease and native binding tests cover this bounded increment; no experiment evidence is removed or claimed migrated ([storage integration](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteProviderModeConfigurationTests.cs), [native contract](../tests/Kora.Windows.IntegrationTests/ProviderModeConfigurationUiContractTests.cs)).

### Delivered Bounded Exact Native Handoff Review - 2026-10-10

**Settings > Providers > Review pending exact provider handoff** consumes the existing workflow's volatile source of successfully audited, host-issued `ModelHandoffOffer` references. At most sixteen pending offers are retained. Text, paths, serialized offers, model output, cache records and trace headers cannot create an entry.

Production has no qualified adapters and honestly reports **Unavailable: no pending qualified host-issued offer**. No sample offer is manufactured.

The [Application lifetime](../src/Kora.Application/Dependencies/ModelHandoffReviewSession.cs) freshly revalidates original request/session/task, active generation, exact policy/destination/catalogue/control revisions and the pending question through `HostQuestionReviewService`. Deferred operations retain the original request and causal Activity links; selecting another session cannot retarget a card.

The [native surface](../src/Kora/ModelHandoffView.axaml) shows offer ID/revision, question ID/revision, original request/origin, session/generation, task revision, policy/control revisions, typed reason, destination/model/catalogue revision and validity.

The complete exact serialized envelope is inert plain text: original request, system policy, every evidence item's identity/revision/request lineage/content/disclosure and the tool catalogue/output bound. Existing complete 32,768-byte and sixteen-evidence limits are reused without truncation. Typed disclosure labels accompany exact evidence-removal controls.

There is no affirmative preselection, copy/export, content logging/persistence, speech, link activation or arbitrary-context preview route.

Explicit approve/decline/cancel call the **same** workflow. Selected evidence removal cancels the old question, retires the old offer and exposes a new reduced exact envelope. **Read complete exact envelope** is required again, with no inherited approval.

Close/disposal cancel when authority is available and always retire volatile content. Expiry, task/session retirement, changed policy/control/privacy/ownership, cancellation and late callbacks fail closed. Native refresh does not answer unrelated pending questions or select a work/voice session.

Instance handoff is held until actual native review reads/decisions/closure finish. Cleanup retains its owned cancellation resources until operations terminate; closure does not turn unfinished I/O into a quiescence claim.

Confirmation means **exact context review only**. The typed outcome displays unavailable runtime/account/final-request-egress gates and **nothing sent or executed**. No runtime/egress adapter, provider/account enablement, grant, send, execution, fallback or retry is implemented. LocalOnly preference/default and per-turn Default/Local/Hosted semantics remain unchanged.

Deterministic qualified fakes exercise actual offer-to-consumer wiring and exact-limit/lineage/lifecycle failures. [Private SQLite tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteNativeHandoffReviewTests.cs) exercise genuine original-intent/question/required-audit transaction and rollback boundaries. XAML/composition contracts are not installed keyboard/screen-reader/DPI acceptance.

RT1 source-built final bytes, RT2 all-path native lifecycle, MG1 released-runtime envelope/admission, execution-account, local-floor/offline and unique native procedures have different subjects. All experiments and receipts remain **retain**, with no equivalence, retirement or gate-closure claim.
