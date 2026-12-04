# Instructions and prompts

An **instruction** is reusable guidance for an answer; a **prompt** is a reusable
request. Kora's own instructions and prompts are edited in the **Customizations**
window, on the **Instructions** and **Prompts** types, with the same editor pane as
every other customization. You can edit them without AI. Saving shows you the
complete change first, and saving never runs anything.

Start with [open and select](#open-and-select), [edit and save](#edit-review-and-save),
[the item menu](#the-item-menu), or [required prompt inputs](#prepare-required-native-prompt-inputs).

## Open and select

Open **Customizations** (tray **Kora Customizations** or `show customizations`) and
choose **Instructions** or **Prompts**. Kora's own items are in the **Kora** group;
select one to show it in the editor pane. To start a new one, leave **Kora** as the
destination, type a name in **new-artifact-id** and choose **Add**. Names use
lowercase letters, digits and hyphens, at most 64 characters.

These typed commands open Customizations on the right type and work on the item
shown there. Use `prompts` instead of `instructions` for prompts:

- `instructions list`: Shows the Instructions type
- `instructions create example`: Starts a new instruction named example
- `instructions edit example` (or `inspect`): Shows the instruction named example
- `instructions save`: Saves the shown item, after you review the change
- `instructions copy new-name`: Starts a copy named new-name (**Save as copy**)
- `instructions reload` (or `discard`): Throws away unsaved changes and shows the saved file
- `instructions delete`: Deletes the shown item, after two reviews
- `instructions rename new-name`: Renames the shown item, after you confirm
- `instructions recover-rename`: Finishes a rename that was interrupted
- `instructions validate`: **Check for problems**
- `instructions compare`: **Compare with saved**
- `instructions rebase`: **Update from saved file**
- `instructions restore`: **Restore previous version** (instructions only)
- `instructions refine`: Asks Kora about the text in the request box (instructions only)
- `instructions cancel`: Closes the open review and keeps your changes

With voice, start with the assistant name, for example `Kora, instructions edit example`.
Rename, finish rename, restore and refine always need the assistant name when spoken.

Kora's instructions are saved in `%APPDATA%\Kora\Instructions\<name>.instructions.md`
and prompts in `%APPDATA%\Kora\Prompts\<name>.prompt.md`. Files changed outside Kora
are picked up automatically. A file Kora can't read is shown with the reason, and
it isn't used until it's fixed.

## Edit, review and save

The editor shows the complete file. Files are UTF-8 text up to 64 KiB; Kora keeps
the original byte order mark and line endings. The settings at the top of the file
are `kora-format`, `name`, `description` and an optional `attribution`. Prompts that
ask for inputs use `kora-format: 2`. Kora doesn't remove settings it doesn't know;
edit those files in another editor.

Choose **Save** to see the complete saved text beside your changes, then choose
**Save** in that review. Choosing **Cancel** keeps your changes unsaved. The small
**▾** beside **Save** has **Save as copy**, which saves your text as a new Kora item
named in the **new-artifact-id** box.

Closing Customizations with unsaved changes asks whether to save, discard or keep
editing.

## Saving is not applying

Saving changes the file only. Whether Kora uses an instruction or prompt is set by
its switch in the Customizations list: switched on means Kora uses it when you ask,
switched off means never. A saved item keeps its switch. There is no separate
"review use" step.

While a save is being written, Kora doesn't use that item; it's used again once the
saved file has been read back. If the file changes outside Kora, the new version is
used from then on. Answers that were already using an item stop if you switch it off.

## Disable reviewed use without editing the source

This has been replaced by the item's switch. Turn the switch off in the
Customizations list to stop Kora using an instruction or prompt; the file isn't
changed. See [Disable or enable Kora use](customizations.md#disable-or-enable-kora-use).

## The item menu

The **⋯** button beside **Save** lists more actions for the item shown. **Rename**,
**Restore previous version**, **Compare with saved**, **Check for problems** and
**Update from saved file** appear for Kora's own instructions and prompts. **Delete**
is there for every item that can be deleted.

## Rename one owned instruction

Choose **⋯ > Rename**, type the new name and choose **Rename**. Save or reload any
unsaved changes first. Kora shows the file now beside the renamed file; only the
file name and the name inside the file change. Choose **Rename** to confirm.

An item that was switched off stays switched off under its new name. Agents that
refer to the old name are listed and aren't changed.

If a rename is interrupted, for example by a power cut, a **Finish rename** line
appears in the editor pane. Choose **Finish rename** (or type
`instructions recover-rename`) and confirm to complete it. Kora doesn't use the
item, or let you change it, until the rename is finished. Nothing is undone
automatically.

## Rename one owned prompt

Prompts are renamed the same way, with **⋯ > Rename** or `prompts rename new-name`.
Interrupted prompt renames are finished with **Finish rename** or
`prompts recover-rename`.

## Restore the last confirmed save in this editor

After you save a change to one of Kora's instructions, **⋯ > Restore previous
version** goes back to the version from before that save. If you have unsaved
changes, Kora first asks whether to save or discard them. Then it shows the saved
file beside the previous version; choose **Continue**, review the save again and
choose **Confirm save**.

Restore remembers only the last save made in this window. It isn't kept after you
select another item, close the window or restart Kora. Prompts don't have
Restore.

## Validate the open draft without saving

**⋯ > Check for problems** checks your unsaved text the same way Save would and
shows **No problems found** or the problem it found. Nothing is saved. The result
is cleared as soon as you edit the text.

## Compare the open draft without saving

**⋯ > Compare with saved** opens the saved file beside your changes, each with its
own Find box. It also checks your text for problems. Nothing is saved. The comparison
closes when you edit the text or select another item.

## Rebase the open draft without saving

If the saved file changed while you were editing, **⋯ > Update from saved file**
shows three versions: the file when you opened it, the file now, and your changes.
Choose **Update from saved file** to keep your changes exactly as they are and make
the next Save compare with the file as it is now. Nothing is merged or saved.

## Resolve a conflict

If the saved file changed since you opened it, Save stops and keeps your changes.
Use **Update from saved file** to keep your text and save over the new file, or
**Reload** to throw away your changes and show the new file.

## Save an owned draft as a new copy

Type a new name in **new-artifact-id**, then choose **▾ > Save as copy** (or
`instructions copy new-name`). This starts a new Kora item with your text; choose
**Save** to write it. The original isn't changed.

## Edit one registered profile instruction original

Personal instructions from your VS Code profile are edited in Customizations after
you register them. See
[Edit one registered personal instruction original](customizations.md#edit-one-registered-personal-instruction-original).

## Create a disabled Kora copy of a personal instruction

Select the personal instruction in Customizations, type a new name and choose
**▾ > Save as copy**, then **Save**. The original isn't changed.

## Search observed owned metadata

Use the **Name, source or disabled state** filter at the top of the Customizations
list. See [Browse by type and source](customizations.md#browse-by-type-and-source).

## Find in the displayed owned buffer

Use the **Find in this file** box above the text, or press Ctrl+F. **Find** selects
the first match and **Next** and **Previous** (or F3 and Shift+F3) move between
matches. Find matches exact text, including capital letters, on one line.
**Clear** or Escape clears it. A result is cleared when the text changes or you
select another item. Find works on every type that shows a file, including
built-in items you can't edit.

## Go to a line in the displayed source

Choose **Go to line** or press Ctrl+G, type a line number and choose **Go**. The
cursor moves to the start of that line. If the text changes first, choose **Go to
line** again.

## Live source-buffer size

The line under the text shows how many bytes the file will take, for example
**1,024 of 65,536 bytes.** It says when the text is too large to save or contains
a character that can't be saved.

## Dictate literal instruction body text

Put the cursor where the text should go, or select text to replace, below the
settings at the top of the file. Hold **Hold to dictate** (or hold Space or Enter
while it has focus) and speak; release to finish. Review the dictated text, then
choose **Insert dictated text** or **Cancel dictation**. Spoken words are inserted
as text and never run as commands. Inserting doesn't save; choose **Save** when
ready.

Dictation uses your existing microphone consent. It stops without inserting if the
file, your selection or Kora's access changes, and isn't available while a
protected call is active. This works for every item you can edit that shows a file.

## Confirm one reviewed instruction save by voice

Answering the save review by voice is no longer available. Use **Save** in the
review.

## Describe a new owned instruction

Start a new instruction, describe it in the request box under the text, and choose
**Ask Kora**. See [Discuss or generate a proposal](customizations.md#discuss-or-generate-a-proposal).
Nothing is saved until you choose **Save**.

## Refine the current owned instruction body

Show the instruction, describe the change in the request box and choose **Ask
Kora** (or `instructions refine`). Review the proposal, then choose **Save** when
you're ready.

## Use bundled Rewrite for clarity

Type `/prompt rewrite-for-clarity` (or `/rewrite-for-clarity`), or activate
`Kora, use Rewrite for clarity`. Inspect the complete selected read-only source
in the parameter form; it is also available under **Customizations > Prompts**.
The bundled source cannot be edited and is not an owned prompt file.

Enter your text in **text**, then choose **Preview complete expanded USER REQUEST**.
Your input stays literal, including whitespace and `${input:text}`-like text;
there is no recursive substitution, file/clipboard read or default value.
The existing 512-character/2048-byte per-input and complete-request limits apply.
Nothing has been submitted or sent to a model at this point.

Choose **Refresh session metadata**, explicitly select one existing **Active**
conversation, then **Review submission to exact Active session**. Review the
complete unchanged USER request, destination and retention explanation. Choose
**Submit this expanded request to exact session** once. The normal conversation
host returns a genuine rewritten answer or a truthful unavailable/failed terminal.
The prompt does not enable an unqualified model, grant tools, disclose hidden
history or approve hosted processing. Form values are memory-only; only the
separately confirmed expanded USER message uses normal conversation retention.

Changing text, target, source/use/catalogue, privacy or presentation retires the
review. Cancel submits nothing. After an attempted submission, inspect its
reported receipt rather than replaying the form.

## Prepare required native prompt inputs

Create/edit a Prompt with `kora-format: 2`, for example this source:

```text
---
kora-format: 2
name: compare
description: Compare two explicit topics.
---
Compare ${input:first} with ${input:second}.
Return to ${input:first}.
```

Save it. While its switch is on in Customizations, Kora uses the saved prompt when you ask for it.
Explicit `/prompt compare`, `/compare` or `Kora, use compare` selects that exact enabled owned revision and opens the private native required-input form. Typed/voice inline parameters are refused; selection does not generate an answer.
The form, complete expansion and exact-session retention review share a supporting tab in the expanded workbench, not another Kora window ([view](../src/Kora/PromptParameterView.cs)). Hiding/minimizing the workbench or leaving that review discards temporary values and retires preview, confirmation and voice admission. Returning requires fresh explicit prompt selection; fields are never restored or autosaved ([hosted behavior](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/PromptParameterWindowTests.Workbench.cs)).
Names are lowercase ASCII letters/digits/hyphens, start with a letter, and have at most 64 characters. At most eight distinct required inputs appear in first-occurrence order; repeated markers share one field. Blank/whitespace-only input requires correction.
Fields preserve exact native text/newlines/case/Unicode, bounded to 512 UTF-16 units / 2048 UTF-8 bytes each. **Preview complete expanded USER REQUEST** displays the entire expansion, bounded to 4096 UTF-16 / 16384 UTF-8 bytes. Oversize/invalid values are rejected, not normalized; no defaults or hidden reads exist.
Values containing `${input:name}` remain literal. No expression/environment/file/secret/clipboard/network/function evaluation or recursive expansion occurs. The preview is inert plain text, not Markdown evaluation, system instructions, command dispatch, model qualification or approval.
For an already selected prompt, choose **Speak input _declared-name_** beside exactly one required field in the focused private form. Supply one utterance to replace that field, or **Cancel spoken input**. The [prompt input controller](../src/Kora.Application/Definitions/PromptInputVoiceController.cs) uses current consented activated recognition, not a new speech backend or the conversation-composer dictation profile.
Starting spoken input retires the previous expanded preview and retention review. Capture must be released before literal text reaches the field; edits, focus/source/session/channel/privacy changes, cancellation or the 75-second lifetime discard late text. No name aliases, fuzzy name matching, command parsing, question answers or approval replies are accepted by this [exact target](../src/Kora/PromptParameterController.cs).
Use native fields if activated capture is unsupported or unavailable; speaking does not enable listening, change consent or select a device. After voice or native edits, explicitly preview the **complete** expanded request, select the exact session, review and separately confirm using native controls or the prompt-form commands below. Spoken values never auto-submit or authorize a model call ([native form](../src/Kora/PromptParameterView.cs)).
Failed voice-turn setup retires its exact target without accepting text. If microphone cleanup is unconfirmed, further voice input stays blocked; restart Kora before trying voice again. Cancellation still joins outstanding publication and native release; no successful cleanup or automatic retry is claimed.
Editing any field clears the old preview and submission review until another explicit preview. Source/review/catalogue/native identity/input/call/private ownership changes retire the form; missed watcher changes are checked again immediately before preview and submission ([controller](../src/Kora/PromptParameterController.cs)).
There is one complete submission route below, not a separate admission-only **Use reviewed request** action. Original source bytes/digest/native revision remain separate from the expansion digest; no body is replaced in the catalogue ([submission workflow](../src/Kora.Application/Definitions/PromptConversationSubmission.cs)).
Cancel, leaving the form or private closure clears fields and expansion immediately; pending admitted source work is cancelled and joined before handoff/exit releases owned resources. Original-input fencing includes a new activated request even when typed command text is unchanged, and captures before awaited disk validation ([owner](../src/Kora/PromptParameterController.cs)).
Values are never autofilled, logged, audited as content, separately stored as form values, saved into preferences/templates or automatically copied/exported/spoken. An explicit spoken prompt-form preview/review requests complete expansion playback through the speech/privacy policy. Preview writes no body. Only separate explicit conversation confirmation retains the approved expanded text; existing v1 prompt selection is unchanged ([controller](../src/Kora/PromptParameterController.cs)).

## Submit an expanded request to one exact session

1. Select an enabled exact owned-v2 prompt, enter native fields and **Preview complete expanded USER REQUEST**.
1. **Refresh session metadata** and explicitly select one existing Active session. There is no default target, inferred/focus routing, implicit Resume or new-session fallback. **Next metadata page** reads another bounded page: 25 rows, complete 64 KiB, metadata only.
1. **Review submission to exact Active session** displays the entire expanded USER text and immutable target ID/name/generation/metadata revision. Original source ID/kind/native revision/digest and independent expanded digest are volatile observations, not authority.
1. Separately confirm **Submit this expanded request to exact session** only if you want that exact body persisted as one USER conversation message in the chosen session's private readable SQLite authority. This is not an encryption claim. Existing retention and local best-effort reject-only credential screening apply; arbitrary secrets may be missed.

Cancel retention review writes no conversation message and keeps eligible memory input. Input, template/native identity/digest/use/catalogue, private/call/ownership, target/revision or focus-lifetime changes withdraw review; refresh/reselect/review rather than retargeting silently.
For the already open owned-v2 form, the same [controller](../src/Kora/PromptParameterController.cs) also accepts these exact typed commands, or current-name activated voice such as `Kora, prompt form preview`:

1. `prompt form preview` displays the complete expansion; voice requests complete playback, never a truncated summary.
1. `prompt form target <exact Active session name>` explicitly selects one exact ordinal name across current metadata pages. Case and punctuation belong to the name; missing/duplicate names refuse without fallback.
1. `prompt form review` reviews the target, complete expansion and digest, source observations and retention warning.
1. Separately `prompt form confirm` within 60 seconds retains the reviewed request once, or `prompt form cancel` cancels the retention review without discarding eligible values.

Voice actions require speech/privacy admission and refuse during protected calls. Preview/review must finish complete policy-admitted playback before voice confirmation becomes available; unavailable output leaves native controls as the recovery route. Typed and voice reviews cannot confirm each other. Unrelated command input still retires the form; prompt-form control input alone preserves it. Source/target freshness and physical commit admission are rechecked, and voice submission remains ActivatedVoice in the trusted conversation/audit path ([command dispatch](../src/Kora.Application/ViewModels/MainViewModel.PromptFormVoice.cs), [submission owner](../src/Kora.Application/Definitions/PromptConversationSubmission.cs)).

Submission repeats native source freshness and uses the existing conversation service once. Only approved expanded body is retained: no hidden field record, original template/path or durable template provenance. No source bytes are overwritten and no existing saved draft or unrelated Sessions composer buffer is saved/cleared ([submission workflow](../src/Kora.Application/Definitions/PromptConversationSubmission.cs)).
Known completion reports **Original USER message retained**, the actual HOST outcome and whether a genuine ASSISTANT answer was retained, with exact session/message sequence/request/task IDs for **Sessions > Read conversation** and task inspection. The submitted form is retired; it cannot replay ([controller](../src/Kora/PromptParameterController.cs)).
An unconfirmed attempt may already be retained: inspect those exact session/request/task receipts, never automatically retry or infer rollback. The held form cannot submit again ([receipt regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/PromptParameterWindowTests.Submission.cs)).
Generation uses only existing qualified host/provider execution; unknown or unqualified runtime remains unavailable. This cleanup enables no new profile, authentication, tool effect or rejected-local fallback. Source checking and SQLite publication are not a global filesystem/database transaction ([canonical conversation service](../src/Kora.Application/Hosting/SessionConversationService.cs)).
