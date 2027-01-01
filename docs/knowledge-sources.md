# Knowledge sources

Kora searches a private copy of a small folder of text files, not the original files. While the source is on, Kora [updates the copy when the folder changes](#keep-a-source-up-to-date).

Open **Customizations** from the left rail and choose **Knowledge sources**, below **Prompts**.
You can manage sources and search by words without voice, AI or a network connection.
Adding a folder doesn't give AI access. Use the separate controls below to review excerpts for an answer or let a model on this PC [search Markdown by meaning](#optional-markdown-search-by-meaning).
An ordinary AI reply in Chat doesn't search these folders. You can't use these saved copies with an online AI service through Kora.

The knowledge sources manager fills the Customizations page while that type is selected. A knowledge source command opens the same page.
All your sources appear under **User**, wherever their folders are. Search the list by name, folder or status.
Actions for a source appear when you select it, and search within its files appears when you open it.
Choosing another type, leaving, hiding or minimizing Kora clears what's shown and cancels anything you were checking. Saved copies aren't removed.

## Add a folder

1. Enter a short name for the source. Kora copies only the files directly inside the folder unless you select **Include subfolders**. Then select the **Choose folder** button and pick the folder.
2. Check the list of folders and files, their sizes and when they last changed. Kora hasn't read the files yet. Choose **Read these files** to continue.
3. Check the contents of each file in the file selector. Choose **Save copy** within two minutes to keep it.
   Kora keeps the source up to date within the approved folder and limits until you turn it off or remove it. Deleting a conversation doesn't remove it.

Only plain text and Markdown files (`.txt`, `.md` and `.markdown`) saved as UTF-8, on a drive in this PC, can be added. A source can have at most 32 files, 256 KB per file and 1 MB in total. With subfolders, it can also have at most 32 folders, including the one you chose and any empty ones, up to 4 levels deep.

If anything in the folder can't be copied, the whole folder is rejected; Kora never saves part of a folder. This includes other kinds of file, hidden or system files, shortcuts and links, protected or generated folders (such as source control folders), files Kora can't open and files that change while Kora is reading them. Without **Include subfolders**, any subfolder rejects the folder.

Names must be unique (ignoring capitals), and you can have up to 16 sources. Sources belong to your Windows account on this PC. Kora never follows instructions written in your files.

## Lower the next capture limits for one source

Select a source and choose **Show limits**. Compare the limits used for its current files with those for the next update. Changing the limits doesn't start an update.

Enter three whole numbers: the most files, the most bytes per file and the most bytes in total. They can't be higher than **32 / 262144 / 1048576**. The byte limits are separate, so a small total can limit a file more than its per-file limit.

Choose **Lower limits**, check the change, then choose **Save limits** within two minutes, or **Cancel limit change**. **Reset limits** goes back to the defaults in the same way. Editing the numbers or selecting another source cancels the change.

You can also type these commands, or say them after the assistant's name:

```text
source capture limits get "Team notes"
source capture limits lower "Team notes" 8 65536 262144
source capture limits confirm
source capture limits reset "Team notes"
source capture limits cancel
```

The name must match exactly one source. Only you can use these commands; AI can't change the limits. To choose a folder, you still use **Choose folder**.

New limits apply at the next automatic or manual update. If the folder is over a limit then, the update is rejected; nothing is cut short. If Kora can't read the saved limits, it blocks the update rather than guessing.

## Open and search a source

Select a source and choose **Open selected source**. Selecting it in the list doesn't open it.

Choose a file to see its text. To search, enter words in the search box and choose **Search**.
Search matches words, not meaning, and shows the file and line for each match, up to 8 matches. Choose **Show match** to see a match highlighted in the saved copy. Files with the same name in different subfolders are shown separately.
Kora only searches the source you opened, never other sources.

You're seeing the last successfully checked copy, not a live view of the files. If the folder has changed or can't be reached, Kora won't open the source until it can update it. If the update fails, follow the message beside the source, then choose **Refresh selected source**. Closing the page or a privacy change clears what's shown.

## One reviewed local answer

Select one or two ready sources (Ctrl+click to add a second), type a question in the question box and choose **Find excerpts**. Kora shows your question and the excerpts it found in each source, so you can check what it will use. Two sources give one combined answer. Kora doesn't use AI until you choose **Get answer**.

For example, select **Team notes** and **Release notes** and ask how their guidance differs. If either source can't be used, Kora won't answer from the other one instead. Sources with nothing relevant are labelled.

Choose **Get answer** before the check expires. The answer comes from the AI model on this PC, using only your question and the excerpts shown. No tools or online services are used. Kora checks the files for some kinds of private information, but can't catch everything. Saving or refreshing a source never lets AI use it on its own.

Kora saves your question and its answer in a new **Local context** conversation, kept like the rest of your conversation history. Nothing is sent or saved until you choose **Get answer**.

To use only some excerpts, select them in the excerpt list and choose **Use only chosen excerpts**. Check them, then choose **Get answer**.
Excerpts you don't choose aren't sent to the AI. Changing your choice means checking the excerpts again, and doesn't give you more time.
Highlighting text doesn't select it.

The check expires after 30 seconds. If it expires, no answer is given; choose **Find excerpts** again.

An answer can use at most 8 excerpts, 16 KB of excerpt text and 32 KB in total. If it's too long, Kora tells you rather than leaving anything out. If nothing matches, Kora doesn't ask the AI. If the AI model on this PC isn't set up or isn't available, Kora says so; it never uses an online service instead.

Kora's logs only record that something failed, not your question or your files.

You can also type `answer using source "Team notes": What does alpha mean?`, or say it after the assistant's name. Use the exact name of a ready source. If the name doesn't match exactly one source, select it in the list yourself.

Answers include links to the excerpts they used. Choose **Show source** to see an excerpt highlighted in the saved copy. Kora checks that the answer is saved before telling you it worked.

If something goes wrong, Kora says no answer was saved. Your question may already be in the **Local context** conversation, so check it before trying again.

Refreshing, turning off or removing the source, or closing the page, stops any answer in progress. Removing a source doesn't delete conversations that used it.

### Optional Markdown search by meaning

Ordinary **Search** and **Find excerpts** still match words without using AI.
For Markdown-only sources, you can separately choose a local embedding model
(a model that compares the meaning of text) to find relevant sections even when
your question uses different words.

1. Select one or two ready sources containing only `.md` or `.markdown` files and enter your question.
2. Choose **Load installed embedding model choices**, then select an installed embedding model.
   Loading choices reads local model information, not your question or files. Text-only and cloud models cannot perform this search.
3. Check the disclosure beside the model picker. Choose **Find similar excerpts locally** to let that model process
   your question and all sections of the selected saved sources on this PC.
   This happens **before excerpt review**, including sections you might later leave out of the answer.
4. Review the exact excerpts, optionally choose only some of them, then choose **Get answer** separately.
   Searching by meaning does not create an answer or save a conversation.

Kora combines word matches and meaning matches. Similarity is not proof that a
section answers your question. Headings, code fences, image references, authored
alt text and nearby text stay tied to their original saved locations; no image
is opened, fetched or interpreted.

This search processes at most 256 sections, each bounded to 2,048 characters and
128 lines, with a two-minute operation limit. Cancellation stops new work and
waits for outstanding work to finish. Oversized sources are refused, not partially
searched. The existing eight-excerpt and byte limits still apply.
Exact model-token budgeting is unavailable without a verified tokenizer pairing;
character and byte limits are not labelled as token counts. A model that cannot
accept a complete section fails the search rather than silently truncating it.

Vectors exist only for this search and are discarded when it finishes or stops.
There is no saved vector index, background processing, model download/start or
cloud fallback. A changed model or source invalidates the operation. If semantic
search cannot finish, use **Find excerpts** for model-free word matching.
The separate conversation-linked and voice **Find excerpts** routes remain word-based.

## Keep one knowledge source with a conversation

In the Workbench, select an Active conversation and choose **More session actions > What Kora uses to answer > Knowledge source...**. Opening the window doesn't link a source, read files or ask a question.

With Sessions visible, you can also type `session source open <session-id>`, or say `Kora, session source open <session-id>` using your current assistant name and the conversation's complete lowercase ID.
Alternatively, select one conversation there and use `session source open selected`
with the current assistant-name prefix for voice. Kora reads its name before
using the same source-window route; missing or changed selection refuses.
Names are labels, never selectors.
Kora selects that exact Active conversation and opens **Knowledge source for this conversation**. Voice reads back the conversation and the navigation-only effect without speaking source content or taking focus.
Unknown, Done or other-instance conversations, hidden Sessions, privacy closure and protected calls refuse opening. Show Sessions and choose an Active conversation first; if the readback can't be spoken, use **More session actions > What Kora uses to answer > Knowledge source...**.

The window starts by saying whether a source is linked and what you can do next; it shows only the buttons that apply. If no source is linked, choose a knowledge source, then choose **Review link**. Check the source's folder and files, then choose **Link source** within two minutes.

With **Knowledge source for this conversation** open, you can say `Kora, review source link Team notes`, using the exact name of one enabled source.
Kora reads back the conversation, source, folder, file count and exact registered version and revision. Nothing is copied into the conversation, and the link stops working if the source changes.
Then say `Kora, confirm source link` in a separate utterance, or choose **Link source**, within two minutes. Say `Kora, cancel source link` to cancel the review.
If the readback can't be spoken, voice confirmation is refused. Use **Review link** and **Link source** instead. Voice review is also refused during a protected call.

When you come back to the conversation later, Kora shows that a source is linked but doesn't open it. Choose **Open linked source** to open it.
If the source has been refreshed, turned off or removed, or can't be reached, the link stops working; Kora doesn't switch to a newer copy. The window says why, and you can choose **Review unlink** and then **Unlink source** before linking it again.

Type a question, then choose **Find excerpts**. Check the question and excerpts, then choose **Get answer**. The answer comes from the AI model on this PC, with no tools or online services.

The question and answer are saved in this conversation, not a new **Local context** conversation. Choose **Show source** to see an excerpt highlighted.
If the AI's answer can't be checked against the source, it isn't shown as an answer.
Editing the question keeps the opened source on screen. If excerpts, an answer or an error replace it, choose **Open linked source** to see the same linked version again.

To remove the link, choose **Review unlink**, then **Unlink source** within two minutes. The source and the conversation aren't changed. To keep the link, choose **Cancel unlink**. If the two minutes pass, nothing is unlinked; choose **Review unlink** to check again.
In the same open window, you can say `Kora, review source unlink`, then separately `Kora, confirm source unlink` within two minutes. Kora reads back that only the link is removed. **Unlink source** confirms the same review; `Kora, cancel source link` cancels it.
You can also ask questions by voice in this window, or in the answer view opened by `answer using source`:

```text
Kora, open linked source
Kora, find source excerpts: What does alpha mean?
Kora, get source answer
Kora, cancel source question
```

Use your current assistant name. Exactly one source question view must be open; otherwise Kora refuses rather than choosing one.
**Open linked source** opens the conversation's linked revision, or the single selected source in the global answer view. It doesn't ask AI.
**Find source excerpts** puts the question in that view and finds excerpts. Source text, excerpts and paths stay in the native view; Kora speaks only a short status.
The first **get source answer** reads back the question, excerpt count and bytes, local model use, where the question and answer will be saved, and the expiry.
Then say **get source answer** in a separate utterance or choose **Get answer** to confirm that exact review. Kora shows the answer and its citations but doesn't speak them.
Changing the question, selected excerpts, source or presentation invalidates the review. **Cancel source question** cancels it; find excerpts again to start over.
Voice answering is refused during a protected call or if the full readback can't be spoken. Use **Find excerpts** and **Get answer** instead.
If a link stops working, unlink it before linking another source. Choose **Close** when you're done.

## Refresh, turn off and remove

### Keep a source up to date

While a source is on, Kora checks changes to the folder as you work. New and removed files count, but only within the folder and subfolder scope you chose. Updates pause when Windows is locked or you're on a protected call.

- If an update can't finish, check the message beside the source. Kora can't use an older version after a failed update.
- Use **Refresh selected source** to check the folder yourself or turn a source back on. Check the files and save again, as when adding. To use a replacement folder or change the subfolder setting, remove this source and add it again.
- **Turn off selected source** stops the source being opened, searched or used for answers, but keeps its copy. Refresh it to use it again.
- **Remove selected source** shows what will be deleted. Choose **Remove copy** within two minutes to confirm. Kora never deletes or changes your original files.

You can also type these commands, or say them after your current assistant name:

```text
source turn off "Team notes"
source remove "Team notes"
source manage confirm
source manage cancel
```

The name must match exactly one registered source; Kora never chooses a different source. The same source view shows the review.

Turning off keeps the saved copy and stops answers using it; refresh turns it back on. Removing deletes the saved copy and that source's limits, without changing your original files. There is no undo.

For voice, Kora speaks the source name and those effects, plus the saved copy's size for removal. It never speaks the folder path or file contents.

Say **source manage confirm** in a separate reply within two minutes, or **source manage cancel**. A generic "yes" doesn't confirm anything. If Automatic voice replies is on, Kora opens one reply window after the readback.

Changing the source selection, closing the view, or a privacy, ownership or call-policy change cancels the review.

Voice refuses if the readback can't be spoken; during a protected call, spoken approvals must also be allowed. Use the existing native buttons outside the call instead. Adding, reading and saving a folder remain native actions.

If removal doesn't finish, a source shown as being removed can't be used. Choose **Remove selected source** again to finish. Removing one source never affects the others.
If Kora's saved copies are damaged or missing, it reports a problem rather than showing empty results. Don't delete files by hand to fix it.

Copies are kept in Kora's private app data, encrypted for your Windows account. Removing a source deletes Kora's copy, but can't remove copies made by backups or other software.

Kora still reads sources saved by older versions. It doesn't read text from images, scan your whole PC, follow unrelated folders, send files online or change your original files.
