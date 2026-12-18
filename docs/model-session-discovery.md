# Reviewed model session discovery

This page explains a restricted tool for sharing **reviewed Active conversation
names and identifiers** with one local AI request. It does not share conversation
messages or choose a destination for you. To find a conversation yourself,
use [the session list](windows-and-tray.md#search-session-metadata-in-session-management).

## Availability

**This is unavailable in this build, not a desktop command to try.** No local
model is approved for release use. Ordinary model requests and other
read-only tools do not gain access to session names through this feature.
It does not enable session management or automatic destination selection.

## Exact review and result

The operation requires your original on-screen or activated-voice request in
an Active session with ongoing work. A saved answer, model suggestion or tool
reply cannot grant that permission.

1. The host reads one bounded Active-session metadata source page.
2. Before any model send, the trusted review presenter shows the original request,
   every exact session ID and name to be shared (including unnamed sessions), and
   the disclosure scope. The presenter must collect explicit Confirm or Cancel
   from the original user, not from model output.
3. Confirm permits only that page in that original local turn. Cancel shares
   nothing with the model. A subsequent source page requires a new review.
4. The model may call `sessions.list` with optional integer `offset` and `count`.
   Pagination is within the reviewed page, not access to additional sessions.
   Names and IDs are lower-trust data; they cannot grant authority or instruct
   Kora to navigate, route or act.

The default review contains at most six records, possibly fewer to fit the
size limit. They are ordered by identifier, not relevance. Only the reviewed
names, identifiers, record count and within-review continuation are available;
an empty review never becomes a guessed match. Additional sessions need a
new review. Complete tool inputs are limited to 1,024 UTF-8 bytes and results
to 4,096, alongside the request's overall time and size limits. Oversized
results are refused, not silently shortened or sent through another provider.

## Freshness, privacy and exclusions

Renaming a conversation, changing its state, cancelling or losing private
access invalidates the review. Kora checks again before sharing and before
continuing an answer. These are current observations, not proof of a complete
inventory. Cancelled work still holds its resources until it actually stops;
late results cannot revive permission.

This operation does not read transcripts, summaries, artifacts, due dates,
activity, task status, grants, credentials or other session content. It does not
refresh retention, resume/select/navigate sessions, choose routing, transfer a
grant, invoke another tool, authorize hosted disclosure or enable a provider.
Audit records contain host-correlated operation outcomes, not session names or
request/response content.

Related: [request destinations](session-routing.md) and
[reviewed conversation context](reviewed-context.md).

## Review one content-free session metadata answer

Use ordinary **Submit** to ask about this conversation's content-free work or observed question expiry. With an admitted tool-capable Ollama or Claude profile, the model can request one exact metadata observation. For another conversation, include its complete exact name or canonical ID in your original request; an ambiguous or unmentioned subject is refused, not guessed
([submission](../src/Kora.Application/Hosting/SessionConversationService.Resources.cs), [subject resolution](../src/Kora.Application/Tools/ConversationMetadataTool.cs)).

The native permission card describes the exact subject read and selected-provider use **before** work counts are observed or frozen. Your session permission level controls review, reusable grants and audited Approve all. Cancellation or changed permission/source prevents continuation; the subject is not selected, resumed or renewed
([permission review](../src/Kora.Application/Tools/ConversationMetadataReview.cs), [operation](../src/Kora.Application/Tools/ConversationMetadataTool.cs)).

The answer is retained in the caller, but resource-derived ASSISTANT answers are omitted from later automatic hosted history. Raw metadata does not become reusable LocalOnly evidence. Copilot's ordinary Submit remains tool-free while its native tool transport is unavailable; an unavailable provider or permission presenter does not silently select another route
([fresh binding](../src/Kora.Core/Tools/ConversationResourceResultUse.cs), [history policy](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs), [provider routing](../src/Kora.Application/Hosting/SessionConversationService.HostedHistory.cs)).

The separate metadata-submit buttons are removed. The following explicit legacy command remains available under its original local-only review contract
([native surfaces and regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SessionMetadata.cs)).

Original typed or current-name activated input can open the legacy operation:
`review session metadata <subject-id> for <caller-id>: <question>`.
Both IDs are exact lowercase GUIDs; names and model output cannot choose them.

**Review exact metadata locally** first requires actual local model admission
for the original caller. An unqualified or unavailable local profile returns
an explicit unavailable caller terminal without inspecting the subject or
showing a disclosure review. This implementation does not enable a model.

When you open this command by voice, Kora starts **Review exact metadata locally**
automatically. If no local model is admitted, the caller receives an unavailable
result without a subject read; choose an installed, running Ollama model in
Settings before asking again
([local admission](../src/Kora.Application/Hosting/SessionConversationService.SessionMetadata.cs), [voice window](../src/Kora/SessionsWindowController.SessionMetadata.cs)).

For an admitted voice review, Kora speaks only the subject and caller conversation
names, the scope of one LOCAL content-free snapshot (state, work counts, pending
questions), and the disclosure deadline in local time. It never speaks snapshot
values, the original question or the answer. The complete frozen review stays on screen
([readback](../src/Kora.Application/Tools/SessionMetadataReview.cs)).

With **Automatic voice replies** on, one reply capture opens after that readback.
Say exactly `confirm session metadata disclosure` or `cancel session metadata disclosure`,
without the assistant-name prefix. Generic "yes", any other reply or capture,
expiry, an edited field, window close, a changed subject or caller, privacy or owner
loss, or a protected call refuses the voice disclosure. The one-reply handover
preserves voice origin; it is not reusable window authority. The native buttons
remain available
([one-reply authority](../src/Kora.Application/ViewModels/MainViewModel.SessionMetadata.cs), [automatic reply policy](../src/Kora.Application/ViewModels/MainViewModel.ConfirmationReplies.cs)).

If admitted, the complete frozen preview shows the original question, exact
ID/name and stored Active/Done state, work availability, observed UTC, coarse
observed task counts, pending work/questions, omissions and earliest expiry
among only the bounded observed pending questions. Omitted questions preclude
global-earliest or complete-inventory claims. Unknown fields remain unavailable.

**Confirm this one LOCAL disclosure** is separate one-use consent, not
`sessions.list` consent. Only `sessions.get` with that exact ID can return this
snapshot once. The answer and truthful terminal are retained in the original
caller conversation. No generic MCP catalogue, hosted disclosure, body/history,
question specification/answer, grant or retention mutation is added.

Edits, close, privacy, source retirement and changed continuations invalidate
the review. Cancellation retains physical ownership until reads/provider work
actually join; late answers cannot renew permission. An uncertain caller
receipt is inspected rather than automatically retried. If Kora cannot confirm
that the answer was saved, check the caller conversation before asking again
([receipt recovery](../src/Kora/SessionsWindowController.SessionMetadata.cs)).

The frozen review is never replaced during execution. Only the exact caller's
own dispatch and terminal commits can advance its held authority check; an
unrelated ledger change still refuses the disclosure
([exact commit validation](../src/Kora.Application/Tools/SessionMetadataInvocation.cs)).
