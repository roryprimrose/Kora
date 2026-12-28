# Data storage and roaming profiles

Kora keeps conversations and device settings on your computer. Definition
files can follow your Windows roaming profile, when your organisation has
configured one. Kora does not run its own synchronisation service.

## What goes where?

- Conversations, submitted requests, answers, attachments, screenshots and reviewed memories - Usual location: `%LOCALAPPDATA%\Kora`. What to expect: Local databases and managed copies. They do not appear on another computer through Kora. Device-profile memory means this device's Kora profile, not all your computers.
- Settings, permissions, source registrations and approvals - Usual location: `%LOCALAPPDATA%\Kora`. What to expect: Small settings files and local databases. Each computer has its own choices and permissions.
- [MCP sign-ins](mcp-transport.md#external-read-only-https-servers) - Windows protects each server's saved sign-in under `%LOCALAPPDATA%\Kora\Mcp\Credentials` for your Windows account. Other programs running as you may still access it. Choose **Sign out** for that server before removing it.
- Kora instructions, prompts, skills and agents - Usual location: `%APPDATA%\Kora`. What to expect: Markdown files and declarative packages. Windows profile management may roam these files.
- User definitions shared with other applications - Usual location: Their existing personal profile folders. What to expect: Their location and your organisation's policies determine whether they roam. Kora does not move the originals.
- Diagnostics, logs and downloaded speech assets - Usual location: `%LOCALAPPDATA%\Kora`. What to expect: Local operational data, separate from conversations and definitions.

These are the usual Windows locations; managed profiles can change where
data is actually held. Some personal skill folders, such as `.copilot` and
`.agents` beneath your user folder, are not automatically AppData roaming folders.

Unsent conversation text is kept per session. When you close the conversation
window or exit Kora, it is saved in that session's private storage and comes back
the next time you open the conversation.

Private local folders protect the Windows account boundary. Not all files or
databases are encrypted: do not copy the data folder to a shared location.
Do not put passwords or secrets in definition files.

## Using Kora on more than one computer

Windows controls whether and when roaming files arrive. Signing into the same
account is not, by itself, a promise of synchronisation. Changes may not arrive
while both computers are running.

An arriving definition is not permission to use your microphone, connect to a
service or run a tool. Review the current definition on the receiving computer
and enable its use there; other source and capability checks still apply.
Changed or incomplete definitions may be unavailable until reloaded and reviewed.
After upgrading, existing definitions may also need a one-time local review.

The two computers have independent conversations and work. A task or pending
approval on one computer is not resumed on the other. Kora's local-only model
mode does not turn off Windows-managed profile synchronisation.

## When files change elsewhere

If a definition changes while you edit it, keep your draft and compare it with
the current file before saving. Choose whether to reload, keep your draft or
save a supported new copy. Overwriting needs another review.

If the catalogue cannot reload, the editor marks historical observations as
unavailable and withholds new selections without discarding your draft.
Refresh successfully before reviewing the current definition again.

Avoid editing the same definition on both computers at once. Windows may resolve
competing copies before Kora sees them; Kora cannot recover an overwritten
version that it never observed. Some network-redirected profile locations are
not supported by Kora's native definition writers.

Do not synchronise or replace Kora's live database files manually. For a managed
profile deployment, ask your administrator which folders are included.

## Retention and deletion

Conversation retention, reviewed memory, definitions, grants and logs have
separate lifetimes. Deleting a conversation does not remove your definition
files or independently retained device-profile memories.

### Screenshots

Screenshots taken by the [screen capture tool](screen-capture.md) are saved
with the conversation turn that captured them and share that conversation's
lifetime. Archiving a session keeps them; deleting the session, yourself or
through its retention policy, removes them with the conversation. The deletion
review lists how many screenshots will be removed. Viewing a screenshot in
Details does not send it anywhere again.

To keep the local database small, Kora keeps at most 8 screenshots per request,
64 per session and about 128 MB of screenshots in total. When a limit is
reached, the capture reports that the screenshot could not be kept and nothing
is shown to the model. Kora never deletes older screenshots to make room;
delete sessions you no longer need. If a saved screenshot is damaged, Kora
doesn't show it and doesn't substitute another image.

After confirmed session deletion commits, Kora finishes removing that session's
saved notice-suppression receipts even if the initiating operation is cancelled.
Other sessions' receipts and shared notice-rate budgets are unchanged. Privacy,
storage or audit failure still reports incomplete cleanup; cancellation is not
evidence that committed deletion was rolled back. Do not retry deletion
automatically; inspect the retained state and reported recovery first.

Deleting or editing a roaming definition can affect your other computers when
Windows next synchronises. It does not erase backups or guarantee removal of
offline copies.

See [Privacy, safety, and logs](privacy-safety-and-logs.md),
[Customizations](customizations.md) and [Device-profile memory](profile-memory.md)
for the corresponding controls.
