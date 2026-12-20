# Inspect activity records

Open **Audit** or **Logs** from the workbench rail. Choose **Refresh** to read
a fresh page, then select a record for its formatted details. Use the filters
to narrow the search. Activity history has no AI question panel, whole-page raw
viewer, dedicated Find, copy or export action.

Audit rows lead with the recorded outcome and local time. Select a row for one
short explanation of what was requested, allowed or recorded as successful.
A recorded approval is not proof that the operation finished. Reasons appear
only when the record explains them; exact codes and identifiers remain under
**Technical references**.

Use **Application logs** to read saved diagnostics for the selected audit
record's session and operation. If the search completes with no matches, Kora
says **No application logs were found for this audit record**. Partial searches
and known gaps cannot establish that no logs exist.

**Related activity** shows connected records in a compact list. The action
appears once above matching rows; differing actions stay visible. **Starting
record** marks the record you followed, not whichever row is selected.
Each receipt remains separate. Matching times, names or connections do not
prove that records describe one attempt.

**This request** reads only records matching the selected session, request and
audit reference. Other requests for the same action may have different
references, so this is not its full history. Choose **More records** when another
page is available.

Logs distinguish application messages, recorded operations and audit copies.
The message and any recorded operation outcome are shown as facts, not a
guessed cause, impact or recovery. Use **Review problem report** when that action
is available. Extra diagnostic fields remain under **Technical references**.

**Back to results** restores the previous page and selection without reading.
While a linked search is pending, **Cancel search** also returns immediately.
If the read was interrupted while checking saved activity, or saved activity
was still in use, choose **Back to results**; this is not an empty result.
Privacy loss clears private results instead of restoring them.

## Voice

Select a conversation in **Sessions**, then say your current activation name
followed by **search evidence log** to read a bounded Logs page for that exact
conversation. **Next evidence page** continues the same snapshot without
broadening its scope. Kora speaks only the conversation name, record count and
whether more pages are available, not record content.

The former **evidence question**, **confirm evidence answer** and
**cancel evidence answer** commands are retired. They cannot start a model
request, create a conversation or fall through to Chat.

See [privacy and source limits](privacy-safety-and-logs.md#read-only-evidence-inspection).
