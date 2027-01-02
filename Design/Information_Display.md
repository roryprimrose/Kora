# Information Display and Rich Content

Status: passive native-text/Markdown readers and bounded provisional-answer
presentation are implemented. The guide, grant review and immutable
host-record readers share the bounded Markdig/Avalonia pipeline; authoritative
answer/approval controls remain separate.
The [integrated session content pane](UI_Workspace_And_Windows.md#integrated-session-content-pane---2026-10-25)
implements retained conversation/activity, ordinary current-response and fixed
session log/audit Details in the primary window. Standalone documentation and
specialized previews remain. Bounded native Mermaid and static HTML are admitted
as ordinary passive presentation; isolated HTML/browser execution, general result
routing, full artifact resolution and installed accessibility remain gated; see the
[delivery inventory](Implementation_Roadmap.md#current-delivery).

The separate [exact Settings-section navigation contract](User_Configuration.md#exact-existing-settings-section-navigation) selects an existing named native tab in the singleton Settings surface only.
Responses-tab navigation is not a retained-body, retired-response, model or private-content disclosure route ([native selection](../src/Kora/SettingsWindow.axaml.cs), [admission](../src/Kora.Application/ViewModels/MainViewModel.SettingsSectionNavigation.cs)).

Apply [product admission](MVP_Scope.md#product-admission-and-realignment) to display additions. Readable complex data, Markdown, admitted browser content, ordinary Find, wrapping and accessibility support the product. Standalone content-analysis buttons and engineering-only normal-workspace filters are not justified by the existence of a viewer or immutable snapshot.

## Plain-English text and voice

This section owns the wording contract for all information Kora provides to the user: errors, warnings, information messages, questions and choices, progress and completion feedback, text and voice answers, settings titles and descriptions, navigation, buttons, tooltips, empty states, accessibility labels and end-user help.
Apply it to host-authored copy and bundled response instructions; guide model answers where possible without changing their meaning or claiming that generated content is guaranteed to comply.
These are implementation and review rules, not a claim that existing copy has been revised or a new summarization capability has been delivered.

The approved outcome is understandable voice/UI interaction and readable results ([product scope](MVP_Scope.md#approved-core-outcomes)).
For example, a user changing a microphone setting or encountering a failed request needs to understand what happened, what it means and what to do next without knowing Kora's architecture.
The host owns status, recovery, settings and consent wording; extensions and model instructions follow the same wording rules for their contributions, without gaining authority over host controls.

### Write for the user's task

- Use plain English and familiar words. Prefer "save", "use", "allow" and "try again" to "persist", "utilize", "authorize execution" and "retry the operation".
- Lead with the answer, outcome or decision. Add only the context needed to understand it or act safely.
- Use short sentences, active voice and one idea per sentence. Name the affected item when "it" or "this" would be ambiguous, especially across sessions.
- Describe the user's action or experience, not internal machinery. Say "The microphone is disconnected", not "The capture endpoint is unavailable", when disconnection is known.
- Use necessary technical terms when the user needs them to choose, diagnose or follow exact instructions. Explain an unfamiliar term briefly on first use; preserve product names, commands, units and values.
- Use the same name for the same setting, action and state across UI, speech and help. Do not expose internal IDs, revisions, hashes, class names or protocol states in ordinary copy.
- Be direct, calm and respectful. Avoid blame, repeated apologies, filler, jokes, celebratory language and reassurance that the outcome does not support.

Engineering design documents, code identifiers and diagnostic records may remain technical. User-requested technical answers may be detailed; plain English does not mean removing the technical substance they asked for.

### Keep the useful information, remove the rest

Use these defaults when drafting, not hard word limits:

| Surface | Default shape |
|---|---|
| Titles, labels and buttons | A short phrase; buttons name the action, such as "Save changes" or "Cancel". |
| Settings descriptions and tooltips | One short sentence explaining the effect; add a condition or consequence only when it changes the choice. |
| Error, warning and information messages | One or two short sentences with the outcome or risk and the available next action. |
| Questions | One clear decision with distinct, understandable choices; retain coherent multi-field forms where required. |
| Progress and completion feedback | The current action or verified result; omit implementation steps that do not help the user. |
| Text and voice answers | The direct answer first, then necessary explanation, caveats or steps. |
| End-user help | Task-focused headings and short steps using the actual control names or exact command syntax. |

Do not repeat a title in its description or narrate an obvious control. Do not show routine success messages when the changed state already gives sufficient feedback.
When a result needs more detail, use the existing admitted detail/help surface where available, with a short explanation of what it contains.
Keep the answer, essential caveats, safety warnings and required decision information visible in the main interaction; optional details must not be the only place to learn a consequence.
Do not add a new details framework, verbosity setting or model call solely to shorten copy.

Concision must preserve the affected item, scope, important quantities, uncertainty, limitations, source/citation meaning, privacy implications and safe next action.
Never truncate content or remove qualifications to meet a sentence or word target.

### Make messages truthful and actionable

An issue message must not merely announce "Failed", "Unavailable" or "Something went wrong". Give the user enough context and direction to continue:

1. **What is affected?** Name the action, setting or item that is not working and any relevant impact, such as unsaved changes.
2. **Why?** Explain the verified user-relevant reason or missing prerequisite. If the cause is unknown, be explicit about that uncertainty without guessing.
3. **What next?** Give a specific, safe next step using the actual control or location, such as selecting a microphone in Settings, rather than "Check your configuration".

Apply this to errors, blocked actions, disabled controls, unavailable options and empty states caused by an issue, not just modal messages.
Apply it equally to not-yet-loaded, waiting and pending states: "Not checked yet" or "Not loaded" alone is incomplete. Say why it has not happened and what the user can do, naming the control that does it.
Keep the reason and recovery visible beside the affected control or in the main feedback; a disabled control, status code or tooltip alone is not a recovery path.
Where useful, explain how the user can tell that recovery succeeded. Preserve their input and review state where the owning workflow permits it.

Host-authored recovery that depends on a setting carries a typed, labelled Settings link through the existing
[Settings navigation route](User_Configuration.md#exact-existing-settings-section-navigation).
Its destination is a declared `settings.*` setting or leading namespace; the label names the useful action,
not the internal path. Opening a link changes no setting, permission or installation and requires fresh
local input, a current feedback source and the owning unlocked native view. Status links do not replace an
existing answer to make themselves clickable. Successful environment checks remain quiet and preserve any
current answer.

Command replies may retain inert link labels and destinations in their private conversation history.
Content-free retention markers keep neither. Retained data is not renewed authority: opening a historical
link requires the exact current conversation entry, current host access and a fresh guarded local action.
Assistant-authored messages use the current configured assistant name; product, executable, protocol,
diagnostic and fixed wake identities remain unchanged.

When recovery depends on Windows permissions, another person or an external service, identify what must change and who can change it when known.
If there is no known safe user action, say that recovery is not currently available rather than inventing a fix. Offer an existing admitted help/diagnostic route only when it can help.
Do not use "Try again", "Restart Kora" or "Contact support" as stock advice: the action must be supported, available and appropriate to the known failure.

- **Errors:** State what could not be completed and the known user-relevant reason. For invalid input, identify the affected field and explain the accepted value, format or range. Offer only an available, safe recovery action. If the cause is unknown, say so without guessing why.
- **Warnings:** State the consequence and the choice before the user acts. Distinguish a risk from an event that has already happened.
- **Information:** Explain only a state or change that matters to the user. Clearly distinguish unavailable, disabled, waiting and working states.
- **Questions and confirmations:** Ask directly, identify the affected item and explain consequences that change the decision. Use action-specific choices rather than ambiguous "OK" or "Yes" where possible.
- **Feedback:** Distinguish proposed, awaiting approval, started, completed, failed and cancelled outcomes. Do not say "Saved" before a confirmed save or "Stopped" while work is still stopping.
- **Uncertain outcomes:** State uncertainty explicitly. For example, use "I couldn't confirm whether the file was saved. Check the destination before trying again." only when that uncertainty is the observed outcome; do not promise that nothing changed or suggest an unsafe automatic retry.

Preserve the complete review required by the owning [interaction](Interaction_And_Sessions.md) and [security](Security_Data_Flows.md) contracts.
Explain the action, target, data/destination, scope and relevant retention or irreversible effects in ordinary language; do not hide them behind a shorter confirmation.
In an explicit AI service change review, show exact model or option identifiers only when display names are ambiguous. Show account identifiers only when needed to distinguish the reviewed account scopes. Ordinary status messages keep friendly names.
Distinguish local processing from sending information to a named external provider when that distinction is relevant. A clear explanation never replaces required consent, authentication or host-owned approval controls.

Present a readable explanation separately from technical diagnostics. Do not display raw exception text, stack traces, provider payloads or internal reason codes as the ordinary message.
Keep required typed diagnostics and audit outcomes through the existing privacy-safe paths; a copy change must not suppress them or put user content or secrets into logs.
Technical details belong only in an existing explicitly requested, admitted diagnostic surface when needed.

### Settings and help

- Name a setting by the behavior the user controls, not its implementation property. Describe what changes when it is enabled or changed.
- Explain prerequisites, trade-offs, units, limits or local/external effects when they matter to the choice. Do not imply that selecting an unavailable option enables it.
- Keep exact setting IDs, stored values, aliases and command syntax stable unless a separate behavior change is authorized. If a visible title changes, update directly related help and references and preserve the owning navigation/search contract.
- Write help as a way to complete a task, not a catalogue of internal services. State prerequisites and unavailable boundaries where relevant, and describe the verified outcome and recovery path.
- Keep labels and essential explanations readable at supported window sizes and text scales. Do not rely on a tooltip, colour, icon or speech alone to communicate required information.

### Text and speech carry the same meaning

Use natural spoken sentences rather than reading UI markup or technical identifiers aloud. Avoid speaking long URLs, paths, tables or code unless required by the task or exact review.
A spoken answer may be shorter than the full visual answer only when that presentation is admitted and retains the answer, material caveats, uncertainty and required decision information.
Do not reduce an approval or safety review to "See the screen"; preserve equivalent voice/UI review wherever the owning contract permits it.

The [spoken-summary limits](#detail-routing-and-offer-interaction) remain authoritative: drafting targets do not replace runtime caps or authorize truncation, model shortening or bypassing exact readback.
When current policy refuses speech, provide the required full visual recovery rather than inventing a shorter spoken substitute.
Respect output consent, call/privacy restrictions and [question-channel rules](Interaction_Fallback.md#product-requirement); changing wording must not cause speech or microphone activity.
Keep [speech captions](#optional-speech-text) tied to the actual spoken text, not a separately rewritten version.

### Illustrative rewrites

These examples illustrate wording, not current UI strings or promises of available recovery. Use each only when its facts and actions match the actual operation.

| Avoid | Prefer | Condition |
|---|---|---|
| "The selected capture endpoint is unavailable." | "The microphone is disconnected. Choose another microphone in Settings." | Disconnection is known and microphone selection is available. |
| "Configuration persistence completed successfully." | "Changes saved." | The save has completed and separate feedback is useful. |
| "Topmost response presentation" | "Keep the response window on top" | The setting controls only whether that window stays above others. |
| "Enable topmost presentation behavior for the response surface." | "Keep the response window above other windows." | Use as the description of that same setting. |
| "Do you wish to proceed with deletion of the selected session entity?" | "Delete this conversation and its saved history?" with "Delete conversation" and "Cancel" | The reviewed operation deletes both; include any additional required retention or copy disclosure. |
| "The operation could not be completed due to an unexpected exception." | "I couldn't save your changes. Try again." | Failure is confirmed and retry is safe; do not use for an uncertain save. |
| "Saving failed." | "I couldn't save your changes because the drive is full. Free some space, then try again." | The drive-full cause is verified and retry is safe after space is available. |
| "Voice is unavailable." | "Windows has blocked microphone access. Allow microphone access in Windows privacy settings, then try again." | Windows permission denial is verified, the user can change it, and a fresh request is safe. |
| "Invalid value." | "Enter a number from 0 to 30." | The affected field is identified and that is its actual allowed range. |
| "The assistant is currently executing the requested operation." | "Saving your changes..." | A save is actually in progress; use the real action for other work. |

### Implementation review

Review new or changed user-facing wording in its actual context, not just as isolated strings:

1. Can a user understand the answer, state or decision without knowing the implementation?
2. Is every sentence useful, and does the main interaction contain all required information?
3. For each issue, can the user tell what is affected, why it cannot work when known, and the specific safe next step or explicit lack of recovery?
4. Are the outcome, uncertainty, consequences and suggested actions accurate for success, failure, cancellation and unavailable states?
5. Do text, speech, captions, accessible names and help use consistent terms and preserve the same essential meaning?
6. Are required consent/review details, exact source content and privacy-safe diagnostics unchanged?

For implementation changes, add focused behavioral regressions where wording depends on state or affects review, recovery or accessibility. Do not use string-length checks or readability scores as proof of clarity.
Use existing layout, channel and speech-bound checks when affected. Report which checks ran; neither these instructions nor automated copy checks establish installed accessibility or model-output qualification.

## Explicit exact retained-answer file export

The native conversation row's **Export exact answer...** action reviews one currently admitted retained final ASSISTANT body, never a session-wide latest result or rendered projection. Destination selection and passive Details grant no write authority.
The [separate review view](../src/Kora/ExactAnswerExportView.cs) shows complete original text, conversation/result identity, exact destination, UTF-8/no-BOM format and the retention disclosure before a separate original local-UI confirmation.
It uses a supporting tab in the existing workbench; genuine OS destination selection remains external. Loss of review/source authority clears private text and retires consent without releasing an active writer's destination before actual completion ([hosted and compatibility regressions](../tests/Kora.Windows.IntegrationTests/ExactAnswerExportControllerTests.cs)).

The destination/retention review and complete answer have independent bounded
scrolling areas, including at the minimum 480-by-400 native size. Long paths
remain complete, not abbreviated. Confirmation and cancellation captions wrap
inside their available width, and long terminal outcomes scroll separately.
Reading, resizing and scrolling do not confirm a write. Keyboard activation
uses the same single-use confirmation and cancellation controls.

The [single-use review owner](../src/Kora.Application/Presentation/ExactAnswerExportReview.cs) revalidates the exact source and private/control/presenter lifetime across selection, review and staging.
The [dedicated Windows writer](../src/Kora.Windows/Presentation/WindowsExactAnswerExportWriter.cs) admits canonical fixed-drive text/Markdown destinations outside protected storage, holds ancestor identities, creates without replacement, flushes durably and verifies exact saved bytes. Existing destinations require a fresh new-file selection.

Cancellation/failure before publication and uncertain committed effects remain distinct; no uncertain automatic retry, overwrite, shell/browser open, clipboard disclosure, model execution or activity renewal is added.
Files leave Kora retention and may be copied or synced by the selected location; conversation/data deletion does not delete exports or inherited copies.
Deterministic [native transaction tests](../tests/Kora.Windows.IntegrationTests/ExactAnswerExportWriterTests.cs) and [authority/audit tests](../tests/Kora.Application.UnitTests/Presentation/ExactAnswerExportReviewTests.cs) do not qualify installed accessibility or provider/hardware readiness.

## Separately reviewed bounded evidence-page export

Retired. Audit and Logs have no evidence-page writer, export review or model
answer workflow. Reserved phrases cannot fall through to a conversation.
**Copy details...** reviews one current record and discloses clipboard exposure;
it cannot copy a page or arbitrary properties. A reviewed problem report and
an original answer export are separate operations, not alternative ways to
send this page. Neither changes audit authority or retention.

## Bounded provisional local answers

Use ordinary **Submit** with **Local only** selected in Settings and no enabled effective conversation tools for a tool-free local stream. The separate **Answer locally (no tools)** button is removed; an empty ordinary catalogue with clarification disabled becomes None without widening captured limits ([restriction owner](../src/Kora.Application/Configuration/McpCapabilityPreferences.cs), [single-Submit decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27)).

The primary conversation, Sessions and Chat window label arriving text **Provisional answer - not retained**. Tool-enabled and clarification turns remain buffered; existing hosted streaming/buffering behavior is unchanged ([native controls](../src/Kora/SessionInteractionView.axaml), [adapter selection](../src/Kora.Application/Dependencies/ModelTurnHost.Questions.cs)).

Only decoded assistant-content snapshots from the bounded native Ollama NDJSON decoder enter this presentation. Every envelope, model identity, field, Unicode string and cumulative wire-byte charge is validated; normal terminal framing and EOF are required. The reconstructed complete answer still passes existing whole-response validation. JSON envelopes, tool calls and nonempty thinking fields cannot become provisional answer text ([decoder](../src/Kora.Windows/Dependencies/OllamaToolWire.Streaming.cs), [whole validation](../src/Kora.Windows/Dependencies/OllamaToolWire.cs), [transport regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaToolTransportTests.Streaming.cs)).

Snapshots remain volatile, inert plain text, without Markdown detail routing, automatic speech, persistence or content logging. Publication awaits the receiving view and revalidates exact host turn, source, session/task generation, private control and native view lifetime. Stop targets that conversation's displayed running task independently of the busy composer; cancellation retires provisional text but does not claim rollback or resource termination ([host fences](../src/Kora.Application/Dependencies/ModelTurnHost.Questions.cs), [native lifetime](../src/Kora/SessionsViewModel.ConversationCancellation.cs), [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Streaming.cs)).

The [receiving view model](../src/Kora/SessionsViewModel.ConversationCancellation.cs) shows the first admitted snapshot without a batching delay. Within the same visible answer, only changed text notifies bindings; repeated snapshots still pass admission. [Headless Submit tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Streaming.cs) check the bound text before completion and after Stop.

An earlier request's deferred execution notifications cannot clear a subsequent
request's current provisional pane or replace its displayed Stop target in the
same session. Retirement remains bound to the exact host request and lease;
the subsequent request still clears on its own completion, cancellation or
authority loss ([cross-turn native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.StreamingRetirement.cs)).

The original USER remains retained under existing rules. Only a fully validated successful final answer can enter the existing ASSISTANT/HOST/task/audit transaction; malformed, oversized, cancelled or truncated streams cannot retain partial answers. Owned work remains joined before a confirmed terminal outcome. This increment does not enable rejected/unqualified local profiles or qualify hardware, installed accessibility, hosted streaming or provider availability ([retention owner](../src/Kora.Application/Hosting/SessionConversationService.Execution.cs), [host regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Streaming.cs), [I/E/Q policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

### Separately admitted native Claude text streams

The Claude text stream runtime reuses this canonical typed progress and inert provisional pane, not a renderer variant. Positive exact model/compute/token-ceiling stream evidence, automatic current-authority admission for Count Tokens and Messages, strict SSE terminal/EOF validation and actual disposal join are additional boundaries. Unknown evidence leaves it unavailable ([complete interaction and bounds](../docs/claude-requests.md#native-text-streaming-runtime), [native decoder](../src/Kora.Windows/Dependencies/ClaudeAnswerStream.cs), [progressive host/retention tests](../tests/Kora.Windows.IntegrationTests/HostedClaudeSessionRequestTests.Streaming.cs)).

## Delivered bounded response-window preference commands

The [exact response-window grammar](../src/Kora.Application/Configuration/ResponseWindowCommand.cs) admits inspect/set/per-option reset for existing device-local AlwaysShow and Topmost, plus four explicit natural on/off phrases.
Typed and current-name activated voice routes delegate to the same native setters and trusted audited preference writer; they add no tool/model/external-content or arbitrary window authority
([command workflow](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs), [native setters](../src/Kora.Application/ViewModels/MainViewModel.cs)).

Results use transcript status rather than response presentation: no immediate speech, response reveal, source restoration, question answer/cancellation or security-panel replacement. Reserved malformed commands clarify before those routes.
Mutation requires the original owning unlocked host admission; the existing writer rechecks privacy/owner/call/voice epochs around commit and suppresses stale success
([command workflow](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs), [writer](../src/Kora.Application/ViewModels/MainViewModel.Preferences.cs)).

AlwaysShow suppresses inactivity hiding only; dismissal and private/source/call revocation still win. Topmost changes only Kora's response preference, never OS-wide state, activation, foreground consent, geometry, retention or speech/caption mode.
Each off/reset preserves the companion Boolean, saved position and separate timeout ([defaults](../src/Kora.Core/Configuration/ResponseWindowSettings.cs), [native notifications](../src/Kora/ResponseWindow.axaml.cs), [show admission](../src/Kora/ResponseWindowController.cs)).

Unknown/malformed or externally changed saved state cannot be overwritten using cached defaults; failures and uncertain commits require explicit saved-state/audit inspection and a fresh request after repair/restart.
[Deterministic tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ResponseWindowCommands.cs) are implementation evidence only: no new hardware, installed UI/accessibility, acoustic, provider or RC qualification is claimed.

## Delivered retained original USER / typed HOST Details - 2026-10-14

The separate [native Reply interaction](../docs/reviewed-context.md#reply-deliberately-to-one-exact-assistant-answer) displays the exact selected retained ASSISTANT answer as inert LocalOnly evidence beside a distinct unchanged follow-up review, never pasted into the composer or promoted to approval/system authority. Reply has its own cancellation and stale-presenter fences; passive Details and original-USER reuse do not acquire reply or submission authority ([reply owner](../src/Kora/ReviewedContext/SessionsViewModel.AssistantReply.cs)).

After an explicit conversation Read or Search, the [shared native row](../src/Kora/ConversationPresentation.axaml) offers **Details - exact original USER / separate HOST** in Sessions and compact wherever that row is projected. Opening either surface or selecting session metadata reads/opens no Details automatically.

The [canonical resolver](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs) admits only the actual exact-session retained record: immutable request/task/sequence, record revision, original generation/time and byte-exact USER body. [RetainedConversation](../src/Kora.Core/Presentation/AdmittedDetailContent.cs) is a distinct typed origin, not `FinalizedResponse`, history receipts or model authority.

The existing [viewer controller](../src/Kora/DetailWindowController.cs) renders inert plain text. [Message Details](../src/Kora/DetailContentView.axaml.cs) shows the source caption and local submission time, then the exact message. A separate request status follows the body. The transcript and Details share [plain-language outcomes](../src/Kora.Application/Presentation/ConversationMessageStatus.cs): a timeout does not prove that work stopped, and checking work does not retry it. The original outcome, reason, task state, body SHA-256 and reference/revision remain unchanged. The reader keeps model labels, source fallback warnings and operation failures visible without routine renderer messages or unavailable copy controls. Reopening deduplicates the same snapshot under native-text-v1's existing eight-viewer/source/search limits; conflicts never follow newer content.

Exact storage/session/source/private/control/owner checks run at resolution and final publication. Only explicitly opened records receive bounded passive source revalidation. Selection/source loss, session disposition/retention, privacy and disposal revoke content/search and fence delayed publication. Retained Done stays Done without Resume or meaningful activity renewal.

An explicit conversation refresh that fails with an unavailable or changed exact source retires that session's open conversation Details, selected text and Find state before returning, rather than waiting for periodic reader revalidation. It preserves independent unsent input and retained records; recovery requires a fresh explicit read/open. A pending or successful unchanged refresh alone does not retire the reader or its Find/selection.

This route grants no clipboard/export authority: exact-source, selection and automatic copy remain blocked by [viewer state policy](../src/Kora.Application/Presentation/DetailViewerState.cs), including keyboard/programmatic paths. Existing document/history/web copy policy is unchanged. No model, tool, provider, egress, generated content, auto-offer or broader runtime/hardware/accessibility qualification is delivered.

### Native admitted-text literal Find

In Details, type in **Find** (Ctrl+F) to reveal **Find first** and **Clear Find**. **Cancel Find** appears with a result count, and **Next** and **Previous** appear when a match can be navigated. Only frozen in-memory displayed text is searched. Exact source and continuous semantic text remain distinct projections; switching source resets navigation. **Find in request status** searches only the displayed status note, including its label, never the original message or hidden outcome codes.

[Viewer state](../src/Kora.Application/Presentation/DetailViewerState.cs) uses the canonical [SnapshotLiteralFind.FindCounted](../src/Kora.Core/Context/SnapshotLiteralFind.cs) policy shared by clipboard/local-file Find: case-sensitive unchanged spaces, nonempty well-formed one-line query, at most 256 UTF-16 characters / 512 strict UTF-8 bytes, complete nonoverlapping count and **no wrap**. Previous follows the same forward nonoverlapping sequence, not an overlapping alternative. Invalid queries are rejected visibly, not normalized or shortened. One inert bounded span, end-exclusive UTF-16 location and selected ordinal (for example, **Match 2 of 5**) are exposed. Direction exhaustion hides the match but retains its cursor and ordinal for reverse navigation.

Counts are volatile presentation state over only the exact currently admitted bounded reader text, or only the separate typed HOST observation when explicitly selected. They do not claim complete source, corpus or historical coverage and never combine USER, ASSISTANT, HOST, hidden metadata, source and rendered projections. A completed zero-match search exposes **0 matches**; edited, cancelled, invalid, unavailable or retired searches expose no count/ordinal. All native Details origins share this state contract and their existing Find admission; no unavailable profile is enabled. The count is computed on an explicit Find action, never a property read or idle refresh, and requires no new source read.

**Show match in reader** deliberately selects and reveals the current body occurrence with its surrounding admitted text. Structured results switch to **Continuous text**; **Exact source** stays exact source, with no offset translation between projections. Separate HOST matches remain in their own inert observation and cannot reveal the USER/ASSISTANT body. Editing, cancelling, changing projection/target or moving/exhausting the Find cursor retires the Find-owned selection; unrelated manual selection is not cleared. Admission and the exact query/projection/span are rechecked across layout, selection and focus. Failed or retired reveal claims no selection. No source read, clipboard disclosure, model use, retention change or profile enablement is added.

Query edits, projection/target changes, render/load completion, Cancel and Clear retire the cursor, count and ordinal; Cancel retains the query, Clear releases it. Close, disposal, source/revision replacement or failed private/source admission release all viewer text and fence publication/focus, including reentrant retirement. Focus failure also retires the result rather than claiming success. Find is synchronous bounded in-memory work with no additional reader, task, timer or cancellation resource. Native Ctrl+F/Enter/F3/Shift+F3 and Escape preserve query/match/close focus behavior; the inert match follows existing reader text scale. A separate native accessible count status exposes the displayed count/ordinal without duplicating it in the match or outcome names, and is not a live region announcing each keystroke.

Ctrl+A in the focused Find query selects only that query for replacement, without switching the admitted reader projection or moving focus to the result. Outside the query and native code readers, Ctrl+A retains its continuous-content selection behavior. Source/private retirement still clears the viewer before either selection route; query selection grants no clipboard authority.

Find adds no admission/open route, clipboard/export, persistence/schema, logging/query telemetry, provider/egress, meaningful activity or execution authority. Existing independently admitted copy controls are unchanged; retained conversation copy stays blocked. Portable and headless tests are implementation evidence, not installed/accessibility/hardware or full qualification.

The inert match viewport scrolls within a 100-DIP height bound without shortening text. Headless checks exercise the complete maximum-length match at 75%, 100% and 200% reader scale in the minimum-size window while retaining a visible reader; they do not replace installed visual/accessibility qualification.

### Volatile Details reader wrapping

The native Details reader offers **Wrap reader text**, checked by default, for
plain text, exact source, continuous semantic text and labelled source fallback.
Uncheck it to inspect long aligned lines with horizontal scrolling; check it again
to fit the reader width. The native checkbox supports pointer, keyboard and toggle
automation. It is hidden while reading the structured document, whose code-block
wrapping remains separate.

The choice is volatile presentation state, not a saved setting. Integrated session
Details includes it in the existing bounded exact-reference reading-position
snapshot. Hide releases text and Find; explicit Show repeats current admission,
then restores the projection and wrapping before layout and scroll offsets so a
wide result does not lose its horizontal reading position. A different reference
without a remembered position starts wrapped. Source/private retirement does not
grant restoration authority. The offsets settle after the initial native caret
reveal; intervening input or retirement cancels that deferred restoration.
This includes Alt+H heading-index navigation: its explicit focus and scroll take precedence over a pending restored offset ([native regression](../tests/Kora.Windows.IntegrationTests/FinalDocumentInteractionTests.Headings.cs)).
Toggling wrapping does not change the immutable source, logical lines, selection,
caret or literal Find cursor/count, and it neither reads another source nor acquires
clipboard authority.
Source/private retirement clears the reader and disables the old control; reopen
the exact source through its normal admission route to recover. An independent
new reader starts wrapped. Deterministic native regressions are implementation
evidence, not installed assistive-technology qualification.

## Delivered passive exact-conversation search - 2026-10-13

The selected Sessions conversation pane now separately searches original retained USER bodies and typed HOST outcomes/reasons/task states. It shares the chronological native inert row template; full exact body and original request/task/sequence remain data, not model answers, generated summaries, ranked citations, rich links or execution controls.

Queries/results are volatile private presentation. Existing admitted conversation pages, exact query-bound snapshot continuations and final source/private revalidation own disclosure. No clipboard/export/speech/egress, logs-as-body source, hidden model history or cross-session content search is introduced.
The older Question/Answer receipt `HistorySearch` and diagnostic evidence remain separate. See the [canonical search contract](Interaction_And_Sessions.md#delivered-passive-exact-conversation-lexical-search--2026-10-13).

## Delivered Native Current-File Literal Find - 2026-10-12

The shared exact local-file viewer adds explicit **Find first / Find next / Find previous / Clear literal Find** for its currently displayed immutable file, captured-folder item or revalidated retained Session attachment. This is case-sensitive, unchanged one-line literal navigation, nonoverlapping and without wrap, not ranked retrieval or a model query.

Only one exact bounded match is focused in the existing inert `NamedTextBlock` panel, with distinct literal identity/end-exclusive UTF-16 location. Complete original text is unchanged; no selectable source `TextBox`, clipboard, export, link, speech or external rendering path is introduced. Query/source/view retirement suppresses late disclosure and private closure clears native text.

See [semantics, private source admission and maintained evidence](File_And_Folder_Ingestion.md#delivered-native-current-source-literal-find---2026-10-12). Existing lexical/Markdown retrieval and citation limits are unchanged; native fixtures do not qualify installed/accessibility, model grounding or broader display/source authority.

## Delivered Preparation-Only Local Search - 2026-10-20

Original typed/current-name ACTIVATED `prepare file search for "<query>"` / `prepare folder search for "<query>"` pre-populates the existing exact volatile inspection window, not this viewer's Literal Find or a retained attachment.
It resets run-only lexical mode and clears old citations, with **PREPARED / REVIEW NEEDED** and no search/result claim ([native hook](../src/Kora/LocalFilePreviewView.PreparedSearch.cs)).

Raw final-quoted input preserves query characters. The scoped handoff freezes the admitted immutable source and rechecks queued admission; stale, closed, replaced or wrong-kind sources refuse. Only a separate native Search gesture executes the existing LocalUi-only audited path.
No read/search/refresh/metadata capture, provider, clipboard, persistence, Attach or consent authority is added ([owning contract](File_And_Folder_Ingestion.md#delivered-preparation-only-native-lexical-query---2026-10-20)).

## Delivered Immutable Volatile Web-Result Details - 2026-10-10

An actual successful original-user `get web page <URI>` result now offers **Open exact web-result details** in the compact response. It opens or activates the same immutable host-issued item/revision in the existing native-text-v1 viewer.
Opening, reopening, searching, source inspection and closing make no retrieval request, navigate no URI and change no task, grant, question, approval or session target.

The new `RetrievedWebResult` classification is an **untrusted external observation**, not EmbeddedDocument, FinalizedResponse or SessionHistory. The host captures the original admitted request/session/task/origin and privacy/control generation.
These are volatile host-request correlation, not a fabricated durable workspace admission. URLs, incoming trace headers and serialized result/model JSON cannot resolve or mint the current snapshot.

Complete inert typed provenance is included in bounded source: requested/final URI, media type, redirect count, retrieval time, truncation flag, exact returned normalized text SHA-256/UTF-8 byte count and limits.
The digest identifies returned normalized text, never original HTML/body, server identity or a fresh/live URI. Native chrome uses fixed labels of at most 256 characters; long identities remain complete in source, not abbreviated into authority.

The unchanged retrieval bounds are 256 KiB raw content, 60 KiB normalized text, five redirects and the existing 64 KiB serialized tool-result envelope.
Metadata plus exact text must fit the native profile's complete 256 KiB UTF-8 source bound; details fail explicitly rather than shortening any field or text. Successful empty returned text remains empty and is eligible through honest provenance, without invented content.

Only one current volatile web snapshot is retained. Replacing/dismissing/closing the response, cancellation, disposal, privacy/ownership/call/control change or failed source admission retires its reference and clears associated viewers/search/copy targets.
A removed old control cannot retarget the latest result. Closing only the detail viewer permits explicit reopening of the same still-current source. Eight native viewers remain the shared limit. Retirement also clears the compact response's matching web body, never an unrelated later response or required question/card.

Rendering is strictly inert plain text: no HTML, active links/images/scripts/styles, resource loading, browser, autodownload or further network. Private source/selection copy retains explicit native disclosure confirmation and fresh admission to that original snapshot.
Fetch/details create no persistence, export, speech/caption, diagnostic content, model context or provider transmission. Explicit local summary below is not an implicit consequence of retrieval or viewing. Existing session-history copy and passive retention stay separate ([fetch](../src/Kora.Application/ViewModels/MainViewModel.WebPages.cs)).

Maintained Core/Application/native fake and headless-binding tests cover provenance/digests/empty/truncation/bounds, actual response-to-viewer reuse, zero additional transport calls, retired controls and private/late/native-failure paths.
They do not qualify installed visual/accessibility/DPI, transport security, durable conversation/knowledge, general details or the unavailable parameterized model tool loop.

### Explicit Local Summary Of One Current Web Snapshot

`summarize current web result`, optionally prefixed by the current assistant name, and the exact-source native button prepare a review, not a model call. Confirmation names its one-use ID or uses its native control. Retrieval consent is not model source-use consent ([parser](../src/Kora.Application/Network/WebSummaryCommand.cs), [workflow](../src/Kora.Application/Network/WebSummaryWorkflow.cs)).

The [web action](../src/Kora.Tools/Network/WebResultSummarize.cs) preserves complete normalized text and inert provenance as LocalOnly evidence and refuses complete serialized envelopes above 32,768 UTF-8 bytes. Its shared credential screening is narrow reject-only assistance, not comprehensive sensitivity detection or source-use approval. Addresses confer no authority.

The [view model](../src/Kora.Application/ViewModels/MainViewModel.WebSummary.cs) preserves the original response/details and displays admitted model text separately with fixed attribution. It adds no automatic inference, retrieval, speech, history, hosted fallback or model action. Source/reference, response/control/presentation, privacy/recovery/call epochs and review expiry fence late publication.

The [review](../src/Kora.Application/Network/WebSummaryReview.cs) discloses the exact fresh `Local context` session and source-free receipt retention. Confirmation preserves the original-input channel; it cannot silently select or retarget another session ([target](../src/Kora.Core/Dependencies/LocalContextSessionTarget.cs)).

The [web bridge](../src/Kora.Application/Network/WebSummaryModelExecution.cs) consumes the shared [Core runner](../src/Kora.Core/Dependencies/IModelContextRunner.cs). Review stores no envelope. A distinct exact target receives durable admission before evidence is bound to its [lease](../src/Kora.Core/Dependencies/IAdmittedModelContextTurn.cs), never to the volatile fetch/source request.

The [shared workflow](../src/Kora.Application/Dependencies/LocalContextTurnWorkflow.cs) owns source-free durable receipts and quiescence. The [web action](../src/Kora.Tools/Network/WebResultSummarize.cs) owns credential screening and complete-envelope construction, not sensitivity approval. The local-only envelope disables tools; shared source-current checks fence dispatch and late return.

[IWebResultModelUsePolicy](../src/Kora.Core/Network/IWebResultModelUsePolicy.cs) supplies a separate affirmative source-specific risk/use decision over the complete exact snapshot under the [reviewed LocalOnly contract](Security_Data_Flows.md#reviewed-localonly-source-use-risk-admission). Retrieval consent, user confirmation, LocalOnly labeling and narrow credential heuristics alone cannot replace it. Unknown or denied decisions prevent context/provider dispatch.

The composed [shared source-use policy](../src/Kora.Application/Context/LocalSourceUsePolicy.cs) screens the complete source and observed addresses, admitting only private LocalOnly use under the explicit 2026-10-29 decision, not a non-sensitivity claim. Detected risks deny use; malformed/unknown screening remains unavailable before durable admission or envelope construction. Runtime qualification remains independent and unavailable.

The [web bridge](../src/Kora.Application/Network/WebSummaryModelExecution.cs) rechecks policy after asynchronous admission, through the shared execution validator and before late presentation. A denied/unknown observation permanently closes that use; later allowance cannot revive it. No retry, fallback, source rewrite or secret-free claim is introduced.

Unqualified production registrations stay unavailable; denied/uncertain results disclose no answer or fallback ([host](../src/Kora.Application/Dependencies/ModelTurnHost.cs), [bridge](../src/Kora.Application/Network/WebSummaryModelExecution.cs)).

The [protocol](../src/Kora.Core/Dependencies/ModelToolProtocol.Context.cs) and [native framing](../src/Kora.Windows/Dependencies/OllamaToolWire.cs) preserve `ModelToolMode.None`. Tool requests are denied before registry execution. Fake success is not provider qualification.

[Push-to-talk](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs) reports capture status without replacing an existing exact web response. Activated summary and confirmation can therefore name that same current snapshot; other response replacement still retires it ([voice/source tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.WebSummaryBoundaries.cs)).

[Tool tests](../tests/Kora.Tools.UnitTests/Network/WebResultSummarizeTests.cs), [workflow tests](../tests/Kora.Application.UnitTests/Network/WebSummaryWorkflowTests.cs) and [presentation tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.WebSummary.cs) use deterministic sources/adapters.

[Lifecycle](../tests/Kora.Application.UnitTests/Dependencies/LocalContextTurnWorkflowTests.WebSummary.cs), [tool denial](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.WebSummary.cs) and [native binding](../tests/Kora.Windows.IntegrationTests/WebResultDetailsBindingTests.cs) cover production seams. They do not qualify providers, offline/containment or summary quality.

[Lease-first web tests](../tests/Kora.Application.UnitTests/Network/WebSummaryModelExecutionTests.cs) prove evidence is bound only after admitted target resolution, foreign leases receive no source, and overflow/cancellation/source closure disposes the lease without model dispatch.

[Policy tests](../tests/Kora.Application.UnitTests/Network/WebSummaryModelExecutionTests.cs) use explicit allowed/denied/unavailable fakes; [shared tests](../tests/Kora.Application.UnitTests/Dependencies/LocalContextTurnWorkflowTests.WebSummary.cs) exercise production unavailability and policy revocation. Fake success demonstrates workflow behavior, not real source classification.

## Delivered Exact Native Provider-Handoff Review - 2026-10-10

The [native handoff view](../src/Kora/ModelHandoffView.axaml) displays actual audited host-issued offers: original session/task/request/origin, question/offer identities/revisions, generation/control/policy/destination/catalogue revisions, typed reason and validity. Production shows unavailable/no pending qualified offer.
The view is a supporting workbench tab; closing or losing its presentation retires the original review and joins its dismissal. Reduced evidence needs fresh complete review, and context approval is not physical-send consent ([hosted SQLite regressions](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteNativeHandoffReviewTests.Workbench.cs)).

The complete exact context/evidence/tool envelope retains the existing 32,768-byte/sixteen-evidence bounds. It is inert non-selectable text with provenance and typed disclosure labels, never Markdown/HTML, authority-bearing display text or fabricated samples.

No copy/export, speech, content logging/persistence, link, provider execution or send controls exist. Approval has no default selection and confirms only exact context. Selected evidence removal retires the old offer/question and requires a fresh complete reduced-envelope read; refresh cannot inherit approval.

Application owns cancellation, one-use and late-response suppression. Close/privacy/ownership/expiry and changed session/task/policy/control clear content rather than retargeting it. Unrelated questions/viewers remain independent. Installed native and provider acceptance stay open ([boundary](Model_Providers_Memory_And_Knowledge.md#delivered-bounded-exact-native-handoff-review---2026-10-10)).

## Delivered Immutable Selected-Session Receipt Details - 2026-10-09

**Open immutable receipt details** reuses the bounded native-text-v1 viewer
for an exact persisted host history event from the selected session's bounded
history page. There is no authoritative persisted artifact-body source; this
surface truthfully displays the existing complete typed receipt as inert plain
text, not reconstructed model output, file/skill content or an artifact body.
The Application resolver freshly reads the exact session/event under unchanged
private ownership admission; missing/foreign/corrupt/cancelled/over-budget or
changed-admission results are explicit failures. Availability, baseline/gap,
generation, source/provenance/audit metadata are not elevated into authority.

Event ID/sequence supplies the immutable reference. Native chrome includes its
retained session and source digest. Reopening activates the exact existing
viewer; conflicting content is never substituted. Private copy requires the
existing explicit disclosure confirmation and fresh ownership/privacy gate;
native search/source/close reuse the same passive services. The source remains
bounded to the existing complete 64 KiB history-result limit.

Reads do not disable focused history controls or change selected work/pending
questions, activity, priority, lifecycle, approval, execution or voice targets.
An explicit details open may activate its owned viewer, never a work session.
Native logical disposition retires owned viewers before its transaction;
automatic retention revokes them before inventoried deletion. Privacy closure
clears content/selection/search and stale copy targets. A later exact read
returns only actually retained redacted receipts after logical disposition.
Inventoried retention purges old event IDs (explicit unavailable), retaining
only a content-free redacted gap/tombstone. Restart performs no replay.

The delivered lexical file citation surface, volatile file/clipboard previews,
skill review, queue/status and diagnostic evidence are reused separately, not
duplicated or persisted here. Artifact bodies, general finalized-response/
script/diff routing, conversation composer, model history reasoning,
Ask Evidence, broad export and installed accessibility/DPI acceptance remain
gated. See [the roadmap/evidence assessment](Archive/Implementation_Roadmap_2026-10-11.md#r14-immutable-selected-session-receipt-details---2026-10-09).

## Delivered Bounded Passive Session History - 2026-10-09

The [coordinated work increment](UI_Workspace_And_Windows.md#delivered-authoritative-sessions-work-surface---2026-10-09)
places authoritative work and exactly bound pending-question metadata beside
this separate history reader. Reading history/evidence never replaces those
cards or changes their reply target. Stable work IDs/revisions, FIFO order,
observed deadlines/capacity and explicit eligibility/gap states come from a
single bounded authority snapshot, not logs or rendered detail text. Separate
immutable/volatile viewers remain uncomposed as queue content.

The native Sessions window now offers **Read exact history** and **Next history
snapshot page**, with an explicit immutable-session-ID field and accessible
button/field names. The same Application service provides exact typed/activated
`session history` and `session get` routes. A session name, selected window,
diagnostic record, trace ID or caption never resolves a history subject.
This inert native display has no reply, approval, attachment, playback, model,
export or replay action. Browsing changes neither focus/voice targets nor
meaningful activity, lifecycle or current approval/question state.

The single [typed history contract](Interaction_And_Sessions.md#delivered-bounded-ordered-interaction-history---2026-10-09)
owns host-committed question/final-answer, decision metadata and task-state
receipt projections, stable exact citations and session-local sequence.
The default 25/max 50-record, complete 64 KiB result preserves one exact
generation/sequence snapshot across pages and restart; later appends are excluded.
Changed lifecycle, unknown IDs/cross-session cursors, missing/corrupt storage
and privacy loss fail closed. Oversized content is explicitly unavailable;
metadata-only, baseline/gap and disposition-redacted records are not inferred
responses. Done sessions remain readable; Removed sessions allow only exact
redacted-citation inspection, not live-list membership or resume.

Bootstrap messages/response bodies were not admitted to this durable store and
remain unavailable. Shared-profile skill content and local file/clipboard
previews remain volatile inspections. No history content enters diagnostics,
activity tags or model context; only fresh admitted actual playback can create
captions. This is partial R12/R14 delivery, not a full conversation composer,
model history reasoning or Ask Evidence. The separately delivered fixed
queue/native work surface is not a general scheduler. Real installed
visual/screen-reader/DPI acceptance remains open.

Passive exact-session history search now uses the existing receipt list and detail action. The [search workflow](Interaction_And_Sessions.md#delivered-passive-exact-session-lexical-history-search---2026-10-09) consumes only delivered committed fields and preserves generation/query-bound pagination, exact provenance, gaps and complete byte bounds. Native selection still freshly resolves the immutable event through the existing detail service. Search text/results are volatile, cleared on query/subject/privacy retirement, and never become reply, model, replay or execution authority ([native state](../src/Kora/SessionsViewModel.Search.cs)).

## Delivered Exact Host-Record Review - 2026-10-07

### Delivered R07 Immutable Plain-Text Clipboard Preview

The explicit clipboard route opens a separate native inert-text window, not a
Markdown/rich renderer or a host authorization card. It shows the exact
snapshot, host source/snapshot IDs, `CF_UNICODETEXT` format, read version/time
and strict UTF-8 byte count. No copy/cut/paste/export, links, interpretation
or automatic refresh occurs. **Reuse this exact snapshot ID** selects only the
same immutable item; **Revoke and clear** and window close release it.
Host privacy/ownership/call-generation loss and cancellation retire content and
late callbacks. Preview is not a context egress grant or inference result.
See [the R07 security boundary](Security_Data_Flows.md#delivered-r07-local-clipboard-preview---2026-10-07);
full clipboard answering and real native acceptance remain unavailable/open.

### Delivered Bounded Native Evidence Inspection

#### Contextual automatic-listening diagnostics

The **Listen for "Kora"** error's inline **Open diagnostics** link opens the
exact current issue directly, at the same text size and line height as the
setting's body. Its cog's **View diagnostic records** remains a secondary route.
These and a current failure response's **Open diagnostics** are explicit native reads in the
existing workbench, not external links or setup retries. The host retains only
volatile filter identities for the original setup request and, if actually
observed, its distinct profile-selection request. These identities are not
viewer authority and never become retained command-reply links.

For a failed profile choice with an observed request, the first page reads its
exact session/request/trace from **Audit**, constrained to
`configuration.speech-input-profile`. It is labelled a **typed diagnostic audit
projection**, not a committed interaction receipt. **View setup records**
separately reads the original session/request/trace from **Log**, including
preparation and failure observations. **View listening-choice details** returns
to the other scope. A failure before an observed profile request has only its
setup scope. No graph discovery, cross-session related-record fallback or
combined result page is introduced.

New pre-persistence profile-selection failures identify only the directly
observed boundary and, when established by a returned predicate, its fixed
rejection code. The source-generated diagnostic records typed boundary/rejection
and exception type, never rendered exception text, names, devices or preference
values. The corresponding child terminal audit reason distinguishes a proved
changed name, profile availability, configuration revision, runtime generation,
policy admission or saved preference. Unknown review, admission or retirement
failures stay explicitly unconfirmed. These codes neither change a gate nor
establish why a lower-level runtime failed; older generic records are not
reclassified or treated as complete explanations.

Every read uses fresh uninvoked native LocalUi viewer authority. Each scope has
its own existing 50-record/64-KiB page, immutable snapshot and signed Next;
switching scopes starts a fresh read, never another scope's continuation.
Manual filter/source changes, private/native/ownership loss and original issue
revision changes retire results, selection, Find and cursors and suppress late
publication while the physical read joins. Missing, partial or unavailable
records do not broaden the query or establish success. A failed native opening
preserves the original issue for one explicit recovery link, not the later
opening failure or an endless retry loop. Opening records grants no capture,
setting change, model use, clipboard, export, upload or report submission.

This contextual operation does not change the separate **prepare evidence
trace** command below: that remains no-read and preserves other AND filters.

#### Exact request outcomes and causal diagnostics

An explicitly read conversation also offers **Show audit record** for one actual retained message.
The [native operation](../src/Kora/SessionsViewModel.RequestEvidence.cs) freshly resolves that exact retained source, reads only its session/request/task's committed AuthorityAudit evidence and revalidates the original before publication in the existing integrated Details pane.
Audit lookup snapshots stay in Details and its exact-result tabs/chooser, never as conversation messages or result links in the chat timeline. Repeated reads do not add chat entries or change original message numbers.
Separate signed **Next request-audit snapshot page** controls preserve the exact query and snapshot; missing or incomplete terminal evidence is not current work state, success or effect proof.

This is the original-message-to-audit interaction, not another renderer, a diagnostic-to-authority promotion or command preparation.
[Source/page validation](../src/Kora/SessionsViewModel.Details.cs) preserves the retained message, private control, native presenter, selected session and audit-record identity across awaited reads and passive revalidation; retired controls cannot read a replacement.
No replay, model/provider, clipboard/export, grant, activity renewal or retention write is added. These exact-message controls remain native; the separate committed-audit prompt below has its own original-channel admission.
Only the admitted synchronous opening may transfer the native presentation fence from compact chat to the same window's expanded Details layout. Source, session and private-access checks remain live throughout; later hide, close or privacy loss retires the displayed result.
[Deterministic native regressions](../tests/Kora.Windows.IntegrationTests/AdaptiveInteractionTests.RequestEvidence.cs) are Implementation evidence, not provider, installed accessibility or E/Q qualification.

#### Original-channel audit history in the shared workbench

**show me the audit history** completes an explicitly application-wide bounded **AuthorityAudit** read in Activity history. **show session audit** reads only the currently selected session. Original native/typed and activated-voice requests share the [admission rule](../src/Kora.Core/Diagnostics/EvidenceReadAdmission.cs); voice is not relabelled LocalUi. **show recent diagnostics** requires a selected conversation on both channels. Activated voice uses the same session readback and audit as **show session logs**, never an unscoped diagnostic read.

The [durable query](../src/Kora.Application/Diagnostics/DurableEvidenceQuery.cs) and [committed reader](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Inspection.cs) retain source, live-context, ownership, bounds and readback validation. Invocation-scoped/model/system contexts fail closed. Native **Next** remains an explicit new read of the signed original query/snapshot, not a refresh or execution grant.

The [prompt regressions](../tests/Kora.Windows.IntegrationTests/AdaptiveInteractionTests.PromptNavigation.cs) cover original channels and late input/view/privacy withdrawal while physically joining cancellation-ignoring reads. This adds no automatic speech, model disclosure, clipboard/export, audit write or approval operation.

In the explicit Evidence window, select a typed **Audit** or **AuthorityAudit**
record and choose **This request**. The existing bounded reader freshly
resolves its original session, host request and typed audit correlation within
the same source, independently of the search filters. **More records** preserves
that exact query and signed snapshot. This is one audit-reference connection,
not the full history of an action; other requests can have different correlations.
Each receipt distinguishes requested,
recorded terminal failure/denial/cancellation/unknown/success, incomplete pages,
and missing/unavailable evidence. Requested-only evidence means pending **or**
missing terminal evidence, never proof of running work or success. Select each
event for its exact typed outcome, reason and retained/expired-but-present state.
Committed interaction audit remains explicitly distinct from the typed
diagnostic audit projection; file copies and lookalike flags cannot enter this
navigation.

**View application logs** explicitly leaves the audit source for the
existing SQLite diagnostic projection, using only the selected record's retained
trace/span and original host session. **View events for this operation**
performs a fresh bounded read scoped to that session and source; there is no
generic link action, recursive graph expansion or inferred parent. Foreign or missing links remain
unavailable, and expired-but-present segments are labelled. Recorded trace
correlation is diagnostic data, never audit/effect authority. Uncorrelated legacy
diagnostics cannot select a request. Filter changes, privacy/ownership loss,
closure and cancellation retire selection, summary and held reads.

This is host-owned read-only presentation of the existing typed reader/schema,
not a new audit sink, write policy, grant, retry/execution action, normal
technical-query route or retention domain. It does not reconstruct omitted
content, renew grants/session activity or change any due timestamp. The
[request navigation regressions](../tests/Kora.Windows.IntegrationTests/EvidenceRequestNavigationTests.cs)
exercise real retained outcomes and causal navigation with unchanged database
bytes and deterministic retirement. Native installed/accessibility qualification
remains separate.

#### Exact native Evidence trace preparation

Original typed/current-name ACTIVATED `prepare evidence trace <trace-id>` uses a
[dedicated parser](../src/Kora.Core/Commands/EvidenceTraceCommand.cs), the
authoritative `TraceSnapshot.IsValidW3CId(value, 32)` validator and an
[Application-only handoff](../src/Kora.Application/ViewModels/MainViewModel.EvidenceTrace.cs).
The original value is exactly 32 nonzero lowercase ASCII hex characters, never
trimmed, repaired, case-folded or inferred from GUIDs, spans, headers or links.
The reserved malformed family is handled before question/model routing.
`evidence trace help` is constant syntax, never current trace/source metadata.

The [existing singleton controller](../src/Kora/EvidenceWindowController.cs)
queues a native-only open/focus and
[exact filter preparation](../src/Kora/EvidenceView.axaml.cs), requiring focus
on the ordinary search box, visible scope confirmation and exact internal
value readback before success. Original input, assistant
name, host/privacy, ownership binding/revision, call policy, activated voice
generation, native controller/window, selected source and all filter/control
revisions remain fenced through dispatcher opening and preparation. Unbound,
disposed, denied, changed or unconfirmed presentation is explicitly unavailable,
not a latest/unfiltered or alternative-source fallback.

Only `TraceFilter` changes; **all other filters and the selected source remain
unchanged and AND-composed**. A new trace preparation retains the SQLite-only
`All` scope, explicitly labelled as diagnostics and audit copies, not committed
audit. Clearing that scope returns to Logs without a read. The
[same no-read filter invalidation](../src/Kora/EvidenceViewModel.Filters.cs)
retires rows, selection/details, Find, actions, cursors and pending pages, even
when preparing the same trace value. Late pages and old segment opens cannot
restore retired content. Separate explicit Search / refresh and Next alone use
the existing bounded retained reader under host-resolved admission; signed
continuations, full-record validation before exclusion, budgets, privacy and
cancellation are unchanged.

No read/probe/count/scan, retention/cleanup/export, source capture, session
selection, permission/approval response, audit promotion, model/provider/network,
clipboard/persistence or meaningful activity renewal is introduced. Trace
correlation remains untrusted diagnostic data, not Kora session/task/user
identity, ownership or authority. It never selects AuthorityAudit or supplies
an Activity parent, baggage, host session or current context. Existing admitted
content-free host correlation remains separate from the trace-filter value.

The consumed **I - Implementation** subset is the existing native Evidence
singleton, exact trace validator, filter retirement and bounded retained reader.
[Deterministic preparation tests](../tests/Kora.Windows.IntegrationTests/EvidenceTracePreparationTests.cs)
cover no-read native acknowledgment, preserved filters/source and retired/late
state. Portable parser/Application tests, maintained Release/analyzers and raw
100% portable line **and** branch coverage remain required for readiness.
Unrelated E/Q, providers, hardware, installed accessibility and retired
experiments are not implementation prerequisites or newly qualified here.

Audit and Logs show self-contained event statements, category, typed
application/session context, result/severity and local time, not a whole-page
raw viewer. A persistent theme-aware result edge is separate from focus and
selection; requests and unknown outcomes never imply success.
Dedicated Find controls, shortcuts and voice bindings are retired here; normal
search filters and other admitted viewers' Find routes are unchanged. Removing
these controls does not remove private clipboard protection or presentation
admission. Technical-reference expansions are removed. A native row context
menu supports right-click, Shift+F10 and the context-menu key on the exact
invoked row, including a nonselected row. Existing exact matching-request and
related navigation remain secondary actions.
Rows are flat peers with constant selection/focus geometry. Generic
**Linked record** affordances are removed because a reference alone explains
neither destination usefulness nor parentage. **View events for this operation**
uses the existing exact session/operation scope across retained dates without
the preceding search filters, not a child-row expansion. Another loaded exact
source/session/trace/different-ID record is still required. Already-open scopes
and complete unrestricted identical sets suppress redundant navigation;
filtered, partial or paged results do not imply completeness. Back preserves
the original frozen page without a new read.
**Copy details...** reviews only that admitted record and requires a separate
native confirmation explaining clipboard replacement and other-app/history/sync
exposure. A labelled Unicode plain-text list includes the statement,
category/result/local time/source and safe typed identifiers/revisions.
Raw templates, arbitrary properties/scopes and private payloads are excluded.
The host revalidates the exact record/page/filter, current privacy/access
revision and native presentation immediately before the existing protected
atomic transfer. Retirement clears review text and consent; stale confirmation
cannot copy or retarget another row. Success follows platform completion;
failure or uncertain access change is explicit, never automatically retried.
Generic selection/shortcut/page-copy routes remain blocked.
[Presentation regressions](../tests/Kora.Windows.IntegrationTests/EvidencePresentationTests.cs)
cover the retired controls and retained ordinary search/privacy behavior.
General Ask Evidence, source search beyond existing filters, page copy/export and
new audit authority remain unavailable.

The confirmed device-local [reader text scale](#bounded-native-reader-text-scale)
also applies to admitted selected-record details. New windows and live confirmed changes
use each control's original font size/line height, not cumulative scaling.
Filters, result navigation, provenance labels, status/errors and controls
follow the desktop scale independently of record admission. Accessible names
and window dimensions are not scaled. Replacement, source/private closure,
failure/cancellation and close retire scaled content state, including
late callbacks. Unavailable preference evidence explicitly retires the reader,
never silently substitutes 100. Serialization bytes, content-owned line breaks,
record selection, continuations and evidence reads are unchanged.
This adds no content, copy/export, persistence or activity authority and makes
no installed accessibility claim.

#### Activity history

**Activity history** is the host's private, read-only inspector. Opening it
doesn't issue a query. **Audit** searches `AuthorityAudit`;
**Logs** searches `Log` at any level by default. **Minimum level** includes the
selected severity and every higher severity, before page limits are applied.
The two tab descriptions remain visible together. Switching tabs or activating
the X inside the search box clears text, time, outcome/level and prepared scope
without reading. The X restores focus to the search box.
Only host-supplied links on the originating row navigate to other records.
Link activation verifies the exact live page, record and private scope before
selection and read; displayed text cannot supply a navigation destination.
Linked reads hide the search controls and identify the source event and relationship.
**Back to results** restores one admitted page, its cursor, selection and focus,
not a history stack, review or new read. Edits, privacy loss and closure discard it;
changed access or selected-session admission blocks return.
Rows and original-message audit details use the same local-time, source and
recorded-outcome presentation. They don't infer completion from a request,
an approval or a diagnostic. Exact references remain on demand rather than
exposing a whole serialized page. Presets resolve once at Search; Next
keeps those UTC bounds and the original signed snapshot in saved order.

Linked views use **Related activity**, **Application logs** or **This request**
with the starting action as short context. Related rows lead with the actual
outcome/stage and local time, not a clipped trailing column. Matching action
names are not repeated on every row; differing action IDs retain their labels.
The exact **Starting record** marker is separate from selection. No receipts
are merged by names, time, trace or shared context. Partial pages, known gaps,
unavailable sources and content limits retain explicit disclosures.

Selected Audit details are one event-specific summary with useful recorded
reason, decision or consequence only; missing reasons have no placeholder.
Approval receipts do not become execution-completion claims. Supporting
metadata and every typed changed-item reference remain on demand.
Describe the operation that the receipt covers: accepting a message, preparing
an attempt, saving a reply and accepting cancellation are different events.
For a refusal, name what was blocked rather than saying that the safety check
itself was denied. A diagnostic can explain a known reason or a next step
only from facts belonging to that event. Keep unknown action codes, logger
names, clock ticks and unrecognized field values out of ordinary captions.
Counts and timings describe the recorded step, not the complete request.
Logs distinguish messages, operation outcomes and audit copies, without
inferring impact/cause or safe recovery from arbitrary diagnostic properties.
Finished spans describe a step, not success of the user action. **Application logs**
keeps the clicked **Selected audit** summary, recorded decision and supported
reason separate from both the original Back page and the diagnostic results.
A committed audit is not a row in **All**. Identify its recording step only
when the host, audit correlation, approval and exact trace/span match the
committed provenance. A diagnostic audit copy requires the matching typed
logger event and exact trace instead. Neither `policy.evaluate` nor timing
establishes a policy decision. Keep the returned rows in order with their
own counts, selection and copy actions; never insert a receipt or look it up
again to fill a gap.
Known diagnostics can use bounded event-specific wording when properties are
withheld; a shared event ID alone is not identity. Session evidence uses the
same statements and local timestamps, not a serialized page as its summary.
Existing admitted **Review problem report** remains available when supported.

**AuthorityAudit** is a separate opt-in source for the real schema-v3
interaction store's committed typed `security_audit_events`. It is not the
SQLite diagnostic **Audit** projection or a daily audit mirror. **All** remains
SQLite evidence-source-only and **CombinedLog** remains ordinary diagnostics
only. No sources are merged, deduplicated or promoted by text, trace IDs or a
`SecurityAudit` property. Source-qualified `kora-evidence:authorityaudit:...`
citations identify the committed audit correlation ID within that source.

The existing native inspector and complete 50-record/64-KiB page serializer
show the original typed event/outcome/request/session/task/approval metadata,
schema/table/sequence/commit digest, recorded trace/span IDs, intent revision,
session generation, question/grant revision and typed change references/digests.
These references are not historical payload reconstruction or a file graph.
Only events actually committed by this interaction store are included:
configuration/effect audits using other stores or the typed logging path are
not imported or promoted, and the task ledger is not a fabricated audit stream.
Only trace/span IDs were committed by this schema; diagnostic span metadata,
parentage and links are not invented. Trace inspection remains in this source.
If a single change-reference payload exceeds the complete page byte budget,
`ContentOmitted` explicitly suppresses its change list while retaining the
commit/source/outcome/revision metadata; no truncated trusted list is claimed.

Reads use the initialized current store's shared lease and read-only connection,
never its writing/migration API or the retired task ledger. Sequence ordering
provides deterministic ties even when commit times are equal or go backwards.
Each request scans at most 4,096 audit rows under existing five-second storage
admission/query limits. The signed query/session-bound 15-minute continuation
retains the original sequence/digest ceiling and native file/host-lifetime
identity; appends do not expand it. Missing/inconsistent rows, obsolete schema,
replacement, corruption, expired cursors and denied access are explicit errors,
not an empty success or silent restart. Audit reads never prune or write.
This is passive observation, not task/answer/grant admission, session activity
or proof that an effect occurred. Local hash consistency is not forensic tamper
resistance or an externally anchored checkpoint; files remain unencrypted and
user-modifiable. Native installed/accessibility acceptance remains open.

The tray's **Help > Diagnostics** entry opens **Audit**. **Logs** is a separate
destination. **Refresh** starts a bounded snapshot; **More records** continues
only that snapshot. Related-record actions pass exact typed identifiers, never
paths or SQL. Trace preparation does not itself read a page.

#### Internal evidence predicates

These are bounded reader contracts, not fields offered in
Activity history. `EvidenceQuery.SpanId` is optional and exact.
Only empty input means Any. Nonempty input must
pass the existing portable W3C validator: exactly 16 lowercase hexadecimal
characters, not all zero. No trimming, case folding, prefix/partial matching,
repair or reinterpretation occurs. Span ID composes with every existing
source/text/identity/time/typed filter using AND; it is correlation only,
never identity, permission or audit authority. Link records retain the existing
source-or-target pair semantics: when both W3C IDs are specified, both must
match the same end, not separate ends.
Zero matches disclose only absence within the admitted filtered snapshot.
The ordinary browser does not expose manual trace or span fields. No filter-value logging,
persistence, export, clipboard, model/tool/speech route, schema/index/cache,
trace navigation, activity renewal or generated content is added. Complete
bounded record validation, private/source/authority fences, authenticated
snapshots/continuations and explicit content omission remain unchanged.

The query contract retains exact request, invocation, approval
and audit-correlation GUIDs, inclusive **From / Until** timestamps, diagnostic
severity and typed security-audit outcome. Blank fields are unset; GUIDs must
be nonempty hyphenated values without surrounding whitespace. ISO timestamps
require `Z` or an explicit offset and normalize to UTC; both edges include the
boundary instant. SQLite and AuthorityAudit compare commit time; DailyLog
compares observation time, and CombinedLog preserves those independent time
semantics. Correlation on an ordinary diagnostic is not a committed audit.
Minimum severity requires All, Log, Audit, DailyLog or CombinedLog; exact audit outcome
requires All, Audit or AuthorityAudit. Unsupported choices fail visibly, not
as empty success. **Clear filters** unsets the optional fields/choices
without reading. Malformed values, invalid ranges and undefined enum values
never fall back to an unfiltered read.

Optional **Retained due UTC from / until** fields filter `EvidenceRecord.DueUtc`
independently of committed/observed-time bounds; all predicates compose with AND
in the [authoritative metadata query](../src/Kora.Core/Diagnostics/EvidenceQuery.cs).
Edges are inclusive. Only empty means Any; the shared
[OptionalCanonicalUtc parser](../src/Kora.Core/Storage/OptionalCanonicalUtc.cs)
requires exact `yyyy-MM-ddTHH:mm:ss.fffffff+00:00`. Whitespace, nonzero offsets,
`Z`, noncanonical fractions, overflow and reversed ranges fail, never normalize.
Missing DueUtc is UNKNOWN and never matches a constrained due range; DailyLog
has no retained due deadline, including its independent part of CombinedLog.

Due is retained deadline metadata, not proof of physical deletion, current
expiry, policy, authority or retention permission. Complete source, record and
provenance validation precedes exclusion; scan/page-byte/time limits and private,
source, cancellation and snapshot fences remain unchanged. Both bounds bind the
versioned complete semantic digest and authenticated continuation
([admission](../src/Kora.Application/Diagnostics/DurableEvidenceQuery.cs)).
The [internal predicates](../src/Kora/EvidenceViewModel.Filters.cs) use existing no-read
edit/Clear/Escape retirement of rows, selection/detail, cursor and stale callbacks
([headless tests](../tests/Kora.Windows.IntegrationTests/EvidenceViewModelTests.cs)).
No body/path read, schema, retention write/prune/expiry/lifecycle or log capture
change is added; this is bounded I delivery, not E/Q or provider enablement.

The query also supports exact **Parent Span ID**, **Host operation outcome**
and **Content availability**. Only an empty parent span field means Any;
nonempty input uses the same portable W3C validator as Trace/Span IDs (16
lowercase hexadecimal characters, not all zero), without repair or case folding.
Parent matching uses only the record's retained `Trace.ParentSpanId`, not linked
targets or invented authority provenance. Outcome supports
**Any** plus every defined `HostOperationOutcome`, matching `EvidenceRecord.Outcome`
exactly; null outcomes match only Any, never an audit or interaction outcome.
Content availability is an explicit Any/Present/Omitted discriminator:
Present means `ContentOmitted == false`, Omitted means `true`. It does not infer
body existence from text, retention or source, restore content, or prove integrity.
These predicates AND with every existing filter, including Trace and Span IDs,
after full bounded envelope/provenance validation. Missing metadata cannot match
an exact predicate. A Present record exceeding the complete page byte budget
fails explicitly rather than silently changing to Omitted; Any retains existing
budget omission behavior. Empty results are only absence in this bounded snapshot.
All three predicates bind the authenticated query digest/continuation and retain
source, private, retention and snapshot fences. Editing reads nothing and cancels
and retires page, selection, continuation and late callbacks; Clear filters and
close reset all three to Any. They are volatile correlation/presentation metadata,
never identity, authority or evidence-integrity claims. No new navigation, body
restoration, export/clipboard, persistence, filter logging/tags/audit payload,
schema/index/cache, model/tool/speech route or activity renewal is added.

**Observed trace parent** supports **Any / Root / Child**.
Root (`ObservedRoot`) requires a valid retained trace with null `ParentSpanId`;
Child (`ObservedChild`) requires a valid retained nonnull parent ID. A null trace
is unknown and matches neither constrained choice. Full `TraceSnapshot`
validation precedes exclusion in the [shared metadata predicate](../src/Kora.Core/Diagnostics/EvidenceQuery.cs).
The choice AND-composes with exact parent ID and every existing filter; Root
plus an exact parent ID therefore returns no matches, not a repaired query.
It binds the versioned complete semantic query digest and authenticated
continuation in [query admission](../src/Kora.Application/Diagnostics/DurableEvidenceQuery.cs).
Existing scan/result/byte limits, source/privacy/cancellation/retention fences
remain unchanged. Filter edits, Clear filters and Escape read nothing and
retire rows, selection/detail, cursor and stale callbacks
([native filters](../src/Kora/EvidenceViewModel.Filters.cs), [headless tests](../tests/Kora.Windows.IntegrationTests/EvidenceTracePreparationTests.cs)).
These are observed diagnostic correlation only, not complete traces, causality,
current session, identity, authority, approval or ownership. No schema, trace
tags/baggage, read authority, device/provider/model or runtime qualification is added.

Advanced trace metadata filters add exact **Trace source**, **Activity operation
name**, **ActivityKind**, and **Trace flags**, plus **Trace source version**
with explicit **Any / Absent / Present / Exact** semantics. Empty source/name
means Any. Exact text is ordinal case-sensitive, at most 128 UTF-16 characters,
valid Unicode without surrounding whitespace or control characters; nothing is
trimmed, repaired, case-folded or partially matched. Version Exact requires
nonempty valid text; the other three choices require empty version text.
Absent means a retained trace whose source version is null, Present means a
retained non-null valid version, and Any imposes no version predicate. A null
trace is unknown, not an absent source version, and never matches any set trace
predicate. Kind and flags support Any plus every defined
value; flags are exact None or Recorded, not a bit-inclusion test.
Complete `TraceSnapshot` validation (W3C IDs, optional parent, admitted source,
optional version, operation name, defined kind and flags) precedes exclusion,
even for nonmatching records. The existing four-source capture allowlist stays
unchanged; unknown source predicates are valid searches but cannot invent data.
These predicates AND with every existing filter on every source, bind the
signed query fingerprint and continuation, and reset to Any with Clear filters
or close. AuthorityAudit has only its committed trace/span provenance, not a
fabricated `TraceSnapshot`; it cannot match these new predicates.
Trace metadata is untrusted diagnostic correlation only: it cannot select a
session or establish identity, intent, permission, approval or authority.
No baggage, tags, user content, paths, credentials or omitted content is exposed,
searched or recovered by these predicates. No filter logging/persistence,
schema/index/cache, navigation, model/provider/device/network or experiment path
is added. Portable and headless/real-reader deterministic checks cover this I
subset; installed accessibility and E/Q qualification remain separate.

Every filter edit clears previous content, selection and cursor,
and cancels an in-flight read; late content cannot restore the retired query.
Search explicitly creates a fresh snapshot; Next uses the same immutable typed
query and signed continuation. Trace/segment reads retain their existing
source-specific navigation semantics rather than inheriting unrelated advanced
search restrictions. The [native filter/parser](../src/Kora/EvidenceViewModel.Filters.cs),
[query validation](../src/Kora.Application/Diagnostics/DurableEvidenceQuery.cs)
and [native/real-reader tests](../tests/Kora.Windows.IntegrationTests/EvidenceAdvancedFilterTests.cs)
are the maintained evidence for this deterministic filtering slice, not
installed/native accessibility, model reasoning or release qualification.

The internal parser also consumes `EvidenceQuery.EventId`, `Category` and `ActionId`. Empty text alone unsets these fields; whitespace-only/surrounding whitespace, controls, malformed Unicode, over-limit text and noncanonical/overflow integers fail.
Event ID uses canonical invariant signed Int32 decimal with zero/negative/boundary values; Category/ActionId retain 256/128-character limits and exact ordinal text, without domain action-name constraints
([query contract](../src/Kora.Core/Diagnostics/EvidenceQuery.cs), [parser](../src/Kora/EvidenceViewModel.Filters.cs), [admission](../src/Kora.Application/Diagnostics/DurableEvidenceQuery.cs)).

Optional exact **Event name** (128 characters) and **Exception type** (256)
match only retained diagnostic metadata with ordinal case-sensitive comparison.
Empty fields mean Any; nonempty values require bounded plain valid Unicode
without surrounding whitespace or control characters. No trimming, case folding,
substring matching, exception messages, stack traces, sensitive properties or
omitted content are introduced. These are not activity names or authority fields.
Optional **Audit sequence from/until** are inclusive positive Int64 bounds,
canonical invariant decimal in the internal parser, ordered when both are set.
Either edge may be unset; null sequence never matches a set edge. Sequence is
committed ordering metadata only, not authority, completeness, freshness, replay
position or permission. Existing source support is unchanged: missing metadata
does not match, including sequence on ordinary/daily logs and names on activity
or authority records.

All four predicates use the authoritative retained-metadata matcher, AND-compose
with every existing search filter, and bind the serialized authenticated query
fingerprint. Full record validation precedes exclusion. Existing scan/page budgets,
explicit Present over-budget failure, privacy/cancellation and stale-result fences
remain unchanged. Edits retire results, selection and continuation without reads;
Clear filters and close reset to empty/Any.
Navigation does not inherit
search-only predicates. No schema/index, filter persistence/logging, export,
content restoration, provider or execution path is added. Deterministic portable,
real-reader and headless-control checks are I evidence; installed accessibility
and E/Q qualification remain separate.

Category projects diagnostic category on Log/Audit/DailyLog, activity source on Span/Link, and typed audit-category name on AuthorityAudit. Event ID supports All/Log/Audit/DailyLog/CombinedLog; ActionId supports All/Audit/AuthorityAudit.
All remains SQLite-only; CombinedLog rejects ActionId because DailyLog cannot match it. Category rejects unavailable Session/Conversation; a citation under All narrows support to that source. Unsupported combinations fail before reading via existing native recovery
([SQLite](../src/Kora.Windows/Storage/WindowsSqliteEvidenceReader.cs), [Daily](../src/Kora.Windows/Storage/WindowsDailyEvidenceReader.cs), [Combined](../src/Kora.Windows/Storage/WindowsEvidenceReader.cs),
[AuthorityAudit](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Inspection.cs), [source-admission tests](../tests/Kora.Application.UnitTests/Diagnostics/DurableEvidenceQueryTests.cs)).

The complete compact serialized page, including correlation, typed values,
stable citations and disclosure, is limited to 50 records / 64 KiB UTF-8.
Over-budget individual content is explicitly marked `ContentOmitted`, not
silently shortened. Missing records/trace segments, expired-but-present
records, unavailable sources and storage/access/validation errors are visible.
Due dates do not prove physical removal; absent segments may never have been
recorded. The query is a diagnostic projection, not the atomic interaction
audit or proof of authorization/effect. This evidence source is not session/conversation history; the separately
admitted bounded history source above is never synthesized from diagnostics.

The source selector also admits **DailyLog**, independently of SQLite.
**All** remains SQLite-only; daily mirrors do not alter its counts. Daily
records use independent file/offset/digest citations, retain their original
envelope evidence ID and typed observation/correlation fields, and have no
database commit/due time (`RetentionUnknown`). **Read selected trace** stays
within DailyLog; span/parent/link records are unavailable there. Audit mirrors
are unsupported, not promoted to database audit records. The serialized
`DailyReport` labels the snapshot, scanned files/bytes/lines, unsupported copies,
audit mirrors and ingestion gaps; skipped copies produce `Partial`.

Daily reads admit at most 32 files / 8 MiB of earliest complete-line prefix /
4,096 physical lines / 256 KiB per line (excluding LF) and five seconds per
request. The existing 50-record/64-KiB output limit still applies. Next page
uses one of eight bounded 15-minute host-held manifests; eviction requires a
fresh search. Active appends/new daily files do not expand it. Source changes,
replacement, pruning/rotation, corruption, incomplete final lines, expired
snapshots, timeout and access failure are visible. `ScanLimitReached` is not a
complete-file claim and does not imply paging beyond the admitted prefix.
No combined cross-source ranking, file audit/graph or export is delivered by
this slice; native installed/accessibility acceptance remains open.

Controls have native accessible labels and keyboard navigation. Result text
is inert and non-selectable. Copy/cut clipboard paths and context menus are
blocked; there are no export, execution or source-deletion
controls. Ownership/privacy is checked before and after the read; privacy
closure cancels the viewer and clears its page/filter state. Reading does not
refresh retention, consume grants, change runtime admission or resume work.
Automated real-store/view-model/XAML tests are not native visual, screen-reader,
DPI, contrast, installed or power-loss acceptance; those trials remain open.

### Reviewed local diagnostic-page answers

The native Logs question panel and its answer review/confirmation routes are
retired. Activity history supports [direct record inspection](../docs/evidence-answers.md).
Former answer voice phrases remain reserved refusals, not free-form Chat input.
Ordinary exact-session log search/paging and request-audit reads retain their
original authority and content-free speech. No new model, conversation, remote,
copy/export or retention authority is introduced.

The [bounded question window](UI_Workspace_And_Windows.md#delivered-bounded-question-window)
has an explicit **Review exact record** route through the audited
[review service](../src/Kora.Application/Interaction/HostQuestionReviewService.cs).
It resolves the original exact question key against live committed
intent/session/generation/policy/proposal, then displays that immutable
question/proposal snapshot as passive plain text. All actual host binding
digests and identities are shown, not a generated operation summary. No
operation/script bytes are invented: the current contracts do not supply
them, and the window states that limitation.

The record retains its original request origin; UI confirmation cannot
launder protected voice-origin requests. Approval requires the complete
current record to have been displayed and uses the authorization service.
Neither review nor a native checkbox supplies missing source, containment,
deployment or mandatory gate authority. Draft/revision changes invalidate
the reviewed target, and conflicts disable rather than retarget the card.
This is exact **record** review, not complete skill/script/diff review or a
general grant-management/effect-dispatch experience. The only new production
entry is the harmless durable local-version question, with no proposal/grant.
No retained artifact identity or finalized-response authority is fabricated
for a pending operation.

Related: [Interaction and Sessions](Interaction_And_Sessions.md), [Ambient UI](Ambient_UI.md), [User Configuration](User_Configuration.md), [Security](Security_Data_Flows.md), [Extensibility](Extensibility.md).

## Delivered Native Profile - 2026-10-06

Retained ASSISTANT entries expose **Context submitted for this answer** as a separate exact native metadata source, with immutable host provenance rather than model-produced citations. It reuses private Details admission, bounded inert rendering, exact-answer return and no-copy restrictions; it neither opens source bodies nor replaces approval/question controls ([user operation](../docs/responses-and-calls.md#inspect-context-submitted-for-a-retained-answer), [admission](../src/Kora.Core/Presentation/AdmittedDetailContent.cs)).

Documentation displays bundled pages in place. Selecting a guide link does
not open a Details reader or send the page to a conversation.
For a separately admitted native Details snapshot, the following rules apply.
The host assigns an opaque typed item reference, positive revision, SHA-256
digest, title, provenance and sensitivity. Embedded pages explicitly have
**no durable session authority**; their viewer identity is process-local.
Reopening the same reference activates its viewer. A different revision opens
separately, and conflicting source or chrome under the same reference is
rejected instead of replacing what the user was reading.

The [shared native reader](../src/Kora/DetailContentView.axaml) allocates height
proportionally between provenance, actions and the result body. Complete native
chrome remains in its named, keyboard-focusable bounded scroll regions instead of consuming the reading
area at the supported minimum window size. Rendered, Continuous text and Exact
source retain the same admitted text and existing disclosure/closure rules.
Up/Down scroll only the focused native chrome region, rechecking the original
source admission; keys in its child controls keep their existing behavior.
Chrome keyboard input also retires any pending exact-reference reading-position
restore, so a deferred reopen callback cannot overwrite subsequent reader input.
[Headless layout regressions](../tests/Kora.Windows.IntegrationTests/DetailReaderLayoutTests.cs)
require at least 160 device-independent units of body height at 640 by 500
with long provenance and active maximum-length Find at 75%, 100% and 200% reader
scale, and verify complete provenance/action reachability. This is native
implementation evidence, not installed accessibility or renderer enablement.

The owner approved these initial bounds after finding that #44 specified
measured native bounds but numeric limits only for the then-gated Mermaid
renderer. `native-text-v1` has one authoritative
[profile](../src/Kora.Core/Presentation/NativeDetailProfile.cs):

| Resource | Enforced bound / outcome |
|---|---|
| Complete admitted source | 256 KiB UTF-8, strict encoding; over-limit/invalid text is rejected visibly, never truncated |
| Parsed blocks | 512, including nested blocks |
| Parsed nodes | 4,096, including inline/container nodes |
| Nesting | 32 levels, with pre-parse protection as well as tree validation |
| Native content controls | At most 4,096; a structural violation uses labelled exact-source fallback rather than an unbounded visual tree |
| Open viewers | 8; existing-reference activation still works at capacity |
| Search query | 256 characters; over-limit input is rejected, not shortened |

There is no paging/download promise for rejected oversized content. Structural
and unsupported-feature failures retain the complete within-byte-bound source
and identity in a single bounded native source reader. Missing renderer and
render failure are explicit source-fallback outcomes, not empty success.
Supported native Markdown is CommonMark headings, paragraphs, lists, block
quotes, thematic breaks, inline/code-fence text, emphasis projected as plain
semantic text, and links (including reference links) with inert visible
destinations. Headings and code use native text styling; a continuous semantic
reader supports selection/search across blocks. This is not Markdig's
unrestricted advanced-extension set. Tables, strikethrough, task lists,
footnotes, raw HTML, images, unknown extensions and Mermaid show labelled exact
source rather than a partial rich result. No content can load resources or
acquire a renderer; links are inert display text, not arbitrary navigation.
Complete admitted Mermaid fences have a separate explicit native diagram action;
the document's source fallback remains unchanged ([Mermaid](#mermaid)).
Semantic expansion is UTF-8-budgeted while building, including repeated
reference-link destinations, before any control or joined projection is
published.

### Chat Markdown

The plain composer, stored message and provisional answer stay separate from
the read-only [chat projection](../src/Kora/MarkdownDocumentRenderer.cs).
Preview, sent messages and completed answers use the host-selected
`native-chat-v1` Markdig profile. It combines CommonMark text with pipe tables,
task lists, double-tilde strikethrough and automatic web links. This is not a
general HTML or GitHub renderer. Raw HTML and image syntax are inert text;
no destination, task, renderer or resource can be activated by chat content.
Mermaid fences show code alongside the formatted prose. Drawing still requires
the explicit [Details action](#mermaid).

The [chat table](../src/Kora/ChatMarkdownTable.cs) uses wrapping native cells,
header relationships, column alignment, reading text size and horizontal
scrolling, without sorting or editing. It shares the table, structure and
semantic text limits below. A parsed table with ragged or over-limit cells
falls back to the whole source rather than silently dropping data. Code
examples aren't table delimiters. Chat does not enable other profiles in
Details, Help or grant reviews. See the [chat regressions](../tests/Kora.Windows.IntegrationTests/ChatMarkdownTests.cs).

### Embedded Help navigation

Only the [Help reader](../src/Kora/DocumentationView.axaml.cs) turns parsed
[guide links](../CONTRIBUTING.md#guide-links) into inline navigation. Targets are
exact embedded pages, their GitHub-style heading IDs or individual current
Settings rows. The user must activate a link in the visible guide. Settings
navigation checks the host's current row index and uses the existing local
Settings review and privacy checks. It changes only the filter, not preferences
or permissions. No file, process or external URL opens. The original semantic
projection, source fallback, Details, grant reviews and chat do not inherit
Help actions.

Search stays local to the embedded catalogue. Every term must occur in the
page title or content. Typing changes only the list. Activating a result,
including the already selected page, opens its best matching section or the
top for a title-only match. Clearing the filter restores search focus without
moving the reader. An explicit guide anchor takes precedence over search.

### Document-local heading and final-table interaction

Scoped Markdown **Details** preserves the same complete source and semantic
text, while adding native buttons for parsed document-local fragment links.
Pointer, Enter and Space activation brings the exact parsed heading into view
and focuses it. IDs come directly from Markdig AutoIdentifiers with no implicit
reference auto-linking, including duplicate and Unicode headings; percent-encoded
fragments are strictly decoded and matched ordinally. Missing, malformed,
non-local, hidden or retired targets report an explicit unavailable outcome.
External destinations never use document-local activation; exact final sources
may instead offer the [separate source-bound review](#source-bound-final-document-interaction).
The guide/grants facade retains its existing inert text controls; heading
navigation does not enable browser, network, script or file access.

The independently admitted `native-pipe-tables-v2` profile carries immutable
parsed headers/cells into a read-only native table in Details. Arrow keys move
between headers and cells, Home/End across a row, and Ctrl+Home/End to the first
header/last cell. Each cell exposes its current row, original row, column,
complete value and actual header relationship to accessibility. Header buttons
sort ascending then descending **ordinal text**, with original row order as the
stable tie-break in both directions. No number/date/type inference is performed.
**Reset table order** restores original order and the last focused cell; reopening
starts with original order. Sorting changes only the volatile view, not source,
continuous-text selection, literal Find, retention or clipboard authority.

For complete-row inspection in the current sorted order, focus a data cell with
the pointer or arrows, then activate **Inspect focused row** or press Enter/Space.
The [native row inspector](../src/Kora/NativeTableControl.Inspection.cs) focuses
inert, header-labelled readback of every complete cell, including empty cells and
duplicate headers, with both current and original row positions. Sorting/reset
keeps that original row selected and updates its displayed position.
**Return to inspected cell** restores the exact original cell in the current
order. This is volatile, non-live-region native text, not speech, clipboard,
editing, a generated summary or persistence; reopening starts without inspection.
It shares the [table admission and retirement owner](../src/Kora/NativeTableControl.cs)
and does not enable the independently gated table profile.
The [row-inspection regressions](../tests/Kora.Windows.IntegrationTests/NativeTableRowInspectionTests.cs)
exercise native pointer/keyboard entry, stable sorted identity, complete byte-bound
readback, return, clipboard refusal and reentrant private retirement.

The existing table bounds remain 32 total rows, 8 columns, 128 document cells
and 2,048 UTF-8 bytes per semantic cell. Profile availability remains separately
gated and false by default; this implementation does not qualify or enable it.
Document controls bind the exact immutable content and generation, revalidate
read admission around focus, and retire on replacement, closure, privacy loss
or detachment. Old controls cannot navigate another document or restore content.
The [headless interaction regressions](../tests/Kora.Windows.IntegrationTests/NativeDocumentInteractionTests.cs)
exercise actual keyboard/pointer activation, ordering, header relationships and
retirement; they are not installed screen-reader/Enablement/RC qualification.

The [native table automation peers](../src/Kora/NativeTableControl.Accessibility.cs)
expose a Table role for discovery, with exact header-associated text cells and
the existing bounded keyboard route, not spreadsheet grid/edit/value patterns.
Names, child enumeration and accessibility focus revalidate the same immutable
document admission; retained peers cannot read or refocus retired/private content.
Header labels are exposed once through their button, and table readers are not
live regions. [Deterministic regressions](../tests/Kora.Windows.IntegrationTests/NativeTableAccessibilityTests.cs)
cover native discovery, exact names, admission loss and focus-time retirement.
This does not enable the separately gated profile or qualify installed AT/DPI.

### Separately gated display-only Markdown checklists

The host-selected [native-markdown-checklists-v3 profile](../src/Kora.Core/Presentation/NativeMarkdownChecklistProfile.cs) adds only task-list state to the bounded CommonMark text subset. [The renderer](../src/Kora/NativeDetailRenderer.cs) projects `[ ]`, `[x]` and `[X]` list markers as **Unchecked:** / **Checked:** text, not actionable tasks, checkbox controls, execution or writes.

The profile preserves strict source/semantic UTF-8, block, node and nesting bounds from [native-text-v1](../src/Kora.Core/Presentation/NativeDetailProfile.cs). Escaped markers and inline/fenced/indented code remain literal. Images, raw HTML, tables and unsupported extensions retain the entire admitted exact source; no partial checklist is published ([maintained parser/accessibility contracts](../tests/Kora.Windows.IntegrationTests/NativeMarkdownChecklistTests.cs)).

[Native projection](../src/Kora/MarkdownDocumentRenderer.cs) uses inert text with explicit state in the accessible name, not toggle/invoke automation patterns. Original source and ordinary literal Find remain distinct, bounded in-memory projections. Source/privacy/session retirement and the existing no-copy policy for finalized responses remain enforced by [controller contracts](../tests/Kora.Windows.IntegrationTests/DetailWindowControllerTests.Checklists.cs).

[Details dispatch](../src/Kora/DetailWindowController.cs) selects this profile only for already host-classified Markdown finalized responses, never by inspecting model markup. Plain-text current responses and retained original USER records stay literal; embedded/history Markdown retain the independently gated table profile. Neither legacy profile acquires checklist support.

The [validated final-answer producer](../src/Kora.Application/ViewModels/MainViewModel.cs) freezes the exact original answer in host-typed state alongside the current ordinary response. Existing native, typed and activated-voice current-response Details pass only that answer body as Markdown, retaining the local-generation warning in native provenance. Visible response/speech and ordinary status PlainText remain unchanged ([actual-route tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.MarkdownAnswerDetails.cs)).

Implementation and deterministic headless contracts do not enable composition: checklist availability defaults to false, returning labelled entire-source fallback for an explicitly requested unqualified profile. This delivers the frozen **current** model-answer source route, not persisted retained assistant-answer Details; retained original USER remains PlainText. No public switch, provider/hardware/browser/resource access or installed accessibility/Enablement/RC qualification is added.

Native chrome contains provenance, revision/digest, sensitivity, renderer
status, Rendered/Source, continuous text, search, selection/exact-source copy
and close controls, outside
the passive content viewport. Native keyboard actions and selectable text
do not establish intent, grant authority or session activity. Closure releases
the window's source, selection and renderer state but does not mutate retained
content, cancel work, mark Done, approve anything or change compact response
pin/timeout behavior. The existing privacy/input gate is rechecked for open
and copy; privacy closure clears and closes viewers, and an old render
generation cannot restore denied content.

### Stable R04/R05 Handoff

[AdmittedDetailContent](../src/Kora.Core/Presentation/AdmittedDetailContent.cs)
is constructed only by an explicit trusted host resolver, not deserialized
from model prose. It accepts plain text or Markdown with a validated
[DetailContentReference](../src/Kora.Core/Presentation/DetailContentReference.cs),
immutable complete source and host-owned classification/chrome.
`FinalizedResponse` additionally requires existing host session/request/task
IDs through
[DetailSessionSource](../src/Kora.Core/Presentation/DetailSessionSource.cs).
Those IDs describe the admitted source; window identity is not durable session
authority and does not validate grants or operations.

[DetailViewerRegistry](../src/Kora.Application/Presentation/DetailViewerRegistry.cs)
owns bounded reference deduplication and privacy cleanup;
[DetailViewerState](../src/Kora.Application/Presentation/DetailViewerState.cs)
owns immutable generation-bound presentation, exact-source copy eligibility
and search. It has no effect dispatcher, task cancellation, session lifecycle,
question/grant store, model/context capture, filesystem or network service.
The durable interaction owner must resolve finalization, retention, revocation
and access before admitting a response and revoke the associated viewer when
its source becomes unavailable. The bootstrap `MainViewModel` response strings
are not silently upgraded into retained history. This delivery does not wire
general response Details, automatic offers/preferences, verbal viewer commands
or a Back-to-conversation route before that handoff exists.

### Bounded Copy Exception and Remaining Gates

This slice deliberately provides **Copy exact source** as Unicode plain text,
and native text selection, not generated HTML or a rich clipboard serializer.
It copies the complete admitted original text (including tabs/line endings),
independent of viewport/search, after native access/disclosure checks. A
platform failure is visible; success is reported only after the write.
Private copy warns that other applications and clipboard history/sync can read
the disclosed text; additional-confirmation items require native confirmation.
No clipboard reads, automatic context acquisition or clipboard clearing occur.
The richer multi-format clipboard behavior specified below remains a separate
serializer/platform gate; do not advertise it from these controls.
**Copy selection** / `Ctrl+C` copies only the selected nonempty range from
the current continuous semantic reader or exact-source reader, with the same
access/disclosure gate. It never substitutes the whole source. `Ctrl+A`
selects the continuous current content. `Ctrl+F`, `F3` / `Shift+F3`, `Ctrl+U`
and `Escape` target native find, match navigation, exact source and close.
Cut/paste and automatic TextBox/context clipboard paths are blocked; Find uses
the [admitted-text literal policy](#native-admitted-text-literal-find), not
case-insensitive wrapping search.

Remaining R14 gates include Sessions list/full conversation, durable
history/artifact resolution, exact response offers and voice targeting,
general shared question/approval routing beyond the bounded local-version
entry, skill/script/diff review and export. HTML/browser,
diagrams, images/assets and syntax grammar acquisition remain independent
gates; this delivery adds none. Automated tests are not native visual,
screen-reader, contrast, text-scale, DPI, multimonitor, focus-restoration or
clipboard-platform trials. Those observations require separate scoped
approval and remain pending.

## Recommended Surfaces

Keep the ambient presence small; do not turn every answer into a browser window.
The compact response surface evolves into a session-labelled latest-interaction view, expanding into the Sessions workspace with a session list, full conversation/history and an on-demand session-bound content pane.
The [coordinated window design](UI_Workspace_And_Windows.md) owns layouts/navigation and native card placement; [Interaction and Sessions](Interaction_And_Sessions.md) owns their data/lifecycle contracts.
Concise output links to retained full content; expansion never reruns a task. Structured questions and exact grants use host-owned cards, not generated markup.
Rich-content presentation adds these independently controlled roles within that wider window design:

1. Optional speech-text overlay for the words Kora is currently speaking.
2. Workspace history/inline expansion and the integrated Details pane for text, Markdown, diagrams, citations, immutable `.ps1` source/diffs, session/task evidence and explicitly requested session-command log/audit results.
3. Distinct static-HTML and isolated-web adapters in that content area for
   admitted snapshots and explicitly requested websites, each with appropriate
   native trusted navigation/provenance controls. Shared placement does not
   merge renderer permissions or browser isolation boundaries.

Showing/hiding content does not cancel work, mute the microphone or dismiss native
interaction controls. The conversation and composer stay beside Details when
both panes fit; the narrow layout provides a **Conversation** return action.
The resizable split and minimum expanded-window width follow the
[workspace contract](UI_Workspace_And_Windows.md#integrated-session-content-pane---2026-10-25).
Approvals, safety warnings, and unresolved errors remain separate trusted host panels, not optional captions or content inside a webpage.
Native question cards support mouse answers and microphone selection/recovery as defined in [Interaction Fallback](Interaction_Fallback.md), even when speech text is off or voice is unavailable.
Content viewing is not browser automation or implicit permission to capture a webpage as model context.

## Detailed Information Surface

The bounded delivered subset reuses one [native reader](../src/Kora/DetailContentView.axaml)
inside expanded Sessions for exact original USER, full separately retained
ASSISTANT, selected activity, ordinary current responses and explicit local-UI
session log/audit result pages. A complex answer's brief is a presentation
projection; its complete original remains the retained/admitted source. Native
offers and exact detail commands reveal the pane without another model call.
The [workspace delivery boundary](UI_Workspace_And_Windows.md#delivery-boundary)
owns availability, source revalidation, limits and remaining renderer gates.

Use a host-owned detailed information surface for a single retained answer,
document, report, list, or immutable artifact that is too long or structurally
rich for the compact response surface. Its default session-result placement is
the [integrated adaptive content pane](UI_Workspace_And_Windows.md#integrated-session-content-pane---2026-10-25),
not a new top-level window. This is the primary passive reading
surface for plain text, the supported Markdown profile, and isolated static
HTML. It can also host exact read-only source/diff tabs and admitted typed log/audit
result pages without converting structured evidence into Markdown. It does not become a
generic host for settings, session management, permission editing, arbitrary
web applications, or model-defined controls.

Prefer the native Avalonia Markdown presenter for Markdown. Do not convert
Markdown to HTML and feed it to a general browser control merely to gain
formatting features; that unnecessarily expands the active-content, resource,
accessibility, theming, and lifecycle boundary. The isolated static-HTML
presenter is a separate adapter selected only for an admitted static-HTML item.

The conceptual shell is shared through composed view models and controls, not
through content inheriting authority from a base web page:

```text
+----------------------------------------------------------------+
| Native title / session / origin / revision / sensitivity        |
| Window controls                                  [Hide details] |
| [Back to message] [Rendered | Source] [Search]                  |
|----------------------------------------------------------------|
| Passive content viewport: text, Markdown, static HTML, source    |
| Local in-document navigation only; no authoritative controls     |
|----------------------------------------------------------------|
| Native status: renderer/fallback, truncation, source unavailable |
+----------------------------------------------------------------+
```

The native shell owns the content title, trust/provenance labels, keyboard
commands, renderer state, source toggle, copy/export requests, and navigation
back to the exact session event. Rendered content cannot cover, imitate, move,
or mutate that chrome. Opening the same immutable reference activates its
existing session-bound view. Explicit comparison, where supported, preserves
distinct immutable references without requiring separate windows; comparison
and detachable windows are not part of the first integrated increment.
The title bar's **Hide details** pane icon appears next to the workbench collapse
control only while Details is visible. When both panes fit, the divider supports
pointer dragging and keyboard resizing. Resizing retains the same reader,
selection, Find and admitted source without resolving content again, resizing
the window or submitting work.
This is native implementation evidence, not installed accessibility qualification
([regressions](../tests/Kora.Windows.IntegrationTests/AdaptiveInteractionTests.DetailsPane.cs)).
New revisions never silently replace a viewer's
current item. A user-requested refresh resolves and displays a new immutable
revision with the change made visible.

The pane opens from an explicit per-message Open details link, `show details`,
an admitted exact voice request/accepted offer, or a configured automatic-detail
preference for an eligible finalized response. Show is disabled without available
detail references for the selected session; checking metadata is not permission to
read bodies or scan logs. Each message's links bind its own immutable result(s),
not a session-wide "latest details" slot. Show restores an explicitly chosen
reference or offers the known-reference chooser under the workspace contract.
Log/audit links use the [session-command evidence route](UI_Workspace_And_Windows.md#session-command-log-and-audit-details),
with source/query scope, typed authority labels and independent retention intact.
Background
completion does not steal focus or replace an open item. Closing the pane releases renderer
resources but does not cancel work, delete retained content, mark a session
Done, or count as approval. Merely reading, searching, scrolling, copying, or
changing tabs does not refresh session inactivity.

Long content must not require one unbounded visual tree or browser document.
The presentation profile defines measured byte/block/node limits and whether
large admitted content is virtualized, paged, or offered as source/download.
Limit failure is an explicit presentation outcome with retained source
identity; it is never silent truncation or a success-shaped empty view.

### Detail Routing and Offer Interaction

The delivered bounded R10 ordinary-speech boundary measures the complete spoken
title/body against device-local caps (default 3 sentences/80 words, independently
lowerable). Current results do not carry trusted safe-omission metadata, so
over-cap speech is explicitly refused with forced full visual recovery, never
truncated or model-shortened. Full result/detail source is unchanged. Mandatory
exact approval/proposal readback and required question/options retain their
existing bounds/privacy behavior. See [the delivered contract](User_Configuration.md#delivered-bounded-spoken-summary-limits-r10)
and [exact counting semantics](../docs/settings-appearance-and-voice.md#spoken-summary-limits).
This is not delivery of all routing/rendering/explicit full-content reading
behavior proposed below.

The host, not model prose or generated markup, decides whether a finalized
response has a detailed representation. The response presenter evaluates the
typed immutable item against one versioned presentation policy. A model/tool
may supply content kind, structure, a concise-summary candidate, and a
non-authoritative presentation hint; it cannot open/focus a window, suppress
the compact result, or classify its own output as trusted.

An explicit user request such as "show the full answer", "open the code",
"show that table", "review the files", or the native Open details action always
requests the exact eligible item, independent of automatic-routing thresholds.
Otherwise the initial policy marks a finalized item as detail-recommended when
any of these apply:

- The kind is static HTML, Mermaid/diagram, exact source/script, diff, file,
  multi-file review, or another type without a faithful compact renderer.
- It contains a table, fenced/multiline code longer than 5 lines, more than
  8 list items, more than 3 citations, or more than one titled section.
- Its semantic text exceeds 120 words or 3 paragraphs after excluding hidden
  renderer metadata.
- The admitted accessibility/text-scale layout cannot present it within the
  compact surface's bounded reading region without discarding structure.
- A required exact/provenance-bearing representation would be misleading if
  replaced only by a generated summary.

These are routing thresholds, not retention or renderer-admission limits.
Record the policy version and matched reason codes on presentation state, not
the content itself. Exercise exact boundary values before changing them; tune
the versioned policy from usability evidence rather than silently allowing
each model/provider to choose. A user can still open any retained eligible
short response through History even when it was not recommended for detail.

Classification occurs after finalization. Streaming text can show a compact
provisional response, but cannot repeatedly reveal content or ask on every
structural change. A corrected/replaced final item gets a new immutable
revision and offer identity. Renderer availability does not change whether
detail is warranted: missing rich rendering opens the labelled source/plain
fallback rather than hiding the full result.

For every detail-recommended item, the compact response UI shows a native,
keyboard/screen-reader-accessible **Open details** link/button beside a concise
summary. Its accessible label includes the content type and session/item
context, for example "Open details: 14-row settings table for Deployment
notes". The control binds the immutable item/revision, never "whatever response
is latest". Clicking or pressing Enter/Space reveals that exact session-bound
content view in the primary window without rerunning work. If the response UI later displays
another item, the retained conversation entry keeps its own Open details
action.

The default hands-free behavior is **Offer**. After speaking the concise
summary, Kora asks once: "Would you like to see the details?" A spoken
confirmation opens the same [session artifact](UI_Workspace_And_Windows.md#detailed-answers-and-session-files)
as the named link under that answer. Ask when:

- the request was accepted from activated voice and there has been no
  pointer/keyboard interaction with that request, response, or selected
  session since acceptance; or
- the effective interaction preference is voice-first/voice-only and speech is
  currently permitted.

This is request-local observed interaction state, not ambient mouse tracking.
Do not infer a permanent preference from whether the user touched the mouse.
If speech is disallowed, unavailable, interrupted, or private-output policy
forbids the offer, retain the native Open details action and eligible visual
attention without claiming that a question was spoken.

The offer is a host-owned, non-consequential Yes/Not now question bound to
session, response item, immutable revision, and expiry. An unambiguous "yes" or
"show it" while that offer is the foreground voice target opens and activates
the exact session-bound content view; "not now", dismissal, or expiry leaves the retained
link/history available. Silence is not consent and does not open anything.
Acceptance performs no model round trip. The primary window may take focus because the
user just clicked or accepted the exact offer; merely classifying or completing
a response never steals focus.

When conversational replies are enabled and eligible, speaking this offer
opens the bounded reply turn defined by [Interaction and
Sessions](Interaction_And_Sessions.md#conversational-voice-turns). The user can
answer `Yes` or `No` without repeating the activation name within the
configured timeout. Expiry closes prefix-free listening but preserves the
Open details action and exact activation-name command.

Detail offers are lower priority than approvals, required clarifications,
errors, device recovery, and other consequential questions. They never replace
or make generic "yes" eligible while another question is foreground. If an
offer cannot become the unique voice target, do not ask a yes/no question;
state only that details are available when output policy permits, retain the
native link, and allow an exact command such as "open details for Deployment
notes". Distinct sessions or competing offers require explicit disambiguation.
For several artifacts in one answer, bind its offer to the first Markdown
artifact, otherwise its first artifact, in original answer order. Open that
item using the [session's file browser preference](UI_Workspace_And_Windows.md#document-panel-and-file-browser-visibility).
Explicit named links keep their own targets.
A stale, deleted, revoked, replaced, inaccessible, or expired target fails
closed and explains that it cannot be opened.

The detail-presentation preference has three choices:

| Choice | Behavior |
|---|---|
| Offer (default) | Show Open details; ask once for hands-free eligible foreground responses |
| Open automatically | Open eligible foreground responses after finalization without another question; never auto-open background results, bypass lock/privacy, or open approvals as content |
| Link only | Show Open details and support exact commands, but do not proactively ask or open |

An exact "always open detailed results" or "stop asking about details" request
uses the normal typed preference workflow and confirmation appropriate to
settings; answering one offer changes no preference. Explicit Open/Close,
Rendered/Source, search, copy, and navigation commands target the current
viewer/item and remain available in every preference mode.

#### Explicit request-local Details question

The [approved P1 decision](Decision_Register.md#exact-opted-in-details-presentation-question---2026-11-06) is a narrow exception to the passive preference boundary below, not delivery of the full default hands-free design.
An original foreground request explicitly opts into one Details offer during its review; old/default Offer alone does not grant question authority.
LinkOnly and unavailable or changed preference evidence still suppress the offer.

The host admits only a genuinely retained successful ASSISTANT result from that original request.
A separate HostSystem presentation task and fixed native Yes/Not now question bind its exact source, session/generation, record/revision, digest and original channel; the terminal original is not reopened ([admission](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.DetailsOffers.cs), [producer](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)).

Yes consumes the exact question once and freshly resolves that retained answer before native pane disclosure.
No, Not now, dismissal, expiry, selection/composer/reader/input/preference/private-owner change or a higher-priority target retires the offer.
Manual Details keeps its independent admission.
Creation does not focus/open a window, replay history, run a provider/tool or renew activity/retention ([native owner](../src/Kora/SessionsPresentationOwner.DetailsOffers.cs)).

The offer expires no later than 60 seconds from admission or the earlier source/session deadline; presentation and replies never reset it.
Native answers and already deliberately activated voice input are supported without automatic capture, mic arming, prefix-free reply integration or new preference modes.
This bounded implementation does not qualify unavailable runtime, voice or renderer profiles ([lifecycle](../src/Kora.Application/Presentation/DetailsOfferService.cs)).

#### Implemented existing Offer versus Link only suppression

Offer preserves the existing passive cue exactly; LinkOnly suppresses that cue on future current-response and session publications. The shared native conversation template hides its offer card when no admitted offer exists. Neither mode creates spoken questions; the bounded automatic mode is described below ([policy/workflow](../src/Kora.Application/Configuration/DetailPresentationConfigurationService.cs), [session consumer](../src/Kora/SessionsViewModel.Conversation.cs)).

Native Settings and exact original typed/current-name activated commands inspect, review, separately confirm, cancel or review reset of one device-local preference. Reset saves Offer. Original session/channel, call, privacy, ownership, input and revision checks remain required. Unconfirmed storage/audit/readback holds offers rather than inferring a default ([interaction](../src/Kora.Application/ViewModels/MainViewModel.DetailPresentation.cs), [format](../src/Kora.Core/Presentation/DetailPresentationPreference.cs), [persistence](../src/Kora.Application/Configuration/LocalDetailPresentationPreferences.cs)).

The preference alone changes no retained content, manual Details/navigation/copy admission, window preferences or per-task output modes.
One-off acceptance/decline writes no preference; restoring Offer allows only future publications, with no historical offer/content/speech replay.
Existing published text is not rewritten.
The Offer/Link only preference grants no automatic opening, new questions or reply turns; the separately opted-in question above and automatic mode below have their own authority ([current route](../src/Kora.Application/ViewModels/MainViewModel.cs), [session retirement](../src/Kora/SessionsViewModel.DetailOffers.cs)).

All completed session-publication routes share one offer-epoch capture,
including ordinary queued completions and original-request foreground
publication. A volatile terminal-publication record is identified by host request,
generation, sequence and terminal revision, preserving its first offer epoch
and one-off dismissal independently of the displayed slot. It is bounded by
the existing 100-message session limit and cleared with private conversation
selection/lifetime state, not saved as history or authority. A duplicate
terminal event, foreground callback or late submission join cannot replace a
newer displayed answer or an explicitly read page, or capture another epoch.
Delayed pending acceptance also preserves an already published terminal status;
it cannot make a completed request appear queued or running again.
Deferred terminal publication retains the original composer selection,
generation and private-control fences. Passive work refresh or returning to
the same session cannot admit a retired callback or capture a new offer epoch;
explicit retained reading preserves the full original USER and ASSISTANT
sources in both modes ([deferred-publication regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SubmittedPresentation.cs)).
Pending acceptance is not terminal publication: its first terminal answer
still captures current policy. Generic Details accepts only a pending current-response offer;
otherwise it keeps the selected-session route. The explicit current-response
command remains manual access in LinkOnly and after decline/reset. Native
preference availability refreshes on busy completion and host/decision
dependency changes without reopening Settings ([publication owner](../src/Kora/SessionsViewModel.DetailOffers.cs),
[eligibility](../src/Kora.Application/ViewModels/MainViewModel.DetailPresentation.cs)).

Completion publication preserves the reader's admitted page and reports new
messages separately. A first terminal publication captures its Details policy
independently of sequence ordering in the latest-message slot; duplicate
delivery cannot renew that policy or replace the page. Explicit fresh reading
retires the proactive offer without losing manual Details access
([publication](../src/Kora/SessionsViewModel.ConversationReading.cs),
[regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.DetailOffers.cs)).

Detail presentation and the future ordinary-conversation execution maximum
retain independent reviews and separately confirmed writes when composed
together. Changing concurrency neither changes the detail preference nor
renews a retired offer epoch; changing or resetting detail presentation does
not change execution demand or dispatch work. Open native detail controls
still recover after a busy readiness refresh without reopening Settings
([coexistence regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.DetailPresentation.cs),
[native regression](../tests/Kora.Windows.IntegrationTests/DetailPresentationSettingsTests.cs)).

Deterministic regressions cover reviewed persistence/readback, original channel and late admission, current-response routing, compact/expanded conversation controls and duplicate event/join/foreground delivery. Release analyzers and complete four-module 100% portable line/branch coverage remain required delivery gates. This does not qualify a provider/native profile or admit automatic detail questions ([workflow regressions](../tests/Kora.Application.UnitTests/Configuration/DetailPresentationConfigurationServiceTests.cs), [native/session regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.DetailOffers.cs)).

#### Implemented opt-in nonactivating foreground expansion

The separately reviewed OpenAutomatically value uses the same original native, typed or current-name activated review, confirmation, atomic save/readback and audit workflow. Offer remains the default and reset value; old Offer/LinkOnly files keep their exact meaning ([format](../src/Kora.Core/Presentation/DetailPresentationPreference.cs), [review](../src/Kora.Application/Configuration/DetailPresentationReview.cs)).

Before a new original foreground request runs, the host captures the confirmed preference epoch and native workspace lease. Only its new finalized detailed answer can consume an immutable, two-minute, single-use intent bound to exact session/request/task, source revision and selection/reader/input epochs ([intent](../src/Kora.Application/Presentation/AutomaticDetailIntent.cs), [ordinary session producer](../src/Kora/SessionsViewModel.AutomaticDetails.cs), [current-response producer](../src/Kora.Application/ViewModels/MainViewModel.AutomaticDetails.cs)).

The consumer requires the already visible, active primary conversation and no existing Details/evidence or explicit retained reader. It publishes only the current native-text-v1 CommonMark subset, through the actual primary pane without ShowSessions, Activate or Focus. Richer unqualified sources retain their existing explicit manual fallback; no renderer/provider gate changes ([native admission](../src/Kora/ResponseWindowController.AutomaticDetails.cs), [pane](../src/Kora/SessionDetailView.cs), [publication](../src/Kora/DetailWindowController.cs)).

Queued/background results, unknown native state, late opt-in, expiry, changed preference/source/selection/input, privacy loss and manual dismissal never open or replay a result. Opening performs no new host request, model turn, question, capture, clipboard transfer, history read or activity renewal; it preserves the composer and retained reader. Manual access remains independently admitted in every mode ([session capture](../src/Kora/SessionsViewModel.PendingConversation.cs), [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AutomaticDetails.cs)).

### Clipboard Copy

#### Delivered authorized Markdown copy increment

The existing native Copy action adds Windows HTML Clipboard Format only for an already rendered Markdown item whose exact content is independently copy-authorized. The [controller](../src/Kora/DetailWindowController.cs) retains its current access, immutable revision/generation, privacy and disclosure-confirmation checks; readable finalized responses and retained conversation Details still grant no copy authority.

The [serializer](../src/Kora/NativeDetailRenderer.Clipboard.cs) consumes the same bounded validated Markdig tree as native rendering, not another parse or renderer DOM. It preserves supported headings, emphasis, lists, quotations, code and independently available tables. Destinations remain encoded inert visible text, not active links or resource attributes. There are no images, styles, external assets or renderer-profile enablement.

**Copy all** now follows the active view for independently copy-authorized native Markdown: the complete validated semantic text in reading order plus inert HTML from the same document. It includes headings, list markers, code, all header-labelled table cells and visible link destinations, independent of viewport, wrapping or Find. The same clipboard update also includes the complete original admitted Markdown as registered `text/markdown` bytes under the v1 contract below; compatible editors can use it without changing ordinary text/HTML pasting ([routing regressions](../tests/Kora.Windows.IntegrationTests/DetailWindowControllerTests.RichCopy.cs)).

The separate **Copy source** always copies every original admitted character, tab and line break as Unicode plain text only, without changing the active view. Copy all in source/plain-text mode or unsupported/unavailable renderer fallback also remains exact plain text ([native embedded-document interaction](../tests/Kora.Windows.IntegrationTests/DetailCopyNativeTests.cs)).

**Copy selection** and **Ctrl+C** in the continuous native Markdown reader copy exactly the selected semantic Unicode range plus supported selected formatting as sanitized HTML in one native transfer. An immutable host-built [formatting map](../src/Kora/NativeDetailRenderer.Selection.cs) uses the same validated tree and semantic projection, not source offsets or a second parse. Clipped nested emphasis, headings, lists (including the selected ordered-item ordinal), quotes, code and independently available table cells retain balanced formatting without unselected text, headers, destinations or Kora chrome. Generated semantic list/quote markers and table labels remain selected text, never new authority. Destinations stay inert encoded text; source-mode selections stay exact plain text only.

The existing item/revision/generation, access, privacy and disclosure checks still own selection admission. Empty, stale, revoked, unauthorized or split-Unicode selections perform no transfer. Mapping mismatch or a failed rich write reports failure without retry or plain-only success; selection and immutable source are unchanged ([range regressions](../tests/Kora.Windows.IntegrationTests/NativeClipboardSelectionTests.cs), [controller regressions](../tests/Kora.Windows.IntegrationTests/DetailWindowControllerTests.RichCopy.cs), [native keyboard/button transfer](../tests/Kora.Windows.IntegrationTests/DetailCopyNativeTests.cs)).

The [native adapter](../src/Kora/NativeDetailClipboard.cs) publishes plain text, optional UTF-8 HTML with byte-accurate fragment boundaries and the admitted original Markdown companion as one clipboard transfer. Strict encoding completes before transfer allocation; malformed Unicode fails without replacing the clipboard. It never reads, clears, flushes or retries a failed rich write as a plain-only success. Existing explicit error notification and content-free logging remain; no persistence/schema/audit change is introduced ([adapter regressions](../tests/Kora.Windows.IntegrationTests/NativeDetailClipboardTests.cs)).

This is bounded implementation evidence, not installed paste-consumer/accessibility or provider qualification. Rich static HTML/source styling, rich selections outside this bounded native Markdown subset and the broader target representation/interaction contract below remain undelivered; no renderer/profile, new content scope or clipboard authority is enabled.

#### Target clipboard contract

The detailed response window and every textual skill-file/source viewer provide
a native **Copy all** action for the current item or selected file. Copy all
uses the complete admitted immutable content, not only visible, loaded,
expanded, searched, or virtualized lines. It never silently truncates. If the
complete admitted text cannot be written, leave the clipboard unchanged and
show the size/format/platform failure with an export or source-view recovery
when available.

The copied representation follows the active view:

- Rendered Markdown/static HTML includes both semantic Unicode plain text and a
  host-generated sanitized HTML Clipboard Format fragment in one clipboard
  payload. The plain representation follows document reading order and
  includes all table cells, list markers, code text, image alternatives, and
  link labels plus destinations where omitting the destination would lose
  information. The rich fragment preserves supported headings, emphasis,
  lists, tables, links, quotes, code blocks, and safe syntax styling without
  active content, hidden text, Kora chrome, approval controls, or renderer
  diagnostics.
- Rendered Markdown **Copy all** additionally includes the complete original
  admitted Markdown in the registered `text/markdown` clipboard format.
  Contract v1 is strict UTF-8 bytes without a BOM, terminator or wrapper;
  original characters, tabs and line endings are unchanged. This is source data,
  not trusted HTML or execution authority. It is emitted with semantic plain
  text and sanitized HTML as one logical update from the same admitted revision.
  Selection, exact-source/source fallback and static HTML never add this format.
  No Markdown is reconstructed from rendered text.
- Source, script, configuration, manifest, diff, and plain-text views copy the
  complete original admitted text as Unicode plain text. A code/source viewer
  may also include a sanitized HTML fragment preserving supported syntax and
  diff styling, while syntax token spans, line-number chrome, search marks,
  soft wrapping, and non-source decorations never alter the plain source.
- When both representations exist, **Copy all** copies the active
  representation and a clearly named **Copy source** action remains available.
  The completion notice states which representation and immutable revision was
  copied.
- Binary or invalidly decoded content cannot masquerade as an exact text copy.
  A hex/text fallback copies its complete labelled displayed representation,
  or reports that raw-byte export is required.

Users can select text within rendered documents, code, highlighted source,
diffs, and textual skill files. `Ctrl+C` and a native **Copy selection** context
action copy exactly the selected textual range from the active immutable
revision. `Ctrl+A` selects the active content rather than the window chrome;
the separate Copy all action remains available for keyboard and assistive
technology users. Selection can cross rendered blocks and virtualized lines
without losing intervening text. For source/code, copying preserves original
characters, tabs, and line breaks and excludes highlighting metadata. Empty,
stale, revoked, redacted, or no-longer-authorized selections fail visibly and
do not reuse a previous selection.

Every copy payload includes Unicode plain text as the canonical interoperable
fallback. Rich rendered selections/items additionally include host-generated
HTML Clipboard Format, and admitted Markdown can include registered
`text/markdown`; RTF or future formats require an explicit versioned host
serializer and equivalent security/accessibility tests. Publish all formats as
one logical clipboard update so consumers choose the richest format they
support without observing mismatched revisions.

Rich clipboard data is serialized from the admitted semantic document/source
model, not copied from arbitrary renderer DOM or page-authored clipboard data.
The HTML fragment has correct fragment boundaries and contains only an
allowlisted, self-contained subset: no scripts, event attributes, forms,
frames, plugins, embedded objects, metadata beacons, external/local resource
URLs, CSS imports/URLs, hidden content, clipboard directives, host identifiers,
sensitive source paths, or privileged URI schemes. Style is limited to
necessary portable formatting and theme-independent syntax/diff semantics.
Links retain a visible destination only when it passed the display profile;
images use admitted embedded data or alternative text and never cause a paste
destination to fetch a resource.

Static HTML and browser content never receive clipboard API access; the host
obtains an admitted selection/semantic projection through the isolated
renderer contract and performs the OS write. A rendered page cannot initiate
copy, provide or mutate clipboard formats, read existing clipboard data, or
detect the result. Clipboard format names and serializers are selected by the
host, not content, models, skills, or extensions.

Copy is a deliberate native UI/keyboard disclosure from content already
visible to the active unlocked user. Before the write, revalidate the exact
item/file revision, current access, Windows session, and privacy state. Explain
that copied private content leaves Kora's retention/access boundary and may be
read by other applications or clipboard-history/sync features. Content marked
as requiring an additional disclosure confirmation uses a native confirmation;
markup cannot suppress it. Lock, revocation, or deletion blocks new copy and
clears the viewer selection/content under its normal policy.

A successful OS write replaces the user's current clipboard, so report success
only after the platform confirms it. Failure leaves the prior clipboard and
viewer selection intact. Kora does not silently clear or restore the clipboard:
another application may have replaced it. Any optional timed clear must be a
separately designed user preference that verifies Kora still owns the exact
clipboard generation before clearing. Copying does not approve, execute,
enable, save, refresh session inactivity, or make clipboard content available
to a model.

## Passive Content Versus Complex Workspaces

Reuse the detailed-information shell and renderers for passive content, while
using purpose-built native workspaces for selection, mutation, validation, and
security decisions:

| Scenario | Primary surface | Reuse of detail rendering | Authority boundary |
|---|---|---|---|
| Long answer, commands/settings report, model result | Integrated session Details pane | Full document or immutable item | Read-only; content links request native navigation |
| Documentation | Help pane or standalone Documentation window | Selected bundled guide page | Read-only; search filters page links without opening a Details tab |
| Session list, conversation, queue, lifecycle, evidence filters | Sessions workspace | Open one answer/artifact/evidence record in its session-bound content pane | Session selection and lifecycle controls are typed native controls |
| Explicit session-command log/audit result | Integrated session Details pane | Bounded typed record/query-result page via the existing Evidence owners | Exact source/query scope, authority labels and retention remain distinct; no command replay or implicit egress |
| Skill discovery and review | Skills management/review surface | Render purpose/instructions Markdown and exact manifest/source/diff tabs | Enable, disable, save, test, and capability review are separate native workflows |
| Standalone instruction authoring | Skill authoring workspace in single-file mode | Render instruction Markdown plus exact source/diff | Voice/typed refinement changes only the proposal; exact native Save revalidates source identity and base digest, and profile editing is not general file-write authority |
| Multi-file skill or script review | Skill/revision view with host-owned file tree and tabs | Each selected file uses Markdown or exact language-highlighted source rendering; digest and dependency status remain visible | Tab selection is not approval; review binds the complete immutable revision/file set |
| Permission grant inventory and editing | Permissions & Approvals workspace | Optional inert explanation, provenance, and use-evidence detail | Filter, narrow, revoke, broaden/request, and confirm are typed native operations, never HTML/Markdown controls |
| Settings and setup/recovery | Dedicated typed native pages | Help/details may open passive documentation | Validation, persistence, consent, and recovery stay outside rendered content |
| Internet website | Separately labelled isolated-web adapter in the content pane, when qualified | Native shell only; a page is not converted into a trusted detail document | Browser navigation policy applies; reading/scraping/model context is separate |

A complex workspace may embed the same read-only content controls, but it owns
its navigation, selection, dirty state, validation, conflict handling, and
commands. Do not create a universal web-based "complex window". In particular,
grant editing and approval must remain available when the HTML renderer,
browser runtime, model, network, or microphone is unavailable.

## Content Origin and Admission

Origin changes admission policy, not whether content can be trusted as a
control. All Markdown and HTML is passive data, including text produced by a
trusted Kora component.

| Origin | Snapshot and profile | Network/local access | Script policy |
|---|---|---|---|
| Embedded Kora documentation | Build-pinned resource; documentation Markdown profile | None | No document script or raw HTML execution |
| Host-generated reports such as command/setting/grant summaries | Immutable generated text plus host provenance; Markdown profile | None | No document script |
| Final model, provider, tool, or skill output | Bound to session/task/item/revision and digest; untrusted Markdown or static-HTML profile | None unless separately admitted finite assets exist | No script, event handlers, forms, frames, or active content |
| Skill package files | Immutable reviewed revision and bounded file-set identity; Markdown or exact source profile | Relative references only inside the admitted snapshot and only when the profile allows them | Code fences/source are inert; no script execution |
| Explicitly selected local document | Copy/read into a bounded immutable snapshot with canonical source disclosure | No neighbouring-file, UNC, reparse, arbitrary loopback, or ambient file access | Same untrusted static policy; local origin confers no execution trust |
| Remote website | Exact validated HTTP(S) destination in the isolated web viewer | Subject to browser navigation/subresource policy and local-only mode | Page script is browser-origin code only; it receives no Kora bridge or authority |

Admission resolves current access and sensitivity before reading, captures the
permitted content into an immutable bounded snapshot, verifies its digest and
declared profile, parses/sanitises it, then publishes a render generation.
Late callbacks from superseded generations are ignored. Revocation, deletion,
lock, or source loss clears content according to the store/access contract
rather than leaving a stale renderer copy available.

Kora does not support document-supplied JavaScript in the detailed information
surface. There is no "enable scripts" escape hatch, even for model-generated,
skill-provided, user-selected, or locally stored HTML. A pinned host-owned
implementation may internally use JavaScript to render a bounded format such
as Mermaid; that implementation receives validated data in its isolated
renderer and does not make document script trusted. Dynamic sites belong only
in the separately labelled isolated web viewer. A generated application that
requires JavaScript is unsupported until a distinct containment and product
workflow is designed and proven.

## Shared Appearance Theme

Every Kora-owned visual surface uses the single persisted application theme:
System (default), Light, or Dark. System follows the effective Windows
light/dark preference while Kora is running. Light and Dark override it.
The presence, chat and answer windows, speech text, native questions,
approvals, errors, Markdown, diagrams, task/result panels, Settings, browser
chrome, and generated-HTML chrome update immediately from the same observable
setting.

Native Avalonia surfaces use the shared application theme resources rather than
hard-coded local palettes. A new window or control cannot introduce an
independent default. Theme changes preserve content, selection, scroll
position, focus, approval identity, and task/result identity; they are
presentation changes only.

Embedded web content does not automatically inherit native resources. The host
passes the resolved effective Light or Dark variant to each controlled viewer
and updates its colour scheme and host-owned stylesheet when System changes.
Internet pages may retain author styling, but browser chrome and trusted Kora
overlays remain themed and readable. Generated/local HTML and Markdown use
host-owned accessible theme CSS; untrusted content cannot override trusted
chrome, infer a broader preference store, or create a separate persisted theme.
If a renderer cannot apply the effective theme accessibly, show escaped/native
content or mark that renderer unavailable rather than opening an unreadable
surface.

| Context | Default presentation |
|---|---|
| Short verbal answer | Ambient presence; speech text only if enabled; full answer available on request |
| Requested detailed answer | Readable detail panel; Markdown where available |
| Table/code/diagram | Detail panel, with brief spoken explanation rather than reading markup |
| Speech suppressed by call policy | Visual answer; no fictitious "currently speaking" caption |
| Approval/error/unknown outcome | Trusted native panel regardless of caption preference |
| Missing/unusable microphone or first-run device selection | Native readable question with mouse-selectable detected devices, consent, refresh/help, and continue-without-voice |
| User asks to view a website | Dedicated viewer if verified capability exists; explicitly offered external browser otherwise |
| User asks to preview generated HTML | Isolated static preview; source view available |
| Passive background result | No focus theft; eligible notification/detail through existing proactive policy |
| Windows lock/disconnect | Stop speech and hide sensitive surfaces; close/suspend controlled browser activity |

## Optional Speech Text

### Delivered bounded local utterance slice (R25)

`settings.responses.presentation.speech-text` is device-local, unsaved/default/reset **Off**. Native
Settings and exact typed/current-name activated commands share the admitted,
audited atomic configuration service. **CurrentUtterance** remains enabled:
an ephemeral selectable native window shows the exact text
passed by the host's admitted response speech route, only while the provider
reports that matching playback identity/generation and utterance segment 0 as
actually playing. Synthesis, queued work, failed/suppressed output and voice
preview do not acquire caption authority.

**CurrentSentence** is an implemented, explicitly saved request, not an enabled
Windows voice/profile claim. It uses the same native choices and exact
`set settings.responses.presentation.speech-text to CurrentSentence` typed/current-name activated route.
No exact Windows voice/rate/output profile is qualified in this build; sentence
captions therefore remain explicitly unavailable in production. Kokoro and
legacy providers do not attest sentence alignment. Ordinary speech is unchanged,
and the complete visual answer is retained even when sentence evidence is absent.

The bounded version-1 source map keeps exact UTF-16 substrings, including leading
and trailing whitespace. It accepts at most 32,768 characters and 256 ranges.
ASCII `.`, `!`, `?` runs, optional closing quotes/brackets and following whitespace
end a range; an unterminated final range is retained. Interior decimal punctuation
is not a delimiter. Initials and known ambiguous abbreviations (`Dr`, `Mr`, `Mrs`,
`Ms`, `Prof`, `etc`, `vs` before a period), malformed surrogate pairs and
non-whitespace control characters are unsupported, not normalized or guessed. This is conservative plain
text segmentation, not general linguistic or SSML support.

The [Windows producer](../src/Kora.Windows/Audio/WindowsTextToSpeechService.SentenceAlignment.cs) binds real `SpeakProgress` source character ranges and
`AudioPosition` to the exact active `Prompt` and a typed host playback/generation token. Its canonical [source progress](../src/Kora.Core/Voice/SpeechSourceProgress.cs) carries no engine-rendered text.
Both producer and [caption consumer](../src/Kora.Application/Voice/SpeechCaption.cs) resolve the containing sentence through the shared [source map](../src/Kora.Core/Voice/SpeechSentenceMap.cs), not an engine-supplied sentence index. It seals
before playback, requiring monotone nonnegative positions, complete lexical
source coverage, UTF-16 boundaries and output-duration bounds. Identical repeated
native ranges (including normalized numbers) keep their first time; overlapping,
cross-sentence or unmappable ranges invalidate the timeline. Callback `Text` is
never used as original source. The matching **actual device** position selects
the last reached sentence start; reader position, output level, elapsed wall time
and duration estimates cannot advance captions. Completion retains only the last
sentence actually observed, never an unplayed final sentence. This implementation
does not chunk/resynthesize speech or change prosody. The optional word projection below consumes the same sealed native events.

Response replacement/retirement, playback stop/cancel/failure, configuration
revision, original request/session/channel, input recovery/activation generation,
call/privacy revision and current unlocked ownership gates retire or reject the
caption; late frames never restore it. The controller samples independently of
presence visibility at 50 ms, with immediate retirement on host transition paths.
No text enters preferences, logs, model requests or caption history. Required
native questions/approvals/errors and full visual fallback remain independent.
Changing this preference neither speaks/stops/replays output nor opens capture
or changes response/call policy. Unknown or unconfirmed preferences hold captions
off without disabling ordinary speech.

The [2026-10-09 bounded UX increment](User_Configuration.md#delivered-bounded-caption-ux-options-r25---2026-10-09)
retains only already-observed text after normal successful completion for a
validated 0-30-second delay (default 5), or while run-only pinned. Retained text
is labelled **PREVIOUS SPEECH**; unpin keeps the original completion deadline.
Interruption and every source/privacy retirement still clear immediately,
regardless of pinning. Placement persists one working-area corner with
a 24-DIP margin. It does not activate on show or span the desktop as an
input-catching overlay. No content is persisted.

The [run-only native display increment](User_Configuration.md#delivered-run-only-native-caption-display-choice-r25---2026-10-10) adds live host-issued display choices in the caption and Speech & audio settings, plus explicit **Return to primary**.
Primary remains the default; an explicit target stays bound to its actual source lifetime, not ordinal/name/coordinates. Snapshot/selection revisions expire stale choices on topology, working-area/DPI changes or native closure.

Geometry is bounded/clipped inside that source's current working area and scaling, including negative coordinates and tiny areas; native resize/reposition hides first. A missing/ambiguous explicit target hides and retires even pinned text, never silently moving it to another physical display.
Explicit recovery selects only future eligible text; it cannot repair preferences, clear privacy/call/ownership holds, resurrect a retired source, enable captions or extend completion/pinning.

The confirmed device-local [reader text scale](#bounded-native-reader-text-scale)
also applies to the actual observed caption content TextBox, in new and open
native windows, from its original typography. Caption labels, Pin/Unpin and
display controls use the desktop scale; accessible names and display placement
remain independent.
Unavailable reader preference evidence explicitly retires the caption; late
frames cannot restore it. This changes only the former caption typography
exclusion, not caption enablement, speech, identity, privacy/call gates or pin
and display lifetimes.

**Current sentence implementation** consumes native source-range evidence through the shared caption path; [deterministic native callback fixtures](../tests/Kora.Windows.IntegrationTests/WindowsSpeechSentenceAlignmentTests.cs) cover the consumed seam, not installed-profile qualification.
Production sentence captions and word emphasis remain unavailable because [no exact voice/rate/output profile is qualified](../src/Kora.Windows/Audio/WindowsTextToSpeechService.SentenceAlignment.cs). Word projection is implemented but independently gated; estimated boundaries are not advertised as host-admitted playback alignment. Arbitrary coordinates and
caption/navigation commands outside the [bounded natural grammar](#bounded-natural-speech-caption-commands) remain proposed. Native
accessibility properties/selection/pin/settings are source-tested, not installed
accessibility, installed multimonitor or acoustic qualification. Rich HTML/browser/diagram rendering is
not delivered. The acoustic experiment remains maintained and is not retired.

### Source-bound word emphasis

The optional off-default [word-emphasis preference](User_Configuration.md#delivered-bounded-caption-ux-options-r25---2026-10-09) uses the existing caption configuration route. Saving it does not qualify alignment, enable captions or synthesize/replay speech; native status distinguishes saved/effective preference from actual playback availability ([shared owner](../src/Kora.Application/ViewModels/MainViewModel.SpeechText.cs)).

The [Windows timeline](../src/Kora.Windows/Audio/WindowsTextToSpeechService.SentenceAlignment.cs) retains at most 8,192 distinct exact native UTF-16 ranges, within the existing 32,768-character, 256-sentence and 65,536-callback limits. Only identical repeated ranges coalesce, preserving their first native audio time; normalized-number ranges remain grouped, without tokenization or rendered-text matching.

Word availability requires the shared complete lexical coverage and valid source/surrogate boundaries, plus strictly increasing distinct-range audio starts and independent exact-profile qualification. Word-buffer overflow or simultaneous distinct starts can retain valid sentence fallback without claiming word accuracy ([native seam regressions](../tests/Kora.Windows.IntegrationTests/WindowsSpeechSentenceAlignmentTests.cs)).

The [immutable frame evidence](../src/Kora.Core/Voice/SpeechWordPosition.cs) binds source range, playback token/generation, actual device position, next native-event position (or audio end) and audio duration. Synthesis/queue progress cannot advance it. The [consumer](../src/Kora.Application/Voice/SpeechCaption.cs) rejects foreign, stale, regressing or malformed word evidence and projects offsets only into its admitted sentence/utterance slice; unavailable words leave ordinary text unchanged.

The [native underline layer](../src/Kora/SpeechCaptionEmphasisLayer.cs) uses that slice's layout geometry, never selection or a second accessible text source. Keyboard/pointer selection, copying the user's selection, independent Find focus and reader scaling remain separate ([native interaction regressions](../tests/Kora.Windows.IntegrationTests/SpeechCaptionDisplayTests.WordEmphasis.cs)).

Normal completion clears active emphasis even while retaining **PREVIOUS SPEECH**. Stop/cancel, replacement, privacy/call/ownership, preference/display retirement and disposal retain the existing immediate clearing rules; late frames cannot restore authority. No content persistence, new synthesis/network route or telemetry is added ([host lifecycle regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.SpeechText.cs)).

### Broader proposed contract

Expose a voice-settable `speechText` preference: off (initial ambient default), current sentence, or current utterance.
It displays the exact final text submitted to TTS, not the entire answer, user transcription, or a newly generated paraphrase.
Bind text to response ID, playback generation, and segment so interruption/replacement cannot leave stale captions attached to new speech.
Word highlighting is optional only when the selected engine provides verified alignment events; otherwise show sentence/utterance text without claiming word accuracy.

The overlay follows actual playback: do not show queued, suppressed, cancelled, or failed speech as though spoken.
On interruption/finish, clear after a configurable 5-second default delay (0-30 seconds), unless pinned.
Pinned content is labelled previous speech; the playback overlay itself is ephemeral, while its permitted source response remains subject to session retention.
Speech text must be selectable, accessible, legible over any desktop background, and repositionable independently of the abstract presence.
It must not steal focus or use a transparent hit-test surface that intercepts unrelated desktop input.
Sensitive speech remains sensitive visible content; captions obey lock/privacy rules.

In visual-only/call-gated mode, show the answer panel rather than reusing a playback caption as an unsolicited notification.
Accessibility announcements must not duplicate TTS or announce rapidly changing streamed text by default.

## Browser Content

### Source-bound final-document interaction

The host may expose local code reading and a distinct external-navigation review
for an exact final Markdown source. The [source producer](../src/Kora.Application/Presentation/DetailViewerState.cs)
binds original session/request/task, immutable reference/revision, source and
render generations, render token and current private read admission. This is
local visual-read capability, not retained-content execution authority.
Unavailable render profiles remain unavailable.

The existing parser retains exact external-link token spans and destinations;
there is no rendered-text inference, second parser or automatic retrieval.
A fresh original native pointer/keyboard action creates a one-use
[navigation request](../src/Kora.Application/Presentation/FinalDocumentNavigationRequest.cs).
The [canonical browser workflow](../src/Kora.Application/Network/ExternalBrowser/ExternalBrowserWorkflow.cs)
accepts it through a distinct typed overload, reusing destination/network
admission, separate confirmation, trusted audit and the registered-browser
launcher. Generated addresses remain untrusted and are never relabelled as
`RetrievedWebResult` or `WebResultSnapshot`. Existing web-source validation is
unchanged. Retired, expired, replayed or privately withdrawn reviews cannot
launch; uncertain native outcomes never become success.
Retained final sources are freshly resolved before review and again before the
launcher boundary. Native lifetime cancellation does not declare a still-running
source validator joined; its pending task remains owned through actual return,
and late validation cannot reveal or open retired content.

Final heading navigation, independently admitted tables and code reading share
the same native view and lifetime. Links in table headers or cells retain their
original parser token spans, including reference links and autolinks; sorting
does not reconstruct them from displayed text. The complete interaction-control
budget includes local links, external review buttons, table cells/headers and
code controls. Exceeding it retains the complete labelled source fallback,
without partially active navigation or enabling an unavailable profile.

Final Markdown Details also provides a collapsed **Document headings (Alt+H)**
index, including when the author supplied no fragment links. Each native entry
names its document ordinal, original parser heading level and complete semantic
heading text. Activate an entry by pointer, Enter or Space to bring its exact
parser-identified heading into view and focus it; duplicate and Unicode headings
are not resolved by reconstructing text. Alt+H returns focus to the first index
entry without selecting another source or changing the reading projection
([native owner](../src/Kora/NativeDocumentInteraction.cs), [parser metadata](../src/Kora/NativeDetailRenderer.cs)).

The index exists only for an admitted final rendered document with headings,
not provisional text, source fallback or the guide/grants facade. Source and
continuous-text projections deny index actions and accessible entry readback;
returning to the rendered projection reuses only the same admitted view.
Source/private/generation withdrawal, closure and detachment retire entries.
The final control budget includes the index and its entries; exceeding it uses
complete exact-source fallback. No copy, speech, browser, source read, model
call or permission is added, and installed accessibility qualification is not
claimed ([native regressions](../tests/Kora.Windows.IntegrationTests/FinalDocumentInteractionTests.Headings.cs)).

[CODE-only native controls](../src/Kora/CodeHighlighting/NativeCodeBlock.cs)
provide read-only keyboard focus/local selection and wrapping or horizontal
scrolling without rebuilding text on resize. Highlighting, exact-source Find
and the native bounds remain independent. Final no-copy policy is unchanged:
selection does not authorize clipboard transfer, and keyboard, context and
programmatic TextBox clipboard routes are blocked. Retirement clears private
text, selection and pending color projections; no editing, disk autosave,
scripts, network or new grant is introduced.

When parsed code lines are separated by quote/list markers or stripped indentation, the existing reader keeps the complete labelled exact-source fallback rather than presenting those intervening characters as literal code ([regressions](../tests/Kora.Windows.IntegrationTests/FinalDocumentInteractionTests.CodeSource.cs)).
Contiguous code keeps original line endings and blank lines. Exact-source Find, private retirement and origin-specific clipboard policy are unchanged.

### Internet Pages

Support a dedicated embedded viewer as the target UX, with an external-browser choice.
Its session-view placement is the integrated content pane, with separately labelled
native browser controls, not another Kora window. This placement does not enable the
browser capability or relax its isolation/lifecycle gate.
No browser package is selected here: an Avalonia-compatible Windows integration, potentially WebView2-backed, must prove packaging, isolation, network control, lifecycle, and accessibility.
If that proof fails, report embedded viewing as unavailable and offer an explicit external-browser action; never silently open another app.

Display native URL/origin/title, back/forward/reload/close controls, loading/error state, and a clear "external website" label.
Approve the validated destination as a browser operation, distinct from model egress.
Kora-initiated internet navigation is unavailable in local-only/offline mode; show the link without silently switching modes.
Browsing may disclose IP/device/browser metadata; remote-enabled processing is not consent to upload conversation/clipboard content into a page.

Embedded browsing uses a dedicated profile without importing the system browser's cookies, password vault, or authenticated session.
Use an ephemeral profile initially; account persistence is a future separately reviewed capability.
Navigation, redirects, subresources, downloads, popups, external protocol handlers, permissions, service workers, and background traffic require an enforceable browsing policy.
Allow only validated HTTP(S) navigation: HTTPS for internet pages; HTTP only for an explicitly selected permitted loopback service.
Cross-origin dependencies need approved browsing scope, not an invisible "all network" grant.
Block unsupported cases with an explanation; do not claim isolation based only on disabling a toolbar.

Browser-origin content cannot call Kora APIs, approve actions, launch executables, obtain microphone/camera/clipboard/files, or invoke a skill.
No injected host-object bridge, credentials, local storage access outside its profile, or tools.
Downloads and exports require separate scoped host actions; no automatic opening of downloaded code.
Opening a page does not automatically scrape/read/summarise it. User-selected extraction requires context provenance, size checks, and normal egress consent.

For the external browser, validate/show the exact destination and launch only the registered browser with a URL, not a shell command.
The native external-browser review bounds and independently scrolls the original
source, complete unchanged destination and privacy disclosure. Its resizable
window keeps separate one-shot confirmation and cancellation reachable at its
minimum size; scrolling grants no launch authority. Deterministic native layout
and complete-operation regressions do not qualify installed accessibility.
Disclose that external browser identity/cookies/permissions/networking are user/browser-managed and not subject to Kora's embedded sandbox.
Once launched, Kora does not control its lifetime, close it on lock, or claim that its background requests stopped.

### Generated or Local HTML

Treat generated HTML as untrusted data even when produced by Kora's model.
Render a bounded immutable snapshot, not a file with access to neighbouring user files.
Prefer an isolated content origin served by the host from memory; no model-chosen listener/port or arbitrary `file:` navigation.
Explicit local-file selection is a scoped read whose references cannot escape into adjacent files, UNC paths, protected roots, or arbitrary loopback services.

Initial generated previews are static: HTML/CSS with sanitisation, a restrictive content security policy, and enforced navigation/resource interception.
Block scripts, handlers, forms/submissions, plugins, frames, `javascript:` links, external fonts/images/styles, CSS imports/URLs, and automatic network requests.
Strip or constrain document features that can obscure or imitate trusted chrome,
including top-layer/popover behavior, fullscreen, pointer lock, dialogs, and
unbounded fixed-position overlays. CSS parsing and resource interception must
cover encoded/redirected URL forms; string replacement is not a sanitizer.
Approved local assets are finite copied snapshots, resolved/revalidated within the selected source scope; no path traversal/reparse escape.
No persistent browser storage, host bridge, service worker, or access to Kora's filesystem/credentials.
Sanitisation, origin isolation, and CSP are layers, not substitutes for verified browser network/file enforcement.

Use a content digest/render generation; replace atomically after validation and ignore late render callbacks.
Present source/provenance and a visible static-preview limitation.
Malformed/unsupported content offers escaped source/plain text, explicitly labelled rather than falsely reported as a successful rich preview.
Dynamic model-generated JavaScript applications are outside initial scope; they need a separate containment proof, not an "enable scripts" preference.
Saving/exporting HTML is an exact user-selected write outside protected roots; opening exported content outside Kora is separately requested with limitations disclosed.

### Strict Native Static HTML Implementation Boundary

The `static-html-v1` implementation consumes only an explicitly admitted `DetailContentKind.StaticHtml` snapshot. It is available by default as ordinary bounded passive native presentation, independently of installed native or RC qualification ([renderer](../src/Kora/StaticHtmlDetailRenderer.cs), [ordinary admission](Acceptance_Criteria.md#ordinary-capability-admission---d13)).
The actual detail controller uses the existing immutable viewer, privacy/access/generation and source-copy boundaries. Supported content renders natively; unsupported or explicitly unavailable content returns labelled complete-source fallback, without inferred HTML classification ([routing](../src/Kora/DetailWindowController.cs)).

The approved initial grammar is an XML-compatible fragment, not HTML5 error recovery: lowercase `div`, `p`, `h1`-`h6`, `ul`, `ol`, `li`, `blockquote`, `pre`, `code`, `strong`, `em`, `b`, `i`, `span`, and self-closed `br`/`hr` ([parser](../src/Kora.Core/Presentation/StaticHtmlParser.cs)).
All other elements, every attribute (including namespaces), comments, processing instructions and CDATA are unsupported. Lists require direct `li` children; block content inside phrasing containers is rejected ([parser](../src/Kora.Core/Presentation/StaticHtmlParser.cs)).
Inline emphasis becomes semantic plain text, lists/quotes receive inert textual labels, and headings retain levels in labelled native text controls ([controls](../src/Kora/StaticHtmlDocumentRenderer.cs)).
Rendered and fallback controls follow the shared dynamic foreground brush; switching the host theme does not change their source ([theme regression](../tests/Kora.Windows.IntegrationTests/StaticHtmlNativeTests.cs)).

One authoritative profile limits parsing to 65,536 strict UTF-8 source bytes, 65,536 semantic UTF-8 bytes, 256 block-element starts, 2,048 element/text nodes (including whitespace text, excluding closing tags), element depth 16, zero attributes and 2,048 entity-reference introducers ([limits](../src/Kora.Core/Presentation/StaticHtmlProfile.cs)).
Bounds are inclusive; separators and list/quote labels count toward semantic bytes. Only XML predefined and numeric entities are decoded, once; DTDs and resolvers are disabled. No additional public dependency or browser is used ([bounded parser](../src/Kora.Core/Presentation/StaticHtmlParser.cs), [exact-boundary tests](../tests/Kora.Core.UnitTests/Presentation/StaticHtmlParserTests.cs)).
Entity introducers are counted directly in source before decoding, independently of nodes. The immutable result records both counts; predefined and numeric references coalescing into one reader text node cannot bypass the separate 2,048-reference bound ([parser](../src/Kora.Core/Presentation/StaticHtmlParser.cs), [measured boundaries](../tests/Kora.Core.UnitTests/Presentation/StaticHtmlParserTests.cs)).

Unsupported, malformed, oversize-for-profile, unknown-profile and unavailable results never publish partial semantics. They retain the entire admitted Unicode source, including original line endings; rendering may collapse XML whitespace and normalize preformatted XML line endings without changing that source ([fallback](../src/Kora/StaticHtmlDetailRenderer.cs)).
The existing 256 KiB admission ceiling still applies: content above admission is explicitly refused, never truncated ([admission](../src/Kora.Core/Presentation/AdmittedDetailContent.cs)).
This profile adds no byte-ingestion route, asset resolver, active navigation or default content producer; existing byte decoders and source admission remain responsible for valid Unicode ([parser](../src/Kora.Core/Presentation/StaticHtmlParser.cs), [composition](../src/Kora/App.axaml.cs)).
Rich clipboard qualification is independent and defaults to false. Ordinary rendering supplies no HTML clipboard fragment; permitted Copy all uses complete semantic Unicode plain text ([renderer](../src/Kora/StaticHtmlDetailRenderer.cs)).
Only separately qualified rich copy can serialize a complete accepted semantic model through the existing revision-bound, permissioned route; rejected or unavailable content never supplies rich output ([renderer](../src/Kora/StaticHtmlDetailRenderer.cs), [copy owner](../src/Kora/DetailWindowController.cs)).
The clipboard serializer encodes section text and preserves native heading, paragraph, preformatted, quotation and divider structure. List labels and inline emphasis retain this profile's semantic plain-text presentation; original markup is never forwarded ([serializer regression](../tests/Kora.Windows.IntegrationTests/StaticHtmlDetailRendererTests.cs)).
Exact-source mode copies the original source without rich formats. Static HTML selection copies only the selected semantic plain text, never the complete rich fragment; current-response and retained-conversation copy prohibitions remain unchanged ([controller regression](../tests/Kora.Windows.IntegrationTests/StaticHtmlDetailRendererTests.cs)).
Installed keyboard/screen-reader/theme/DPI, rich clipboard paste-consumer and RC qualification remain unmeasured and separate from ordinary rendering. Rich selection-copy remains unavailable ([source/privacy tests](../tests/Kora.Windows.IntegrationTests/StaticHtmlDetailRendererTests.cs), [qualification policy](Acceptance_Criteria.md#three-tier-qualification-policy)).

## Markdown and Extensions

The implemented Documentation window renders only build-time embedded
`docs/*.md` resources. It parses them locally with Markdig and creates native
Avalonia heading, paragraph, list, quote, code, and divider controls. Only the
visible Help reader enables [embedded Help navigation](#embedded-help-navigation)
to guide pages, headings and current individual Settings rows. Other links are
inert. Raw HTML never executes. Rendering cannot load network content, run
commands, open the microphone or dispatch tools. The host owns page search
and navigation. System, Light and Dark theme changes apply immediately.

Embedded guide pages in Documentation may
show bundled pictures from `docs/images`. The build embeds only lowercase
hyphenated `.png` files, each at most 256 KiB and 1024 pixels per side, authored
at twice their displayed size. An optional `<name>.light.png` with identical
dimensions replaces `<name>.png` while the effective theme is Light
([catalogue](../src/Kora.Application/Documentation/EmbeddedUserDocumentationProvider.cs),
[asset bounds](../src/Kora.Application/Documentation/UserDocumentationImage.cs)).
A picture is admitted only when it is the sole content of a body paragraph, has
literal alternative text and no title, and names an exact catalogue entry such
as `images/presence-listening.png`. It projects as `Image: <alternative text>`
for semantic text, selection, copy and the accessible name; anything else keeps
the existing labelled exact-source fallback
([admission](../src/Kora/NativeDetailRenderer.cs),
[control](../src/Kora/NativeDocumentImage.cs)).
Only the embedded-page route supplies the catalogue. Responses, history,
retrieved results and every other origin still treat images as unsupported, and
nothing is read from files or the network
([Details routing](../src/Kora/DetailWindowController.cs)).
Presence pictures are drawn by the production presence drawing path and checked
against that path ([drift test](../tests/Kora.Windows.IntegrationTests/Presentation/PresenceDocumentationImageTests.cs)).

Use a defined, versioned Markdown profile rather than "whatever the library supports".
Recommended initial profile:

- CommonMark-style headings, paragraphs, emphasis, lists, block quotes, links, and fenced code.
- Tables, strikethrough, and display-only task lists.
- Local bundled syntax highlighting; no execution buttons attached automatically to code fences.
- Mermaid fenced blocks using a pinned bundled renderer after its safety/integration gate.
- Accessible table/diagram/source alternatives.

Raw HTML is escaped or disabled in Markdown. Images are off by default and never fetched remotely just because a document includes a URL; the only admitted images are the bundled guide pictures described above.
Explicit asset display requires approved local snapshots or a separately consented destination under browser/asset policy.
Links route through trusted native validation/navigation; a Markdown link cannot directly invoke tools or privileged URI handlers.
Relative references resolve only within the selected bounded content root, not the app/source directory or user's home.

Streaming Markdown is provisional. Render incomplete fences/diagrams as inert source until a complete bounded block validates.
Do not rerender an entire diagram on every token; bound/debounce rendering and discard stale results.
Retain the source alongside the rendered result for explainability/copy/accessibility.
Citations retain real source identifiers and permission boundaries; styled text does not become trusted evidence.

### Code and Language Syntax Highlighting

Every code context uses the same host-owned, versioned syntax-highlighting
service: Markdown fenced blocks, standalone script/source files, manifest and
configuration files, diffs, generated code, and code attached to evidence or
skill review. Inline code remains a clearly styled monospace span and does not
need language tokenization. Highlighting is presentation only: it never
executes, compiles, evaluates, formats, fixes, validates, or sends code to a
language server or model.

Language selection is deterministic and visible. Use this precedence:

1. A host-resolved language attached to an admitted typed item or exact
   manifest/file role.
2. A canonical extension or filename from the immutable source snapshot, such
   as `.ps1`, `.cs`, `.json`, `.yaml`, `Dockerfile`, or `.gitignore`.
3. A normalized allowlisted language identifier on a Markdown fence.
4. Plain text when absent, conflicting, unknown, or unsupported.

Content, model prose, and a document-supplied filename cannot select a parser
outside the bundled allowlist. Aliases such as `powershell`, `ps1`, `csharp`,
`cs`, `yml`, and `yaml` resolve through one versioned host table. Do not use
probabilistic language detection initially. If it is added later, label the
result as inferred, keep source/plain-text selection available, and never let
the inference affect execution, approval, file type, or policy.

The initial grammar set should cover Kora's reviewed and commonly displayed
contexts: PowerShell, C#, JSON, YAML, XML/XAML, Markdown, SQL, JavaScript,
TypeScript, HTML, CSS, shell, batch, INI/properties, and unified diff. Grammar
assets are pinned and bundled offline. A document, skill, model, package, CDN,
or user-selected file cannot load a grammar, theme, WebAssembly module, regex,
script, CSS, or plugin. Adding or updating a grammar is an application
dependency change with normal licence, security, packaging, and regression
review; it is not a content preference.

Token spans are a projection over exact immutable source. Selection, copy,
export, digest display, line numbers, search, and approval identity operate on
the original bytes/text, never reconstructed colored spans. Preserve
whitespace, line endings where exact-byte review requires them, Unicode, and
the distinction between tabs and spaces. Invalid encoding or binary content is
reported and shown through an appropriate bounded text/hex fallback rather
than decoded silently. Highlighting a diff applies syntax tokens only where
the underlying file language is known and retains native added/removed/context
semantics; color alone never communicates a change.

Tokenization runs off the UI thread where practical, is cancellable by render
generation, and has byte, line, token, nesting, time, and memory bounds.
Markdown code blocks show the language on the **Plain code** toggle when
highlighting is available. Plain, unsupported or over-budget blocks retain
the exact monospace text without a renderer status or inactive toggle.
Keep encoding warnings, highlighting failures and timeouts, source fallback
or truncation notices and clipboard restrictions visible. Do not run unbounded regular
expressions or create one native control per token for large files; virtualize
lines and incrementally publish only generation-matching results. A
highlighter exception cannot crash the viewer or discard the exact source.

Highlight themes derive from Kora's effective Light/Dark theme and meet the
applicable contrast target. Syntax remains understandable with color disabled:
source text, punctuation, whitespace, diff markers, focus, selection, search
matches, diagnostics, and line numbers remain distinguishable. Screen readers
receive the original code and optional language label without announcing
every token category. Users can switch highlighting off or choose plain source
for the current view without changing the artifact or global execution policy.

### Mermaid

Enable only an allowlisted, tested diagram profile; initial flowchart, sequence, and class diagrams.
Use the renderer's strict security configuration, disable clickable links/HTML labels, and sanitise the resulting SVG.
Remove scripts, event attributes, `foreignObject`, unsafe links, and external image/font/resource references from output.
Do not use untrusted renderer directives to weaken host policy or load plugins.
The pinned renderer can execute its own trusted implementation in an isolated worker/view, but model diagram content cannot become executable host code.
Initial render limits: 256 KiB UTF-8 document, 32 KiB per diagram, 500 nodes, 1,000 edges, 2-second diagram budget.
Exceeding any limit stops that render and provides labelled source/error, leaving queue/status/cancel controls responsive.
Do not claim a worker is safely terminated unless the actual implementation proves cancellation/resource isolation.

The additive [native Mermaid implementation](../src/Kora/Diagrams/MermaidRenderer.cs)
uses a finite, bundled C# grammar/layout and a strict output allowlist, not a
JavaScript engine or document-selected plugin. The [profile guide](../docs/diagrams.md)
defines its supported flowchart/sequence/class subset and explicit render/cancel
interaction. It attaches privately to admitted Details without changing the
shared Markdown/highlighting or source/copy/Find policies. The product owner
admitted `native-mermaid-v1` as ordinary bounded passive presentation on 2026-12-06;
the default Details path renders supported diagrams only after the explicit
action ([ordinary admission](Acceptance_Criteria.md#ordinary-capability-admission---d13)).
Installed keyboard/screen-reader/theme/DPI and RC qualification remain separate.
Exact complete source and truthful unsupported/unavailable fallback remain
usable. Cancellation retains worker ownership until actual join, and retirement
fences late output ([behavioral tests](../tests/Kora.Windows.IntegrationTests/DiagramTests.cs)).

### Other Extensions

Math notation, footnotes, definition lists, and richer diagram types are candidates, not automatically enabled features.
Kora owns profile negotiation, admission, renderer dispatch, policy, and fallback.
First-party rendering modules may supply optional implementations; third-party executable renderers require the same executable containment/integrity gate as other extensions.
Do not load JavaScript/CSS/plugins from a document, user skill, CDN, or arbitrary package URL.
A skill can emit typed Markdown/HTML data, never install a renderer or choose weaker renderer permissions.
Unknown extensions show source and a capability explanation; no silent dependency fetch.

## Typed Presentation Contract

The host accepts bounded immutable items with session, task/response, item,
revision, content-origin, sensitivity, kind, content/source reference,
provenance, digest, supported profile, optional host-resolved code language,
and admitted finite-asset references.
Kinds include plain text, Markdown, static HTML snapshot, read-only script/diff source, and approved browser destination.
Every item also carries session identity and an immutable history/artifact reference so delayed output cannot replace another session's selected interaction.
The contract reports admission and rendering state separately: resolving,
admitted, rendering, rendered, fallback, unavailable, cancelled, and failed.
Fallback preserves the item identity and explains which profile feature or
capability was unavailable. Cancellation and stale generation are not failure
or successful rendering.
Script/source viewers show exact bytes/digest and provenance; no automatic Run button or execution triggered by expansion.
The host chooses surfaces and validates capabilities; model hints cannot force topmost windows, auto-open links, grant network access, or dismiss approval panels.
An arbitrary HTML "Approve" button is inert content, not a real approval.
Native chrome stays outside content so pages cannot cover or replace trust indicators.
Generated summaries/captions inherit source restrictions; viewing content is not permission to send it to another destination.

Core owns portable presentation kinds, origins, identities, and validation.
Application owns admission orchestration, immutable viewer state, generation
cancellation, native action requests, and access revalidation. The Avalonia
desktop layer owns native Markdown/source controls and the shared native content shell.
Windows owns any WebView/browser integration, profile/process lifecycle, and
OS session/lock behavior, including the platform clipboard adapter. A renderer
receives already admitted content and
cannot resolve arbitrary paths, query grants, dispatch tools, or select a
weaker profile.

Retained ordinary local host observations use the distinct `RetainedLocalObservation` origin, plain-text native rendering and exact owning conversation/item/revision admission ([typed admission](../src/Kora.Core/Presentation/AdmittedDetailContent.cs)).
The pane names the tool and original observation time, not current truth; duplicate titles cannot replace an exact host item ([exact resolver](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs)).
Copy and final-document interaction authority remain unavailable ([reader policy](../src/Kora.Application/Presentation/DetailViewerState.cs)).

The existing conversation rows expose one deliberate named link per permitted observation ([native links](../src/Kora/SessionInteractionView.axaml)).
Typed or current-name activated `open observed result <presented name>` selects only foreground host-presented choices ([foreground owner](../src/Kora/SessionsWindowController.cs)).
An ambiguous tool title requires the full message/result name or a native choice ([exact choice](../src/Kora/SessionsViewModel.Observations.cs)).
Generic Yes is not an observation command ([command policy](../src/Kora.Core/Commands/WorkspaceSurfaceCommand.cs)).

Admission and rendering use the layer's versioned activity sources with stable
operation names and truthful terminal status. Safe tags can include host-owned
session/task/item/revision IDs, origin/profile, renderer kind, bounded content
size, generation, fallback reason, and outcome; never content, titles, local
paths, URLs with query data, or rendered model text. Rendering diagnostics are
not security-audit authority. Consequential native operations reached from the
shell, such as browser navigation, export, skill enablement, or grant mutation,
use their owning validated workflow and audit contract.

Viewer close, item replacement, access revocation, Windows lock, and application
shutdown cancel outstanding generations and deterministically dispose owned
streams, temporary snapshots, browser controllers/profiles, timers, and
subscriptions. A renderer crash or failed disposal reports the capability as
degraded and cannot leave an invisible browser process with continued content
or network access.
Hiding the pane through Hide details, session switching or compact collapse must
stop owned browser activity or dispose the browser.
Returning never silently reissues navigation/network requests; renewed browsing
uses current admission. Merely keeping the primary window open is not authority
for a hidden page to keep running.

## Voice Settings and Navigation

Delivered caption options use [User Configuration](User_Configuration.md):

| ID | Default / choices | Exact example after current activation name |
|---|---|---|
| `settings.responses.presentation.speech-text` | Off / CurrentUtterance / CurrentSentence (alignment unavailable without exact-profile qualification) | `set settings.responses.presentation.speech-text to CurrentUtterance` |
| `settings.responses.presentation.speech-text-dismissal-delay` | 5 seconds; canonical integer 0-30 | `set settings.responses.presentation.speech-text-dismissal-delay to 10` |
| `settings.responses.presentation.speech-text-placement` | BottomRight / BottomLeft / TopRight / TopLeft; primary working area | `set settings.responses.presentation.speech-text-placement to TopLeft` |
| `settings.responses.presentation.speech-text-pin` | false / true; current observed caption only, run-only | `set settings.responses.presentation.speech-text-pin to true` |

All also have exact get/status/reset and `list speech text settings` discovery.

### Bounded natural speech-caption commands

Original typed input and current-name activated voice accept only the following whole utterances, case-insensitively, with an optional current assistant-name prefix. They map to the existing exact commands, not model inference; all phrases are included in recognition discovery and the configuration syntax help ([parser](../src/Kora.Application/Configuration/SpeechTextCommand.cs)).

| Whole utterance | Existing action and scope |
|---|---|
| `turn on speech captions`, `show speech captions`, `show speech text`, `show the words you're saying` | Save device-local `CurrentUtterance`; this is persistent opt-in, not immediate display or replay |
| `show the current sentence` | Save device-local `CurrentSentence`; actual sentence captions still require qualified source alignment, with no fabricated progress or utterance fallback |
| `turn off speech captions`, `hide speech captions`, `hide speech text` | Save device-local `Off`; this is persistent opt-out, not one-shot hiding |
| `list speech caption settings`, `inspect speech caption settings`, `status speech captions` | Inspect existing saved/effective settings and recovery |
| `reset speech captions` | Save `Off` only; preserve placement and dismissal delay |
| `get/status/reset speech caption placement` | Inspect or reset only placement |
| `get/status/reset speech caption dismissal delay` | Inspect or reset only dismissal delay |
| `put speech captions in the bottom-right/bottom-left/top-right/top-left` | Save one of the four existing working-area corners; no automatic display selection |
| `keep speech text visible for <seconds> seconds` | Save exact integer 0-30 using canonical numerals or English number words zero through thirty; use `1 second` / `one second`; twenty-one through twenty-nine accept either one hyphen or one space |
| `pin current speech caption`, `unpin current speech caption` | Run-only pin/unpin of the eligible host-owned current caption; never a content selector |

The table abbreviates alternatives with `/`; a command contains one complete alternative. Unknown settings, trailing clauses, unlisted number words, noncanonical/out-of-range/fractional delays, incorrect singular/plural units and vague `pin that text`/`unpin that text` clarify rather than falling through to inference or approval/question handling. Embedded or quoted instructions do not match ([grammar tests](../tests/Kora.Application.UnitTests/Configuration/NaturalSpeechCaptionCommandTests.cs)).

Aliases retain original input origin, saved-preference confirmation, session/generation/choice identity, ownership/privacy/call admission and typed audit/atomic/readback outcomes. Configuration does not speak, stop listening or change response mode; options do not opt in. Pinning uses the existing observed playback identity and never restores retired speech ([execution](../src/Kora.Application/ViewModels/MainViewModel.SpeechText.cs), [configuration service](../src/Kora.Application/Configuration/SpeechTextConfigurationService.cs)).

New speech, replacement, cancellation/failure, call/privacy/source/voice-generation changes and late callbacks retain the existing retirement rules. Activated input still uses the existing capture/interruption lifecycle; a caption retired by that lifecycle cannot be pinned afterward. No new playback, capture, re-reading, arbitrary response targeting, model/external-content authority or display-choice route is added ([caption lifetime](../src/Kora.Application/Voice/SpeechCaption.cs), [consumer tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.NaturalSpeechCaptions.cs)).

This is bounded Implementation command parity only. Installed-native/accessibility/display/DPI, hardware/acoustic/provider and Enablement/RC qualification remain separate; deterministic tests do not qualify those capabilities ([delivery policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

### Bounded native reader text scale

Appearance persistence runs off the dispatcher. During a known in-process save, new reader admission remains unavailable; existing Evidence content retains only its last confirmed typography and current private-content admission ([Evidence](../src/Kora/EvidenceWindow.axaml.cs)).

Captions temporarily hide until confirmation and independent source eligibility, without resetting retirement/failure state ([captions](../src/Kora/SpeechCaptionWindowController.cs)).

The delivered native reader preference is `settings.appearance.theme-and-reading.reader-text-scale`: an absolute integer percentage, default **100**, inclusive **75–200**. It uses the appearance registry, exact `get`/`status`/`set`/`reset` and `list appearance settings`, and the native Settings Appearance editor ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs), [ID parser](../src/Kora.Application/Configuration/AppearanceCommand.cs)).

Delivered natural exact commands are `use dark mode`, `use light mode`, `use system theme`, `get/status reader text scale`, `reset reader text scale`, and `set reader text scale to <integer> percent`.
Original typed input or current-name-prefixed activated voice uses the same admitted appearance executor, not model interpretation
([grammar](../src/Kora.Application/Configuration/NaturalAppearanceCommand.cs), [executor](../src/Kora.Application/ViewModels/MainViewModel.Appearance.cs)).

`increase/decrease reader text scale by <positive integer> percentage points` reads fresh confirmed service state at execution and uses checked arithmetic plus registry validation.
The existing revision-bound proposal refuses concurrent changes rather than overwriting or recalculating. No clamp, guessed value, selected-window inference or new policy layer is introduced
([proposal](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs), [exact examples](../docs/commands-settings-tasks.md#natural-exact-app-theme-and-native-reader-text-scale)).

**App text size** scales all Kora-rendered text in open and new windows. The [desktop palette](../src/Kora/DesktopTypography.cs) derives fonts and line heights from the original 100% values, never from a previous scale. This includes navigation, headings, input and placeholder text, previews, dialogs, menus, tooltips, buttons, status, consent and search. Compact and full [chat](../src/Kora/ChatMarkdownBlock.cs) share the percentage, including built-in replies (13 at 100%), Markdown, code and tables. Admitted [readers](../src/Kora/NativeReaderTypography.cs), [Evidence](../src/Kora/EvidenceView.axaml.cs) and [captions](../src/Kora/SpeechCaptionWindow.axaml.cs) retain their own single application of that percentage and their existing admission checks.

Trusted controls and provenance remain separate from content and scroll independently when needed. This does not zoom windows, icons or images. Immutable source strings/bytes, search offsets and citations are not rewritten; content access, copy/export, caption enablement, call policy, permissions and persistence consent remain separate ([detail shell](../src/Kora/DetailWindow.axaml), [file reader](../src/Kora/LocalFilePreviewView.cs), [clipboard reader](../src/Kora/ClipboardPreviewView.cs)).

The preference is device-local atomic state under application data paths, with strict integer validation and pending evidence until exact readback and successful audit. Malformed, unknown, externally changed or unconfirmed evidence fails explicitly; it is not silently treated as 100. Existing preference files/migrations remain unchanged ([store](../src/Kora.Application/Configuration/LocalReaderTextScalePreferences.cs), [workflow](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs)).

Windows-owned chrome, external applications and text embedded in image pixels are outside Kora typography. Caption scaling preserves exact text, response/playback/generation/segment identity, native geometry/display selection, original pin/dismissal lifetime and retirement. Preference/privacy/source/call/window closure, replacement, interruption, failure/cancellation and late callbacks clear stale scaled content. Deterministic headless checks do not qualify installed accessibility, real hardware, Windows DPI/display or assistive technology.

The broader proposed registry includes:

| Preference | Default / choices | Example after "Kora" |
|---|---|---|
| Speech text | CurrentSentence exact controls and natural alias are delivered but alignment is unqualified; word highlighting also remains unqualified | "Show the current sentence" ([delivered alias](#bounded-natural-speech-caption-commands)) |
| Speech-text dismissal | Exact number words zero through thirty and canonical integer 0-30 commands are [delivered above](#bounded-natural-speech-caption-commands) | "Keep speech text visible for ten seconds" |
| Caption placement | Arbitrary placement and voice display selection remain proposed; four corner aliases are [delivered above](#bounded-natural-speech-caption-commands) | "Put speech text on another display" (proposed) |
| Text scale | 100%; 75-200% | "Make result text twenty percent larger" |
| Detailed result opening | Offer (default) / Open automatically / Link only | "Always open detailed results" |
| Browser target | Embedded when verified; external only by explicit selection | "Use my default browser for websites" |
| Markdown mode | [Bounded final-answer default implemented](#reviewed-future-final-answer-markdown-default): Rendered / Source; broader reader defaults and natural aliases remain proposed | `set settings.responses.presentation.markdown-display to Source`; "Show Markdown source by default" remains proposed |
| Mermaid | Bounded native profile available through explicit Render; source alternative always available; broader commands remain proposed | "Show Mermaid diagrams as source" (proposed) |

Broader proposed content commands include "show the full answer", "show this page", "preview that HTML", "show the source", "show the diagram", "zoom in", "go back", and "close the content viewer". `hide speech text` is a delivered persistent opt-out; caption pinning requires the explicit current-caption phrases above, never "pin that text" or "unpin that text" ([parser](../src/Kora.Application/Configuration/SpeechTextCommand.cs)).
Remote assets remain blocked by default; "load the images for this page" initiates an exact reviewed asset operation, not a blanket setting or approval for future documents.
Ambiguous "that" or multiple viewer targets requires clarification.
Scrolling/diagram zoom/navigation operate on displayed content only; they cannot automate page forms or execute webpage instructions.
An optional text overlay never hides mandatory approval/error UI.

## Reviewed future final-answer Markdown default

The bounded device-local preference uses Rendered (legacy missing-file default) or Source only for NEW host-admitted finalized-answer/retained-assistant Markdown Details. Native Settings and exact original typed/current-name activated get/status/set/reset/review/confirm/cancel share one host reviewed writer, original channel/effect admission, required audit, shared atomic store and exact readback. Set/reset review saves nothing; confirmation is separate and expires after 60 seconds ([control](../src/Kora.Application/Configuration/MarkdownDisplayConfigurationService.cs), [domain](../src/Kora.Core/Presentation/MarkdownDisplayPreference.cs)).

At each new eligible viewer boundary, an immutable confirmed mode is obtained asynchronously before native publication. Source/privacy/native ownership and generation are revalidated after the await. Preference failure is explicit and distinct from renderer source fallback; missing production composition, malformed/pending/unknown or externally changed state is not Rendered. Already-open exact viewers keep their chosen mode and Find position; saving never opens a result or changes active readers ([both native readers](../src/Kora/DetailWindowController.cs)).

Embedded help, original USER/history/context-envelope readers, raw file previews, plain text, HTML, Mermaid and browser renderers are excluded. The preference grants no content access, source consent, clipboard/export/link authority or renderer/provider qualification; model text cannot select it or self-classify Markdown. Existing sourceFallback identity and every source/retention/privacy gate remain authoritative. Broader natural preference phrases remain proposed, not model fallbacks ([user settings](../docs/settings-appearance-and-voice.md#future-final-answer-markdown-details), [exact grammar](../docs/commands-settings-tasks.md#future-final-answer-markdown-display-default)).

## Delivery and Proof

Slice A includes optional speech text and bounded basic Markdown detail.
Bounded native Mermaid/static HTML follow ordinary passive admission with unchanged format, source, privacy and lifecycle gates; rich clipboard qualification remains separate. Embedded browsing and active/generated web content still require their own isolation/network/lifecycle proof, not generic browser automation ([ordinary admission](Acceptance_Criteria.md#ordinary-capability-admission---d13)).
Basic text remains available if a rich renderer is missing; labelled fallback does not masquerade as successful rich rendering.
Delivery includes required renderer assets; runtime setup can offer only protected compatible browser-engine requirements with normal setup consent.
No cloud renderer/CDN is required for local Markdown/diagrams.
Presentation preferences do not change durable session retention, context-use eligibility, or authorize modification of Kora implementation.
