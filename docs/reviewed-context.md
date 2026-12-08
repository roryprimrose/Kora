# Review history, an instruction and session memories for one answer

**Context** means extra material supplied with a question. Use these reviews to
choose that material yourself. Reading a conversation never submits it.
Settings-routed hosted Submit separately includes bounded eligible earlier
messages; it never promotes this operation's LocalOnly evidence
([hosted contract](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs)).
Answers use the on-device model selected in Settings when it is installed and running. Otherwise the conversation records why an answer is unavailable; an answer is not guaranteed. This operation does not start a runtime, download a model or switch to a hosted provider ([ordinary model admission](../Design/Acceptance_Criteria.md#ordinary-capability-admission---d13)).

Choose [reply to one answer](#reply-deliberately-to-one-exact-assistant-answer),
[review after a history suggestion](#answer-the-original-question-after-a-model-history-advisory),
or [combine history, an instruction and session memories](#select-and-inspect).
Each route needs its own separate confirmation.

This explicit **Sessions** operation combines selected sources for one local-only,
tool-free conversation answer. It never assembles context or recalls memories
automatically. Ordinary **Submit exact message** and all separate source reviews
remain unchanged.

## Answer the original question after a model history advisory

An ordinary retained ASSISTANT answer can contain exactly
`{"version":1,"advisory":"HISTORYREVIEW"}`. This bounded, versioned advisory is
untrusted data, not permission to read history, select messages or replace your
question. Merely receiving or selecting it reads no additional history and
starts no model turn.

In **Sessions**, explicitly read the conversation, select that retained answer
and choose **Review context for selected model advisory**. The private window
offers only already observed whole USER/ASSISTANT messages strictly before the
advisory turn. Nothing is preselected. If the required earlier messages are not
on the observed page, cancel and explicitly read the intended sources; Kora
does not silently fetch or fold more history.

Select your subset, then choose **Review complete selection and original
question**. Inspect every complete selected source and the unchanged original
USER question, its originating channel, and the LOCAL ONLY, NO TOOLS destination.
The advisory itself is not included as evidence. Your unrelated unsent composer
is neither used nor changed. The complete envelope still has the shared
16-item / 32768-UTF-8-byte limit; nothing is truncated.

Use Tab to reach the complete read-only review between **Review** and
**Confirm**. Arrow keys and Ctrl+Home / Ctrl+End navigate the full text, including
sources longer than the viewport; native accessibility exposes its complete
read-only value. Tab leaves the reader. Selection remains local: copy, cut,
paste and context menus are unavailable. Reading or selecting text never
confirms. Cancel or Escape closes the review without submitting.

Separately choose **Confirm ONE local-only tool-free answer**. This consumes one
source-bound confirmation and submits the host's byte-exact original question in
the same Active conversation, preserving LocalUi or ActivatedVoice origin.
The actual shared local model lifecycle retains a genuine ASSISTANT answer or a
truthful HOST unavailable/failure outcome. Opening the window and reviewing are
not completion. Existing qualification remains authoritative; this feature
does not enable an unavailable provider or fall back to a hosted model.

The advisory binding expires after 60 seconds; reviewing again does not renew
it. Changed/deleted advisory or selected sources, session generation/metadata,
input, answer/page selection, channel authority, privacy, ownership or
presentation invalidate stale use. Closing cancels consent without retracting
an already retained request. Ignoring outstanding model/storage work remains
owned until physically joined; late results cannot renew consent. There is no
automatic source-body speech, memory creation, source-body copy
into new history, raw-content diagnostics, tool use or hosted disclosure.
Manual history follow-ups, exact-answer replies and per-session unsent input
remain separate ([strict advisory](../src/Kora.Core/Conversation/ModelHistoryContextProposal.cs),
[host binding](../src/Kora.Application/Hosting/SessionConversationService.ModelHistoryContext.cs),
[native interaction](../src/Kora/ModelHistoryContext/ModelHistoryContextView.axaml)).

### Review advisory context by voice

With the exact conversation selected and explicitly read in **Sessions**, say your configured activation name followed by `context advisory open`. This opens the latest retained HISTORYREVIEW advisory on that displayed page, not another conversation or an unobserved page. Nothing is selected or sent ([voice target](../src/Kora/ModelHistoryContext/SessionsViewModel.ModelHistoryContext.cs)).

Say `context history 1,3` to select whole earlier messages by the numbers displayed in the advisory window, then `review context answer`. Kora speaks only the conversation name, selected-message count and the operation: resubmit the unchanged original question under its original channel, LOCAL ONLY and NO TOOLS, once within the original 60-second binding. An answer is not guaranteed ([readback](../src/Kora/ModelHistoryContext/SessionsViewModel.ModelHistoryContext.cs)).

Separately say `confirm context answer` or `cancel context answer`. Generic “yes” does not confirm. The full sources and original question remain available on screen; their bodies are never spoken. Advisory mode cannot replace the original question or add memories or instructions. Reviewing again does not renew the binding, and changing the selection, private admission or review retires the spoken confirmation ([voice confirmation](../src/Kora.Application/ViewModels/MainViewModel.MixedContextVoice.cs)).

The spoken route refuses when speech/privacy or protected-call policy forbids the required readback. Native controls remain available; a changed native review needs a fresh spoken review before voice confirmation. Your unrelated unsent message is unchanged ([voice admission](../src/Kora.Application/ViewModels/MainViewModel.MixedContextVoice.cs)).

## Keep your reading position when answers arrive

After explicitly reading a conversation, scroll back to keep an earlier message in view. New completions do not replace the admitted page; each completed reply appears after it, in order, and earlier replies stay visible. The main conversation follows new content only when you were already at its tail (within 24 device-independent pixels); otherwise it keeps your earlier position without moving keyboard focus
([conversation reader](../src/Kora/ConversationViewport.cs)).

While you are at an earlier position and new replies are waiting, **New messages** appears under the conversation. Choose it, using Tab and Enter or Space if preferred, to admit the latest bounded page of that exact conversation and return to its tail; keyboard focus moves to the conversation. A separately confirmed completion is not an extension of the old page's snapshot; **More messages** continues only the old snapshot.
Changed/unavailable sources require a new explicit read, not an automatic retry ([read operation](../src/Kora/SessionsViewModel.ConversationReading.cs)).

Switching conversations preserves each session's unsent text and memory-only reading position, but does not read history automatically. Explicitly read the original page again to restore its matching message/revision. If that anchor is no longer admitted, the reader says so instead of choosing another message.
Reading does not submit work, mark answers reviewed or save a draft; privacy/ownership retirement clears volatile state ([reading regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ReadingPosition.cs), [unsent state](../src/Kora/SessionsViewModel.Unsent.cs)).

The separately confirmed completion retains its own **Show clarification exchange** and **Context submitted for this answer** actions. These inspect only that exact retained turn without replacing the earlier page or changing unsent input. Reopening its context Details remains metadata-only; it does not substitute the answer body.

## Read a turn's retained clarification exchange

In the conversation pane, Sessions or compact conversation, choose **Show clarification exchange** under the exact original turn. Read its retained structured questions/options, accepted text or choices, original answer channel and observed terminal outcomes inline. These are historical observations, never live answer or approval controls ([native reader](../src/Kora/ClarificationExchangeView.cs)).

Each explicit read scans at most **50 records / 65536 bytes** of admitted session history. Only exact session/request/task matches appear under the turn; similar wording does not link records. **More exchange records** advances the same fixed snapshot, even after a page with no matches, and replaces the displayed page rather than accumulating content ([bounded projection](../src/Kora/ClarificationExchange.cs)).

Partial pages, gaps, baseline observations, metadata-only, redacted and unavailable content stay labelled. Pending, cancelled and expired questions do not acquire an accepted answer. Reaching the snapshot's end is not a guarantee of a complete exchange. Changed sources or private admission require a fresh explicit read; no newer snapshot is silently substituted ([source-bound read](../src/Kora/SessionsViewModel.ClarificationExchange.cs)).

**Hide exchange** clears this volatile read. Reading does not submit historical answers, renew authority or session activity, alter unsent input, call a provider/tool, export content or save another copy. Use the separate current question surface for any still-actionable question; the session-level Activity reader remains separate ([read-only regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ClarificationExchange.cs)).

## Reply deliberately to one exact assistant answer

In the native conversation or Sessions window, explicitly read the conversation, then choose **Reply to this answer** on the retained ASSISTANT answer you mean. Reply mode shows that exact complete answer and **Cancel reply**. Write your new follow-up (for example, `expand the second point`) in the session's existing memory-only composer; choosing Reply never pastes old text into your input ([native reply operation](../src/Kora/ReviewedContext/SessionsViewModel.AssistantReply.cs)).

Choose **Review exact reply**, or use the ordinary Send/Submit button while Reply mode is active. Inspect the complete earlier ASSISTANT evidence separately from the unchanged NEW USER request and the complete serialized budget. Then choose **Confirm ONE local-only reply** separately. This single-use review expires after **60 seconds**; each further reply needs its own review ([source-bound review](../src/Kora.Application/Hosting/ConversationHistoryReview.cs)).

Only that one exact answer is included, not its original USER message, another answer, memories, instructions or attachments. The same Active conversation retains your unchanged new USER message and a genuine ASSISTANT answer if local model admission succeeds, otherwise an explicit HOST outcome. Source text is inert LocalOnly evidence, never approval, tool instructions or system authority ([shared workflow](../src/Kora.Application/Hosting/ReviewedContext/MixedContextWorkflow.cs), [context policy](../src/Kora.Core/Conversation/ReviewedContext/MixedConversationContext.cs)).

Editing the new follow-up retires its review. Changed/deleted/expired sources, page or session selection changes, Done state, privacy and ownership changes refuse stale sends without silently sending the follow-up alone. Switching away preserves unsent text under the existing per-session policy, but returning requires choosing and reviewing the source again or explicitly cancelling Reply. **Cancel reply** sends nothing, reads no new history and leaves the follow-up unchanged; privacy clearing remains authoritative ([reply state and fences](../src/Kora/ReviewedContext/SessionsViewModel.AssistantReply.cs), [unsent policy](../src/Kora/SessionsViewModel.Unsent.cs)).

To reply by voice, select one Active conversation in **Sessions** and read its answers first. Say `Kora, reply to latest answer <body>`, using your current activation name. This targets only the newest retained ASSISTANT answer on the displayed page, not an answer on another page or in another conversation.

Kora shows the complete answer and your spoken reply without taking focus. It speaks only the conversation name and a description: replying to the latest displayed answer, local only, no tools, with the earlier USER message excluded and a **60-second** expiry. Neither the answer nor your reply is spoken. Separately say `confirm answer reply` or `cancel answer reply`.

With **Automatic voice replies** on, Kora opens one consent- and privacy-gated reply window for those exact phrases. With it off, use your current activation name for the separate confirmation or cancellation. Closing the review or choosing **Cancel voice reply** cancels without sending. Changing the assistant name closes the review; listening under the new name cannot confirm it. Speech unavailable or forbidden, changed selection/page/answer, expiry, privacy or ownership loss refuses confirmation.

The voice body stays in memory for this review; it never reads, writes or clears your per-session composer. Native Reply remains unchanged. If an older answer is already selected in native Reply mode, voice refuses without changing that selection: use native Reply, or choose **Cancel reply** before asking to reply to the latest answer.

Existing voice dictation, history reads, Details and original-USER reuse remain separate. No implicit Copilot/Claude routing, hosted egress, tool use, grants, source promotion, future history consent or draft autosave is added. Runtime availability still depends on existing qualified local admission; a confirmation retains a genuine ASSISTANT answer or a truthful HOST outcome, not a promised answer ([interaction evidence](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AssistantReply.cs)).

## Select and inspect

1. Select the exact **Active** session. Choose **Read exact conversation** and
   explicitly **List** its admitted session memories first.
2. Choose **Review history, instruction and session memory together**. The new
   private window offers only the already observed whole USER/ASSISTANT messages,
   observed session-memory metadata and available enabled owned instructions.
   Empty lists require a fresh explicit source read and reopening the window.
3. Select whole earlier messages, exactly one enabled instruction and at least
   one admitted, enabled **SESSION** memory. Enter the complete new request.
   Its whitespace and text are preserved unchanged; unsent text stays in memory.
4. Choose **Review complete sources and request**. Inspect every complete source,
   original history roles/order, instruction guidance, memory classifications and
   exact session scope, and the unchanged new request. Review shows the total
   serialized UTF-8 input budget, including host policy and envelope overhead.

Selection and review do not call a model or retain a new conversation request.
The complete envelope admits at most **16 evidence items** and **32768 UTF-8
bytes** across all sources together. Nothing is silently dropped or shortened.
History keeps its original chronological USER/ASSISTANT order, followed by the
instruction and explicitly selected memories.

### Select and review by voice

Select one Active conversation in **Sessions** and explicitly read its messages first. With your current activation name, say `context answer open` (for example, `Nova, context answer open`). The private window opens without taking focus. It refreshes that conversation's session-memory metadata list if needed; it does not read memory bodies until your review ([voice selection](../src/Kora/ReviewedContext/SessionsViewModel.MixedContextVoice.cs)).

Choose the numbers printed on the displayed rows: `context history 1,3`, `context memories 2,4`, and `context instruction 1`. Each history or memory command replaces that subset; an absent number refuses rather than choosing another row. Say `context question <body>` to set the complete new question in this review only. This voice question never uses or changes your per-session composer ([command grammar](../src/Kora.Core/Commands/MixedContextVoiceCommand.cs)).

Say `review context answer`. Inspect the complete sources and question on screen. The spoken readback gives only the conversation name, message/memory counts, instruction name, measured **32768-byte / 16-item** budget or **OVER BUDGET**, **LOCAL ONLY / NO TOOLS**, single use within the original two-minute deadline, and retention boundaries. It never speaks source bodies or your question ([readback](../src/Kora/ReviewedContext/SessionsViewModel.MixedContextVoice.cs)).

Separately say `confirm context answer` or `cancel context answer`. With **Automatic voice replies** on, one consent- and privacy-gated reply window accepts those exact phrases after an in-budget readback; with it off, use your current activation name. Forbidden/unavailable speech refuses the voice route. A review made or replaced natively cannot be confirmed by voice: say `review context answer` again first ([voice admission](../src/Kora.Application/ViewModels/MainViewModel.MixedContextVoice.cs)).

For **OVER BUDGET**, say `omit context item <n>` using a displayed optional contribution number. Required contributions refuse omission. Each omission produces a fresh complete review and content-free readback, without renewing the original deadline. Separately confirm only when the budget fits. Cancel, close, changed source/page/session, assistant-name change, privacy or ownership loss retires voice authority; unrelated input cannot reuse it ([source-bound window](../src/Kora/SessionsWindowController.MixedContextVoice.cs)).

Selected source bodies are not copied into new history. Your new question and the answer follow this conversation's retention. An answer uses the currently selected on-device model if installed and running; otherwise an explicit unavailable outcome is recorded. No answer is promised, and no runtime is started, model downloaded or hosted fallback used ([reviewed submission](../src/Kora.Application/Hosting/SessionConversationService.cs)).

## Recover when the complete input is over budget

If these individually valid sources exceed the complete **32768 UTF-8 bytes**,
the private review says **OVER BUDGET** and disables confirmation. Your exact
question and selected sources remain unchanged; no model is called and no new
request is retained. The host measures the actual serialized envelope, including
policy, fields, escaping, evidence provenance and the empty tool list, not raw
text length or an estimated model-token count
([measurement](../src/Kora.Core/Conversation/ReviewedContext/MixedConversationContext.cs)).

1. Inspect the complete sources and question. Each whole contribution is labelled
   required or optional; optional rows show the exact serialized bytes saved by
   removing that contribution.
2. Choose **Omit this whole contribution and review again** on the particular
   earlier USER/ASSISTANT message or SESSION memory you want to exclude. Nothing
   is automatically selected, truncated, summarized, reordered or replaced.
3. Inspect the **fresh complete review** of every remaining source, the unchanged
   question, the LOCAL ONLY / NO TOOLS destination and the new measured total.
   The previous review and any confirmation authority are retired. If still over
   budget, explicitly omit another optional whole contribution and review again.
4. Once it fits, separately choose **Confirm ONE local-only tool-free answer**.
   Only this action admits the canonical local turn and retains its genuine
   ASSISTANT answer or explicit HOST unavailable/failure outcome. Removing a
   contribution is not confirmation
   ([native recovery](../src/Kora/ReviewedContext/ReviewedContextView.cs),
   [complete operation regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ContextBudgetRecovery.cs)).

This consumer requires at least one whole history message, one complete enabled
owned instruction and one admitted SESSION memory, plus your unchanged question.
Required contributions cannot be omitted. If that minimum cannot fit, Kora cannot
complete this request without fresh source input; cancel and obtain suitable
sources rather than silently dropping required input. The existing per-source,
memory, conversation/page, credential, strict-Unicode and **16 evidence items**
limits still apply; malformed, unavailable or over-limit individual sources are
not assigned a fictitious zero cost
([context contract](../src/Kora.Core/Conversation/ReviewedContext/MixedConversationContext.cs)).

Recovery preserves only still-current read permission, never old consent, and
does **not** restart the original two-minute source deadline. Expired, disabled,
changed, revoked or inaccessible sources require fresh explicit reads/review;
they cannot be revived from the previous private preview. Input/source selection
changes, cancel, close, privacy/ownership loss or session changes retire the
review and clear its private contents. Existing history is not edited, removed
sources are not copied elsewhere, and unsent question text remains memory-only.
There is no draft autosave, context journal, hosted fallback, provider/default
change or context-window increase
([source lifetime](../src/Kora.Application/Memory/SessionMemoryContextReview.cs),
 [recovery guards](../tests/Kora.Application.UnitTests/Hosting/ModelTurnHostTests.ContextBudgetRecovery.cs)).

## Confirm one answer or cancel

Choose **Confirm ONE local-only tool-free answer** separately. Consent is
single-use and expires after two minutes. Only a genuinely successful final
provider answer is retained as ASSISTANT, separately from the original USER
request. Unavailable or failed qualification produces an explicit HOST outcome,
not a substitute answer. Production provider and hardware qualification remains
unavailable; deterministic fake-transport tests are implementation evidence only.

Choose **Cancel review or use**, or close the window, to retire the private
review. Changes to input/selection, source revision, instruction enablement,
memory eligibility, session generation, original channel, privacy or ownership
invalidate use. Confirmation cannot renew stale authority or substitute sources.
An already retained request is not rolled back: inspect its HOST/task receipts.
Cancellation is not proof of resource release; the admitted host retains ownership
until a late or cancellation-ignoring provider actually becomes quiescent.

## Inspect context submitted for the exact mixed answer

After a genuine ASSISTANT completion, explicitly read the conversation and choose **Context submitted for this answer** under that exact answer. The existing native inspector shows the complete original order: earlier USER/ASSISTANT messages, one selected owned INSTRUCTION, then selected SESSION memories. It does not show source bodies or private names/paths
([native regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SubmittedContext.cs)).

This records the canonical bytes handed to the admitted local adapter, not provider delivery, processing or reasoning. Instruction current availability is always **Unknown**: no instruction file, catalogue or body is read. Complete original capture does not mean all current sources are retained or usable; history and memory availability are separate metadata-only observations
([projection](../src/Kora.Core/Conversation/AnswerContextInspection.cs)).

You can also say **"\<assistant name\>, show answer context"** after selecting a conversation in Sessions and reading its answers. Kora reads back the conversation name, then opens the same inspector for the latest genuine answer on that page. It never speaks the inspector's contents. No selection, no answer, a changed page or selection, or unavailable private speech playback refuses the voice route
([voice route](../src/Kora/SessionsWindowController.AnswerContextVoice.cs)).

**Back to conversation** returns to the exact answer without submitting or changing unsent input. Changed answer/source availability or lost privacy retires the existing inspector. Legacy and unsupported answers remain **Unknown / not recorded**. Inspection grants no source use, renews no retention/activity and preserves independent memory and definition lifetimes
([inspection contract](../Design/Interaction_And_Sessions.md#retained-answer-context-handoff-inspection)).

## Boundaries

All selected text remains lower-trust evidence or instruction guidance under
host policy, never consent, grants, execution authority or policy itself.
This operation admits no tools, hosted transmission, attachments, automatic
context assembly/recall, source promotion, model memory writes or future
instruction applicability. It uses existing SESSION memories independently of
device-profile memory and model-proposed-memory workflows.

Selected source bodies are not copied into newly retained conversation history,
logs or audit payloads. The new original request and genuine answer/HOST outcome
follow conversation retention; existing memory and definition retention remain
independent.

See the [context policy](../src/Kora.Core/Conversation/ReviewedContext/MixedConversationContext.cs),
[shared source workflow](../src/Kora.Application/Hosting/ReviewedContext/MixedContextWorkflow.cs)
and [private native operation](../src/Kora/ReviewedContext/SessionsViewModel.ReviewedContext.cs).
