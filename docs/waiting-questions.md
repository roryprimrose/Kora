# Sessions needing an answer

Type **show sessions needing an answer**, or activate the same request with your
current assistant name, for example **Kora, show sessions needing an answer**.
Kora opens or reuses **All work** and waits for one fresh, bounded **Needs answer**
observation. Opening a window alone does not complete this request.

This explicit request clears earlier lifecycle, name/exact-ID and task-state
filters and starts at the first page. It does not save a filter preference.
The equivalent native operation is **All work**, clear those filters, select
**Needs answer**, then **Refresh**. Ordinary **open all work** still performs no
read; native Refresh and Next remain explicit.

The page shows independently observed waiting groups, unavailable sources,
omitted pending-question counts and continuation status. Select a group for its
body-free details. Each read is limited to ten sessions, fifty task/question
records per session and a complete 64 KiB projection. **OutputBound** means that
a complete group could not fit, not that it has no questions.

**Next** remains available even when a page has zero matching groups. An empty
page, omitted records, unavailable source or end of this observation never
means nobody is waiting or that all work is clear. Changes behind the cursor
require an explicit Refresh; Kora does not poll, retry or renew the read deadline.

Cancel, close, changed input, filters, source or private ownership retire the
page, selection and Find authority. The command still owns and joins an
in-progress storage read even if that reader ignores cancellation, so physical
completion can take longer than the ten-second authority deadline. No late page
becomes current.

This operation does not answer questions, consume reviews, change the voice
reply target, submit unsent conversation text, run or resume tasks, grant
permissions, call a model or renew session activity. Answer a question only in
its separately admitted question interaction.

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
Choose **Return to same approval** to recheck those facts without changing the pending question.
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
