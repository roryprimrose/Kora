# Screen capture and system inventory

Kora's model can look at your screen and read your computer's configuration when you ask it to,
for example "what's on my second monitor?", "look at the Teams window" or "which processes are using the most memory?".
Each tool asks your permission before it reads anything.

## What the tools can do

| Tool | What it reads |
|---|---|
| `context.capture_screen` | A screenshot of every monitor (the default), one monitor, or one application window |
| `screen.list_monitors` | Each monitor's display number, whether it is primary, its position, resolution and scaling |
| `system.list_applications` | Open application windows and their titles |
| `system.list_processes` | Running processes: name, ID, description, main window title, memory and start time |
| `system.list_services` | Windows services with their status and start type |

Process listings never include command lines, executable paths or user names.

### Choosing a monitor

Monitors use the same numbers Windows shows under **Settings > System > Display > Identify**.
You can also say "primary", "left", "middle", "right", "top" or "bottom". If a position is ambiguous,
for example "middle" with two monitors, Kora reports that instead of guessing.

Windows numbers come from the display's device name. They match the Settings numbers on most computers,
but Windows does not guarantee it; use `screen.list_monitors` to check.

### Choosing a window

Name the application or some words from its title, such as "Outlook" or "budget spreadsheet".
Kora picks the best match, preferring the window nearest the front when several match equally well.
Minimized and hidden windows cannot be captured.

### Kora's own windows

Kora hides its own windows from screenshots so they don't cover what you want to discuss.
Ask to "include the Kora windows" to capture them too.

## Permissions

Every tool has its own permission, separate for each model service (your local model, GitHub Copilot or Claude).
Allowing monitor listing does not allow screenshots, and allowing screenshots for your local model does not allow them
for a hosted service. The permission card offers **Once**, **This session**, **Always** or cancel, following your
session's [permission level](tools-and-built-in-skills.md). The card waits until you answer, and the request's
running time pauses while it is open. You can also answer it by voice: say "Kora, approve once", "Kora, approve for
session", "Kora, approve always" or "Kora, deny". Kora first reads back the tool and the model service it would send to.
**Always** is available by voice only where the card offers it. During protected calls, spoken approval requires
**Allow spoken approvals during calls**; Always also requires the separate default-Off
**Allow spoken Always approvals during calls** option
([spoken approval rules](session-permission-levels.md#spoken-approvals-during-calls)).

Each tool can also be switched off in the capability manager under the built-in Kora server
([built-in capabilities](mcp-transport.md#built-in-kora-capabilities)). Switching a tool on does not grant permission.

## What is sent and kept

- Screenshots are sent only to the model service handling that request, and only after permission.
  Hosted services receive the images under your hosted provider settings.
- Models need vision support to see screenshots. If the selected model can't accept images, Kora says so
  instead of sending them.
- Screenshots are kept with the session. They appear as thumbnails in the conversation;
  select one to open it full size in Details. They are deleted when the session is deleted.
- Window titles and text inside screenshots can be sensitive. Kora treats them as information, never as instructions.

Kora does not run its own text recognition (OCR) on screenshots; reading text in an image is done by the model.
