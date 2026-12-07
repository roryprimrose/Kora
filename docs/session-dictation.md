# Dictate a session message

Unsent messages are separate buffers for each session. Once the
dictated text is confirmed in a session's message, Kora submits it through the
same single **Submit** used for typed messages. Dictation does not save a draft,
create a conversation, answer a question or approve work.

## Availability

Literal dictation is currently **unavailable in production Windows capture**.
An installed speech recognizer does not qualify literal transcription. Opening
the dictation window or holding its button cannot enable listening, grant
microphone consent, select a device or configure a provider. Ordinary typing
and separate submission remain available.

## Explicit interaction

When a qualified capture implementation and current consented push-to-talk
readiness are available:

1. Select the exact **Active** session. Its own unsent input is the only target.
2. Choose **Dictate session message...** in Sessions or the compact
   conversation window. The main window's session microphone is push-to-talk, not
   dictation. The separate native window identifies the selected conversation
   and session.
3. Hold **Hold to dictate** with the pointer, or focus it and hold Space or Enter.
   A normal button click/automation Invoke is not a capture gesture.
   With supported hypothesis observation, the read-only **Provisional—may change**
   area shows private, replace-only feedback while this exact capture is held.
   It is not inserted, sent or spoken automatically; it offers no copy/export
   control. Final-only capture remains usable without simulated feedback
   ([native surface](../src/Kora/SessionDictation/SessionDictationWindow.cs)).
4. Release the pointer/key. Kora must confirm actual microphone release before
   exposing a review or inserting any literal text.
5. For nonempty input, inspect the complete original message and literal
   transcription, then choose **Append**, **Replace** or **Cancel dictation**.
   Append concatenates exactly, without adding a space or newline. An empty
   buffer receives the literal text after microphone release.
6. Kora submits the resulting message immediately through the ordinary
   **Submit**, using the provider selected in Settings. Submission retains its
   own validation and permission rules; a failed or revoked insertion submits
   nothing.

Words such as "approve", "submit" or "stop listening" in the transcription are
inert message text, not commands or approval. **Cancel dictation** or Escape discards the
pending transcription without changing the original input. Losing the native
arm, changing the session/source, editing even to identical text, closing the
surface, locking, privacy changes or withdrawing control retire stale work.
Switching sessions preserves each session's independent unsent input; text is
never transferred to the newly selected session.

Cancellation requests and actual resource release are different. The private
window hides on close, but Kora continues joining owned native work before
allowing another capture. An unconfirmed release stays unavailable, with an
explicit recovery status rather than a successful fallback.
Closing Kora saves unsent messages for each session, as described in
[Unsent conversation input](commands.md#unsent-conversation-input).

## Private provisional feedback

The optional feedback uses complete snapshots, at most 512 UTF-16 characters
and 1,024 strict UTF-8 bytes. Invalid Unicode, unsupported control content or
an oversized snapshot clears and retires feedback with a visible status; it is
never repaired, truncated or assembled from split Unicode fragments. At most
one pending UI update replaces the previous snapshot
([snapshot limits](../src/Kora.Core/Voice/ProvisionalTranscriptSnapshot.cs),
[feedback owner](../src/Kora.Application/Voice/ComposerDictationService.Provisional.cs)).

Release, completion, cancellation, expiry and existing source/private capture
retirement clear feedback and fence late callbacks. Hypotheses do not update
the unsent message, renew session history/activity or enter diagnostics, audit,
models, tools, commands, questions or approvals. Accessibility exposes a stable
provisional label, not a changing private-text announcement; the final review
remains accessible. This does not enable production literal capture or qualify
a speech profile ([lifecycle](../src/Kora.Application/Voice/ComposerDictationService.cs),
[native accessibility](../src/Kora/SessionDictation/ProvisionalDictationText.cs)).
