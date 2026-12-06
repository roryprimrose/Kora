---
description: 'Use when creating or changing user-facing UI text, messages, questions, feedback, settings, help, accessibility labels or text/voice response instructions.'
applyTo: '**'
---

# Plain-English user-facing content

Follow the canonical [text and voice wording contract](../../Design/Information_Display.md#plain-english-text-and-voice). Apply these rules to all user-facing copy and bundled response instructions, wherever stored, and guide generated answers where possible.
Do not rewrite engineering documentation, code identifiers, exact source/quoted content, commands or diagnostic records merely to simplify the UI.

## Write the smallest complete explanation

- Use plain English, familiar words, short sentences and active voice. Lead with the answer, outcome or decision.
- Explain the user's task and its effect, not host internals. Keep necessary technical terms and explain unfamiliar ones briefly.
- Remove filler, repetition, blame, unnecessary apologies and unsupported reassurance. Keep the tone calm and direct.
- Use consistent names across labels, messages, voice, accessible names and end-user help. Keep essential information visible without relying on tooltips, icons, colour or speech alone.
- Start with short action labels, one-sentence setting descriptions and one- or two-sentence messages. Treat these as drafting defaults, never hard limits or permission to truncate.
- Preserve important scope, quantities, uncertainty, limitations, privacy implications and sources/citations. Give requested technical answers enough detail to be useful.
- Use existing admitted details/help for optional explanation; never move essential warnings or decision information there. Do not add a summarizer, model call, verbosity preference or new details framework for a copy change.

## Match wording to the operation

- For every issue, explain what is affected, the verified reason or missing prerequisite when known, and a specific safe next step using the actual control or location. Do not stop at "Failed", "Unavailable" or "Check your configuration".
- Apply this to errors, blocked actions, disabled controls and issue-related empty states. Keep the explanation and recovery visible; a disabled control or tooltip alone is insufficient.
- Apply it equally to not-yet-loaded, waiting and pending states. A bare "Not checked yet", "Not loaded" or "Unavailable" is incomplete: say why it hasn't happened and what the user can do, naming the control that does it.
- For invalid input, identify the field and its accepted value, format or range. Where useful, explain how to confirm recovery succeeded.
- If the cause is unknown, say so. If no safe recovery is available, say that; identify any known external dependency instead of inventing a fix. Do not guess causes or show raw exceptions, stack traces, payloads or internal reason codes.
- Warnings explain the consequence before the action. Questions identify the affected item and offer clear, distinct choices; prefer "Delete conversation" and "Cancel" to an ambiguous "OK".
- Feedback states the actual phase: proposed, awaiting approval, working, completed, failed, cancelled or uncertain. Never turn an unavailable or uncertain outcome into success.
- Suggest only available, safe recovery. An uncertain save needs explicit uncertainty, not "Nothing changed" or an unsafe retry.
- Do not use "Try again", "Restart Kora" or "Contact support" as stock advice. Explain the action that addresses the known issue, or offer an existing admitted help/diagnostic route when useful.
- Preserve the owning consent/approval review, including the action, target, data/destination, scope and consequences. Plain language must not weaken authentication, privacy, retention, exact readback or channel restrictions.
- Keep technical diagnostics/audit through existing privacy-safe paths, separate from ordinary user messages.

## Settings, help and voice

- Name settings by the behavior they control. Explain the effect and any relevant prerequisite, unit, limit or trade-off.
- Preserve setting IDs, stored values and command syntax. Update directly related help and references when changing visible control names; retain navigation/search compatibility.
- Write end-user help as short task steps with actual control names, prerequisites, truthful availability and recovery.
- Use natural spoken sentences. Preserve the essential answer, caveats and decision information across text and voice.
- Follow existing [speech limits and full visual recovery](../../Design/Information_Display.md#detail-routing-and-offer-interaction). Do not truncate, model-shorten or bypass exact readback to fit speech caps.
- Keep captions faithful to actual speech. Wording changes grant no permission to speak, listen, disclose content or activate an unavailable provider.

## Examples and review

Illustrative only: use the wording when the facts and recovery match the operation.

- Instead of "Configuration persistence completed successfully", use "Changes saved" after a confirmed save, when feedback is needed.
- Instead of "The capture endpoint is unavailable", use "The microphone is disconnected. Choose another microphone in Settings" only for known disconnection with available selection.
- Instead of "Topmost response presentation", use "Keep the response window on top" for that window-ordering setting.
- Instead of "Saving failed", use "I couldn't save your changes because the drive is full. Free some space, then try again" only when that cause is verified and retry is safe.
- Instead of "Not checked yet", use "Kora checks your AI services only when you ask, because checking reads your signed-in accounts. To check them now, choose Refresh from this setting's actions menu" when that is the actual reason and control.

Review copy in context: can the user understand what happened, why it cannot work when known, what it means and the specific next step or lack of recovery without knowing the implementation?
Check success, failure, cancellation, unavailable and uncertain states; preserve exact source content and required reviews.
For behavioral changes, add focused regressions for the changed state/recovery/review invariant and run affected existing layout or speech checks. Do not treat word counts, readability scores or an instruction file as proof of clarity or model compliance.
