# Sessions needing an answer

When another conversation has a live question or permission request, the current
conversation shows its name and what it needs. Choose **Open next conversation**,
type **open next request**, or say **Kora, open next request** using your current
assistant name. Questions and permission requests take priority over finished
replies and failure notices. You are never switched automatically.

The link and explicit request open the original conversation, including one
outside the visible session page. Each conversation keeps its own unsent text.
An expired, replaced or unavailable request is not replaced with another target.
Review the question or permission request in that conversation before answering.

Opening does not answer questions, approve requests, resume work, submit text,
start listening or grant permission. The original authentication, full review,
spoken readback and input-channel restrictions still apply. The indicator does
not speak prompt contents or automatically announce private conversation details.

The separate **Work and attention** panel has been removed. The old
**show sessions needing an answer** request opens Sessions with guidance; it no
longer reads a saved-work overview or proves that nobody is waiting. The
indicator describes current requests owned by this running app, not every
retained question record. Search retained conversation content in expanded
**Sessions** instead. Task inspection and **Stop all work** remain in Sessions.

## Answer a decision waiting in another conversation

Say or type **Kora, waiting decisions** to hear a frozen numbered list containing
only conversation names and decision kinds. **Kora, choose waiting decision 2**
chooses that exact item for two minutes and reads it back; choosing answers nothing.

When no foreground card matches, an exact approval phrase (**approve once**,
**approve for session**, **approve always** where offered, or **deny**) or ordinary
question phrase (**answer question**, **hear then answer**, or **cancel question**)
can address a waiting decision in another Active conversation. With one eligible
decision of the matching kind, no numbered choice is needed. With several, Kora
refuses and gives the list instead of guessing.

Every background reply first speaks the conversation name, the complete existing
decision readback and the requested choice. It then rechecks and commits only
that unchanged decision, without changing your selected conversation. **Answer
question** opens the one-question voice reply; opening it does not submit an
answer. Unavailable speech output, expiry or changed permission, privacy,
ownership or question state refuses the operation.

Foreground cards still take precedence. Forms and clipboard-read cards are
excluded, and automatic reply windows remain foreground-only. Click controls
still require opening the conversation. **In Budget review, approve once** remains
a reviewed message request, not a decision answer. No model can choose or answer
a waiting decision.

## Why a pending clipboard read needs approval

On the current native clipboard-read permission card, choose **Why is this allowed / why does it need approval?**.
You can also say **Kora, why does it need approval** or **Kora, why is this allowed**, using your configured assistant name.
Kora speaks only the policy reason shown on that card, never the request, clipboard content, paths or grant identifiers ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).
The explanation names the exact built-in read and safe preview destination, observed session permission level, and applicable exact grant scope or native approval requirement.
It does not read the clipboard, ask a model, use a grant or run the action ([policy owner](../src/Kora.Application/Interaction/HostAuthorizationService.Explanation.cs)).

This is a **read snapshot**, not permission to execute later.
Choose **Back to approval** to recheck those facts without changing the pending question.
Or say **Kora, return to same approval**. Asking why never approves the read; spoken approval still needs the full fresh approval readback and an exact approval phrase.
These explanation phrases require assistant-name activation and are not accepted inside automatic approval reply windows ([phrases](../src/Kora.Core/Commands/SpokenApprovalReply.cs)).
Changed or unavailable evidence invalidates the explanation; it never switches to a newer action.
Then separately review and approve the original operation, or choose **Cancel question**.
Reading the explanation does not count as reviewing the exact operation, and session **Approve all** cannot replace this independent native clipboard permission ([native interaction](../src/Kora/NativeQuestionViewModel.cs)).

Typed and activated-voice clipboard requests use this same card. After Kora reads back the exact operation, say **Kora, approve once**, **Kora, approve for session**, **Kora, approve always**, or **Kora, deny**. Always is available only where the card offers it; this adds no clipboard disclosure.
During protected calls, spoken approval requires **Allow spoken approvals during calls**; Always also requires the separate default-Off **Allow spoken Always approvals during calls** option ([spoken approval rules](session-permission-levels.md#spoken-approvals-during-calls)).
With **Automatic voice replies** On, an eligible approval card reads back its exact operation and opens one silence-ended reply window. Say the offered approval phrase or **deny** without another key press.
A refused readback, unavailable microphone consent or forbidden privacy/ownership/call state opens no capture; expiry, a card change or an unrelated utterance answers nothing ([reply lifetime](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).
The explanation does not manage grants or renew session activity ([permission contract](../Design/User_Configuration.md#explain-one-current-pending-clipboard-read)).
