# Ask about an MCP tool result

**Answering is unavailable in this build.** Kora doesn't have any external MCP tools it can verify as read-only for this feature. [HTTPS account access](mcp-transport.md#availability) is also unavailable. Adding a server or choosing a model doesn't remove these restrictions.

An **observation** is what a tool reported at the time it ran. A follow-up uses that result without calling the tool again. It's not a reply to an assistant message. A [new request to an MCP tool](mcp-transport.md#mcp-through-ordinary-submit) would need fresh data and its own permissions.

## What a follow-up would use

Only a successful read-only result still on screen in its original **Active** conversation qualifies. The question uses a separate field and doesn't replace your unsent conversation text.

1. In **Sessions**, expand **Ask a new question about this exact MCP observation** below the result. Enter your question.
2. Check the result, server, account, tool, time, conversation and question. **With Approve all, choosing Review complete observation and question can send an eligible request to the on-device model immediately.** Otherwise, choose **Review complete observation and question** to inspect the complete text, any structured data and what Kora will save.
3. If asked, choose **Consent to ONE local-only tool-free answer** only if you want the model to use that result. Permission to call the tool isn't permission to share its result with a model.

Kora checks the result and question before sending them. If it can't verify they're safe to use or the complete request is too large, it won't send a partial request or switch to an online model. There's no override.

## Privacy and cancellation

The conversation keeps the submitted question and answer or status, not another copy of the raw tool result. Changing the question, result, account, server or conversation requires a new review, even if a replacement result looks the same.

Closing or cancelling the review can't undo processing or take back data already sent. If Kora can't confirm completion, check the original conversation. Kora won't automatically retry, and cancelling doesn't clear an unconfirmed request.

See [MCP connections](mcp-transport.md), [reviewed context](reviewed-context.md) and [privacy, safety and logs](privacy-safety-and-logs.md).
