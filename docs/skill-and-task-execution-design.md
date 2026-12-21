# What a skill can run

Reading a skill, saving it or turning it on doesn't give it permission to act. Check what the skill will do, which files it uses and how long your permission will last. Cancel if you don't recognise the action or the source.

To get started, [run a built-in skill](tools-and-built-in-skills.md#run-a-built-in-skill) or [create your own guidance](owned-skill-authoring.md). If a script stopped, [check the message Kora showed](troubleshooting.md#a-script-didnt-run-or-stopped).

## Built-in commands and the trusted host

Built-in commands such as `help` work without AI or PowerShell. A model can suggest an action, but that suggestion isn't permission. Answering a question to clarify your request isn't approval either.

### Script-preserving fixed-action bridge

**Lock the machine**, **Shut down the computer** and **Restart the computer** use built-in scripts. Check [PowerShell for built-in skills](tools-and-built-in-skills.md#powershell-for-built-in-skills) first. The protected copy must be **Prepared**. Installing PowerShell alone isn't enough. If the copy is missing, changed or not ready, Kora won't use another way to run the action.

1. Check the action and the complete set of files in the review. A package is the skill and the files it uses. Opening the files doesn't approve them.
2. If Kora asks for permission, choose [how long it lasts](#execution-grants) or cancel. For a spoken review, wait for the full readback before saying `approve once`, `approve for session`, `approve always` or `deny`. Use the on-screen controls if the review can't be read aloud. [Spoken approvals during calls](session-permission-levels.md#spoken-approvals-during-calls) have extra restrictions.
3. For shutdown or restart, save work in other apps first. Check the affected work in Kora. Choose **Confirm shutdown** or **Confirm computer restart** separately using the original request channel. You can cancel during the 30-second countdown. Cancelling before Kora sends the request stops it from asking Windows to turn off or restart.

Locking the PC doesn't use the power countdown. A model can suggest a lock for review. A model suggestion to shut down or restart only opens the files for inspection.

Kora checks earlier permission again if you choose **Run in last reviewed control session**. Without a specified session, Kora starts a separate one for the action. It doesn't reuse expired permission.

Windows may accept a power request without completing it. Kora can't promise to save other apps' documents or force them closed. A script finishing doesn't prove that Windows completed the action.

## Script review and versioning

Check the task, the script and all the helper files shown in the review. Kora checks that the files it runs match the ones you reviewed. A checksum identifies the contents of a file; it doesn't prove the file is safe.

Changes to a shared helper invalidate permissions for every skill that depends on it. Restoring an older copy doesn't restore those permissions. Review the changed version before allowing it again.

For scripts suggested by a model, see [Scripts and their permissions](tools-and-built-in-skills.md#scripts-and-their-permissions). Permission for a built-in skill doesn't cover other scripts or programs.

## Skill management

Use [Customizations](customizations.md) to inspect a skill. Built-in files are read-only. Saving your own guidance doesn't install a program. Enabling a skill and running it are separate choices.

### Local Markdown-reference skills

Some shared skills use up to four extra text files written in Markdown. For a skill without extra files, you can [use its name](commands-tasks.md#invoke-an-instruction-only-skill-by-readable-name).

1. Check the list of files. Choose **Authorize only the exact declared local Markdown reads** to let Kora read those files, not run the skill. With that list waiting for review, `shared skill review invocation` also confirms only the reads.
2. Review the whole skill and each extra file. Use `shared skill enable` for the reviewed version. This lasts for one request on this PC and expires after two minutes.
3. Use `shared skill targets` to list active conversations and `shared skill target <conversation ID>` to choose one. Enter `shared skill request <original text>`.
4. Use `shared skill review invocation` to check the complete request. Only then use `shared skill confirm invocation` to send it. The conversation keeps your request and the answer or status. Kora doesn't repeat the request automatically.

This use allows one on-device answer, no tools and no online service. Kora waits for the complete answer rather than showing partial text. A changed file, closed review, withdrawn permission or lost private access requires a new review. Cancelling prevents late answers from appearing, even if the model takes time to stop.

For this format, each extra file must be a nonempty UTF-8 file inside the package, at most 16 KiB. The complete package must fit 64 KiB. Kora won't load only part of a package or follow nested, undeclared or executable references. The complete model input must also fit 32,768 bytes. The request has at most 15 seconds, less if the review expires sooner.

## Execution grants

When Kora offers a choice, select the shortest permission that meets your needs:

- **Once** allows this exact action once.
- **This session** covers the same action in the named active session.
- **Always** continues until you remove or change it or Kora revokes it. It doesn't expire when the session ends.

You can [inspect saved permissions](settings.md#permission-grants). An earlier record doesn't prove the permission still applies. A program's name or location alone doesn't permit different commands, privileges or network access.

## Task execution gate

Before starting, Kora checks the reviewed files, permissions, privacy, access to the current Windows session and its ability to record the action. If it can't verify a required safeguard, the action stays unavailable. A [session permission level](session-permission-levels.md) can't bypass these checks or turn on a missing script runner.

PowerShell by itself doesn't isolate scripts from your files, accounts or network. A timeout doesn't prove that nothing was sent. Stopping work can't undo changes already made. If a result is **Unknown** or **Unconfirmed**, check the original conversation and the affected app before doing anything again.
