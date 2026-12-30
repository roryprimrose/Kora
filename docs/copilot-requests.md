# GitHub Copilot requests

Kora can send your conversation to GitHub Copilot models using your own GitHub
Copilot plan. When Settings select Copilot, the ordinary session **Submit** sends the
message to it. Local-only source workflows and the Local only provider mode are
unchanged. Kora doesn't switch to Copilot automatically if another service fails.

## Install the GitHub Copilot CLI

Kora runs GitHub Copilot through the GitHub Copilot CLI installed on this PC; it
never bundles one. **Settings > Models** (under **GitHub Copilot**) and
**Settings > Readiness** show whether the CLI is installed, verified and supported:

- **Install GitHub Copilot CLI** appears when it's missing. After you select
  **Install and verify**, Kora installs GitHub's package for your Windows account
  with Windows Package Manager (the same as `winget install GitHub.Copilot`).
- **Update GitHub Copilot CLI** appears when an older verified 1.x CLI is
  installed. After you select **Install and verify**, Kora runs that CLI's own
  `copilot update stable`. This also works when the CLI has updated itself before,
  which stops `winget upgrade` from replacing it.

Kora looks only in the two places winget installs it
(`%LocalAppData%\GitHubCopilotCLI\copilot.exe`, then the winget portable package
folder). It never searches PATH, uses environment overrides or asks you for a
path. Kora runs the CLI only when it is signed by **GitHub, Inc.** and is
version **1.0.129** or later in 1.x,
and checks both again after installing or updating. A CLI that isn't signed by
GitHub, or isn't a 1.x release, is never run, even to update it; reinstall it with
`winget install GitHub.Copilot`. Discovery reads the file and its signature
without running it. Installing or
updating doesn't sign in or send anything. Updating the CLI also changes the
version available to other apps that use that installation. A supported version
is required but doesn't guarantee that Copilot will answer.

## Sign in with GitHub

Open [GitHub Copilot](setting:settings.models.github-copilot.account) in **Settings > Models** to see which account is signed in.

1. Select **Sign in with GitHub** (it appears once the GitHub Copilot CLI is verified).
2. Below the button, Kora gets a short code from GitHub, shows it, copies it to
   your clipboard and opens `https://github.com/login/device` in your browser. If the
   browser doesn't open or the copy fails, use **Open GitHub** or **Copy code**, or
   select the code.
3. Paste the code on the GitHub page and approve Kora. You can see what Kora asks
   for on that page. If the code expires or sign-in doesn't finish, select
   **Sign in with GitHub** again to start over.
4. Kora then finishes setup: it confirms through the verified CLI that GitHub
   Copilot accepts your account and reads the models your plan can use. It sends no
   conversation content during sign-in. Enterprise Managed User accounts
   (logins like `name_shortcode`) are supported.

Kora uses its own GitHub sign-in.
It never pastes tokens, reuses VS Code, `gh`, Copilot CLI or environment sign-in,
or asks for a client secret. When sign-in succeeds, Kora saves the GitHub
sign-in in Windows Credential Manager for your Windows account and shows
**Signed in to GitHub as** your login. If you deny the request, the code expires,
or your account has no Copilot access, nothing is saved.

If Kora couldn't renew access, **Sign in with GitHub** removes that previous
sign-in from this PC and starts a new one. If you don't approve the request
in your browser, the code expires and you can select **Sign in with GitHub**
again.

After signing in, **Models** and the session's model picker show the shared
cached model list. Kora loads models in the background and checks enabled services
every 15 minutes; opening a menu never refreshes them. Rows and your current
choice stay visible during a check. Refresh does not sign in, replace a chosen
model or send a message. A visible chat with no choice can select an eligible
session-only default within its existing processing mode. Switching an existing
on-device chat to Copilot requires the inline processing review described in
[Choose this session's model](sessions-window.md#choose-this-sessions-model).
Open **Models > GitHub Copilot** to check automatically when the list is
missing and online models are allowed. The sign-in status and the result of
the list check are separate. To check again, use **Refresh GitHub Copilot
models** in the actions menu (the gear icon on the right).
Choose a GitHub Copilot model in [For new chats](setting:settings.providers.profile) and complete any options. Enable
**Allow online models** under **Models > All chats** and choose the **Hosted preferred** provider mode; Local
only starts new sessions on-device, and Local first uses Copilot through a
handoff after the local model is unavailable unless you explicitly review a
different processing choice for that chat. In **Sessions**, select a
conversation, enter or dictate a message and choose **Submit**. A session
override can supersede the app default.

Sign-in and **Allow online models** do not select a model or change an existing
session's on-device-only mode. If a chat cannot use its current choice, its message
names the missing selection or restriction and links to **Models**, rather
than asking you to turn models on when they are already allowed.

The exact command `sign in settings.providers.default-service` (typed or spoken) only opens
this window for the desired service; every sign-in step still needs your clicks.
## Hosted sends are automatic

When you submit a Copilot request, Kora may first check GitHub's service
information and model list using your selected account. These checks don't
send your message, conversation history, files or tool results. Kora checks
the actual model request separately before sending it.

If Kora says it couldn't start a GitHub Copilot session, the message wasn't sent to the model. Check the CLI and your sign-in under **Settings > Models > GitHub Copilot**. You can also choose a different model in the chat.

If Kora can't confirm a reply, the model may have received the message. Check the [conversation and waiting messages](sessions-window.md#when-a-message-has-no-reply) before considering a new request. Resuming a paused queue doesn't resend the failed message.

When you choose Copilot and send a message, GitHub may route it to the
Copilot service for your signed-in account's plan. Kora transmits each final
request automatically, without a byte-review window, at every session permission
level. The host still captures and bounds the final bytes and checks the exact
destination, account/model and session for each send, including a subsequent
tool-result request or SDK retry. Each send writes a security audit record; the
Approve all session level also writes its typed session audit. Stale authority,
privacy loss or cancellation stops the send. Account setup and model selection
alone never send content.

Ordinary Copilot requests have no whole-turn time limit: after each
[check-in interval](settings.md#check-ins-while-a-turn-runs) Kora asks whether
to keep going, and the turn keeps running meanwhile. While the turn runs, Kora renews the account lease
in place only while the same signed-in account and verified runtime remain current; each renewal
is audited and no content is sent for it. Successful bounded
answers are retained as ASSISTANT data in the same conversation; failed or
denied turns retain no assistant answer. Provisional answer prefixes from the
SDK are volatile: cancellation or changed authority invalidates them, and only
the validated final answer is retained.
The HTTP response is still buffered, so this does not promise
network-level token latency. Settings-routed Submit includes earlier whole original
USER messages and eligible retained ASSISTANT answers from successful turns in this
same conversation. Kora considers the newest messages first and emits them in
chronological order, omitting older whole messages that cannot fit the shared
16-item / 32768-UTF-8-byte complete envelope limit; it never shortens a message.
HOST statuses, failed/denied/cancelled turns without answers, questions, approvals,
drafts, attachments, memory and other sessions are excluded. Local-source-derived
and unknown-source ASSISTANT answers are excluded: existing records establish
eligibility for hosted answers, not for local answers. Reviewed LocalOnly evidence
is never promoted.
Local, Local first's local step, request-only profiles and customization routes
keep their existing context. Native Copilot tools, MCP, skills and agents are not
enabled by this operation.

For an ordinary conversation, Kora checks your current Copilot sign-in before using tools. If the account is missing, expired or doesn't match, or the required tool is unavailable, Kora won't silently retry without it. Each send is recorded in the security log. Size limits and [permissions](session-permission-levels.md) still apply.

Web pages, conversation details and [MCP tools](mcp-transport.md#mcp-through-ordinary-submit) require their own permission controls. For MCP, selecting the source, approving the action and sharing the result with Copilot are separate decisions.

[Choosing Copilot for one request](hosted-requests.md) doesn't give that request access to conversation tools. Session model tools remain Ollama-only.

## One selected skill or custom agent

The separate Customizations operation can submit one compatible saved source with a new Copilot request. It does not activate that source globally or change any local-only invocation.

1. In **Customizations**, select the saved skill or agent. Save or reload any unsaved source draft first.
2. Enter the exact name of an existing Active conversation in the selected Copilot target field, and enter the unchanged original task in the request field.
3. Choose **Run selected with Copilot**. Review the source location, primary file and bounded-read disclosure before choosing **Read this exact source**.
4. Inspect the complete source, native selection, unchanged task and exact target. Choose **Authorize this exact hosted copy** only if you intend to disclose this source for this one request.
5. Separately review retention and choose **Retain and submit this one request** once. This retains the original USER task and, later, the genuine ASSISTANT answer or truthful HOST outcome in the reviewed conversation.
6. Kora then sends each physical request automatically under the current account and profile. Source consent and retention confirmation remain separate decisions.

For steps 3-5, you can instead say the assistant name followed by the exact bold decision above. Kora reads the source name, kind, byte size, provider, target, complete source and original task before committing that one decision.
If speech output or privacy policy forbids playback, the spoken decision is refused and the native review remains available.

Say **Kora, Cancel selected hosted request** to decline the current review, replacing Kora with your configured assistant name. Each reply is bound to the current source, task, target, provider and owning host; changes during playback prevent commitment.
Voice authority is retained through later native choices, and the editor's protected-call restriction still applies.

The compatibility reader currently accepts one bounded UTF-8 file without a BOM: an instruction-only `SKILL.md` with only name/version/description metadata, or a reference-free, tool-free native v1 agent. Companions, scripts, references, tools, MCP, hooks, imports, model/reasoning overrides and unsupported metadata are refused rather than omitted.

The native runtime selects exactly one custom agent. For a skill, a fixed tool-free host agent preloads only the selected ephemeral provider skill; it does not paste the source into the ordinary user request or enable the native skill tool. No filesystem discovery, inferred agents or continuing selection is enabled.

Choose **Stop selected Copilot request** to request cancellation. Ownership remains held until source work, provider callbacks and sends physically join. Cancellation does not claim rollback. Source replacement/removal/disable, changed target, privacy or expired authority prevents further admitted work; inspect the exact conversation after an unconfirmed outcome rather than automatically retrying.

This operation retains the existing [lifetime and qualification limits](#lifetime-privacy-and-limitations). Deterministic native-seam tests do not qualify an installed runtime, account or model.

## Lifetime, privacy and limitations

- **Saved sign-in:** GitHub issues an access token that lasts eight hours and a
  refresh token that lasts six months.
  Kora saves both only in Windows Credential Manager, never in its database,
  settings, logs or audit records, and refreshes the access token automatically
  when less than 30 minutes remain. Sign-in, each refresh and each use are
  audited without the tokens. Any process running as your Windows account can
  read Credential Manager entries.
- **Expired sign-in:** if GitHub rejects the saved sign-in or the refresh token
  expires, Kora removes it from this computer and stops Copilot requests.
  Choose **Sign in with GitHub**. If Kora simply can't reach GitHub, it keeps the sign-in and
  tries again later. Nothing falls back to another service.
- **Sign out:** Selecting **Sign out** immediately removes the sign-in from this PC
  and stops Copilot in every session. To also revoke Kora's access on GitHub, visit
  `https://github.com/settings/apps/authorizations`.
- **Models:** Kora lists models that GitHub offers your account with a valid
  context limit. If GitHub supplies a policy for a model, it must explicitly
  allow that model. Kora checks again before use and never substitutes a
  different model. Kora refreshes enabled services' model lists every 15 minutes.
  A failed check is shown separately from a still-valid previous list; expired
  or revoked choices are unavailable. Models show the display name
  GitHub publishes. When you choose a model, Kora uses **Provider default**
  (GitHub's own choice, shown in brackets) for thinking level and the standard
  context size unless you've already chosen others the model offers; you can
  then choose an explicit level such
  as **Low** or **High**; other models keep **Provider default** only. When
  GitHub prices a model with a long-context tier, context size offers each tier
  as an exact choice labelled with its input size, such as **272K** or **1M**
  (the VS Code Context Size toggle). Choose it in the model details, Settings or
  Sessions, or say "Use the long context for this session" (or "default", or the
  label, in place of "long"). The model's notice adds the long-context price compared with
  the standard tier, for example "1M context costs 2x the 272K input price and
  1.5x its output price per token". Larger context uses more of your Copilot
  plan. Before anything is sent, the runtime must confirm it applied the chosen
  tier; if it doesn't, or GitHub no longer offers that tier, the session says the
  model is unavailable and nothing switches to another size. Models without
  tiers keep **Provider default** context. Kora keeps any warning or notice GitHub
  publishes for a model, such as data retention or an upcoming change, and its
  billing multiplier, as display-only details. Your saved model choice keeps
  working across restarts, and when GitHub adds, removes or renames other
  models, as long as the same account still offers the chosen model unchanged.
  A new name has no effect. A changed notice, billing multiplier or tier price
  keeps the choice usable and shows **Changed** on the session's model chip, with a
  note in **Settings > Models**. A changed account, a removed model, or a
  change to the chosen model's thinking levels (including GitHub's default),
  context window, context tiers or image support makes the saved choice
  unavailable until you choose again. A model gaining tiers therefore needs one
  new choice. Kora never substitutes another model or tier. Choices saved before this
  version keep the earlier rule, where any change to the set of models makes
  them unavailable, until you choose and save again.
- **Runtime:** the verified runtime file is held read-only while Kora uses it, so
  it can't be replaced underneath Kora. Updating Copilot is picked up the next
  time Kora re-checks. Runtime working, state and temp directories are newly
  allocated beneath Kora's device-local root with current-user-only permissions,
  separate from your workspace and ordinary Copilot state. Kora starts an owned
  stdio process for sign-in and a separate owned runtime per turn, passing only
  system and temp paths as its environment. Incidental runtime files may remain
  there; this is not proven no-write containment.
- **Usage:** Copilot usage counts toward your GitHub Copilot plan. Kora does not
  enforce a monetary cap. The runtime's all-path network, storage and lifecycle
  qualification remains incomplete.
- Missing sign-in, catalogue, compatible runtime or hosted policy fails
  explicitly without substitution or automatic installation. A failed process
  stop remains non-quiescent and blocks further use.