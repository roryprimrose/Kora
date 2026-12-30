# Inspect activity records

Open **Audit** to check what Kora requested, allowed or completed. Open **Logs** to investigate an error. An approval alone doesn't mean the action finished.

## Find a record

1. Choose **When**. In Audit, choose a **Result**. In Logs, choose a **Minimum level** to include that level and more serious messages.
2. Use **Search audit** for part of an action name or **Search logs** for words in a message or recorded value.
3. Open **Scope**. Choose **All activity**, **Application only** for records without a conversation, or a specific conversation. **Search sessions** filters only the choices already loaded. Use **Load sessions** or **Load more sessions** if needed, then choose the conversation.
4. Choose the circular arrow (**Refresh saved activity**) for fresh results. Use **More records** if available, even after an empty page. An incomplete search can't show that nothing happened. The funnel with an **X** (**Reset filters**) restores the defaults.

## Follow a record

Open **More record actions** on a row, right-click it or press **Shift+F10**. Depending on the record, you can choose:

- **Matching request records** for the same request and audit reference, not the entire history of an action.
- **View application logs** for messages linked to the same operation.
- **View events for this operation** for events in the same source and conversation across retained dates.

Choose **Back to results** to return to the previous page. During a related search, **Cancel search** also takes you back. If Kora couldn't check saved activity, don't treat this as an empty result. See [storage and search problems](troubleshooting.md#private-durable-storage-cannot-reopen-after-interruption).

If you have a trace ID, use the [prepare evidence trace command](commands.md#prepare-an-exact-evidence-trace-filter), then choose **Refresh**. There is no manual trace field. When **Review problem report** is offered, [check what you would share](problem-reports.md) before opening GitHub. This doesn't submit an issue.

## Copy one record

Other apps, clipboard history or sync may keep a copy after Kora deletes the original. Open **More record actions** and choose **Copy details...**. Review the statement, category, result, local time, source and permitted identifiers. Choose **Copy details** to replace the clipboard or **Cancel** to keep it unchanged.

If the record or your access changes, choose **Refresh** and review the record again. A failed copy isn't confirmation that the clipboard changed. Kora doesn't retry automatically. You can't copy or export an entire page or ask AI about it here.

Exporting an original answer from a conversation is separate. It doesn't export Audit or Logs.

## Voice

Select a conversation in **Sessions**, then say your current activation name
followed by **search evidence log** to read a bounded Logs page for that exact
conversation. **Next evidence page** continues the same snapshot without
broadening its scope. Kora speaks only the conversation name, record count and
whether more pages are available, not record content.

See [privacy and source limits](privacy-safety-and-logs.md#read-only-evidence-inspection).
