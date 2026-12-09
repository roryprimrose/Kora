# Session action permission levels

## In the session

The selected session's current level appears below its message box, for
example **Review all**. Select it and choose **Review all**, **Model review** or
**Approve all**. The level applies to that session immediately, with a session
audit record; no grant is created and no other session changes
([session choices](../src/Kora/SessionsViewModel.ChatChoices.cs)).

## In Session management

Select an existing conversation in Session management.
**Exact-session action permission level** shows its current policy.
Choose **Read current policy** to refresh an unavailable or stale observation.

1. Select **Review all**, **Model review**, or **Approve all**.
2. Select **Review change**. Check the named session, old/new level and warning.
3. Select **Confirm exact-session change**, or **Cancel review**. If the current level is already **Approve all**, **Review change** commits the exact protected change without another prompt, with a required session audit ([control](../src/Kora/SessionPermission/SessionsViewModel.SessionPermission.cs)).

Choosing a level here or reading its policy does not change permission, execute an
action, create a grant, or change another session until you confirm. Confirmation requires a fresh
original native user action and current private desktop ownership. A model/tool
callback or voice request cannot relabel itself as that native action.

## Typed and activated-voice changes

Use the exact conversation ID shown in Sessions, not its name or the foreground
window. These commands complete the same policy change without opening another
native confirmation:

```text
session permission status <session-id>
session permission review <session-id> review-all
session permission review <session-id> model-review
session permission review <session-id> approve-all
session permission confirm <session-id>
session permission cancel <session-id>
```

Alternatively, select one conversation in Sessions and use
`session permission status selected`, `session permission review <level> selected`,
`session permission confirm selected` or `session permission cancel selected`.
Voice reads back the selected name and permission choice before acting.
Confirmation remains bound to that unchanged selection, policy observation,
review and original channel; an intervening GUID review cannot replace the
spoken review. Missing or changed selection refuses; names are never matched
([selected permission owner](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs)).

Review shows the conversation, old/new level, original channel and warning.
Nothing changes until separate confirmation, within 60 seconds and through the
same channel. Activated voice requires the current assistant-name prefix on both
commands, for example `Kora, session permission confirm <session-id>`.
Permission voice commands are unavailable during protected calls; use native
controls instead. Changing channel, policy, lifecycle, private ownership or the
reviewed source requires a fresh review. Cancel discards only the volatile review.
A confirmation attempt consumes it even when the outcome is unconfirmed.

If the current level is already **Approve all**, `session permission review <session-id> <level>` commits the exact change immediately; no separate confirm command is needed. These remain original-user controls, not model tools. Unknown/stale private authority still blocks; no action or provider is enabled ([command owner](../src/Kora.Application/Hosting/SessionPermissionCommandService.cs)).

## What each level means

- **Review all**: otherwise-ungranted actions require your approval.
- **Model review**: an independently qualified, tools-disabled reviewer must
  return a valid Safe verdict for the exact invocation. Otherwise approval is
  required. No production reviewer transport is qualified in this release:
  selecting this level therefore requires user approval, not executor
  self-assessment, a hosted fallback, or a different execution profile.
- **Approve all**: Kora-owned action, script, local MCP process, protected-control, result-continuation and data-disclosure prompts are automatically approved in this session. Existing admission grants are not evaluated or consumed, and no grants are created. Every automatic approval requires a trusted session audit ([policy](../Design/Session_Permission_Levels.md)).

In Review all and Model review, an existing applicable exact grant takes precedence. In Approve all, it is not evaluated. An automatic admission
applies to one invocation only, never another action, retry, session or changed
proposal. Unknown ownership, identity, privacy, containment, authentication,
prohibited effects and unavailable execution remain blocking conditions.

External-page, MCP and hosted Copilot/Claude sends still validate exact destinations/accounts, source/proposal identities and byte bounds. In Approve all, external-page and MCP disclosure cards are skipped, with actual final-request digests audited before every physical send, including follow-ups/retries. Hosted Copilot/Claude sends never show a disclosure card at any level: choosing the hosted platform in Settings is the decision to send, and each send is audited (with the same Approve all digests when that level is active). Non-sensitive help and deterministic
stop/mute/cancel controls do not acquire an ordinary action-approval step.
Selecting a level enables no scripts, generic MCP transport or model provider.

## Persistence, Done and recovery

For an activated-voice request to the original foreground or exact named session,
**Approve all** also skips request confirmation after a shown and spoken
readback. Say **cancel** during playback or use native Cancel to stop.
Inferred/last-selected destinations and typed requests still require normal
review. The destination's exact policy is rechecked atomically with automatic
approval audit and original-text retention; any change returns to review with
nothing submitted, and audit failure blocks admission
([voice readback](session-routing.md#approve-all-voice-readback)).

In **Settings > Sessions**, choose **Default permission level for new sessions**. The device-local preference initially selects Review all and affects only genuinely new sessions, not existing ones. Session shows the current session's applied level ([settings](../src/Kora/SettingsView.axaml), [session controls](../src/Kora/SessionPermission/SessionsViewModel.SessionPermission.cs)).

An explicitly selected policy persists only
for the same Active session across restart. **Done** resets policy in its
lifecycle transaction; **Resume** does not restore the former level. Deletion
removes session policy without deleting independent Always grants.

A policy change retires pending cards, review results and undispatched
admissions from the old revision. Continue explicitly with a freshly resolved
operation; changing a level does not replay cancelled or rejected work.
Corrupt saved policy is an explicit storage error, not a default or approval.
An uncertain write requires current inspection before retry, not a rollback
claim.

Revoke grant is not stop this action. While an automatic level is selected,
a freshly resolved eligible operation can still be admitted without that grant.
Choose Review all to require approval for future ungranted actions; use the
existing cancel/stop controls for owned running work.

## Spoken approvals during calls

Settings / Calls includes **Allow spoken approvals during calls**, Off by
default. Review its device-local change, then confirm it explicitly unless the current admitted session is Approve all; that mode automatically confirms the exact change with a required session audit. Enabling
requires a fresh native review or the separately confirmed [call-settings voice route](responses-and-calls.md#reviewed-call-settings-voice-commands), with complete current/proposed value and downgrade readback. Voice always requires separate confirmation, even in Approve all; forbidden speech refuses that route. Cancel discards the proposal ([voice owner](../src/Kora.Application/ViewModels/MainViewModel.InCallFeedback.cs)).

With the setting Off, protected calls reject spoken approval without consuming
a grant or answering the pending card: **Spoken approvals disabled during call;
UI available**. Exact grants and session levels remain unchanged. Native UI
approval still requires independent unlocked ownership and presentation gates.
Call evidence is rechecked inside the exact authorization commit.

Approve all never bypasses microphone consent, memory admission, credential entry, OS/UAC/provider authentication, privileged lifecycle confirmations, hard denials, exact capture/egress enforcement or physical resource joins. Audit failure blocks automatic admission; no raw content is written into automatic approval records ([audit contract](../src/Kora.Core/Auditing/AutomaticApprovalAudit.cs)).

For exactly one live eligible tool-approval card, say **Kora, approve once**,
**Kora, approve for session**, **Kora, approve always**, or **Kora, deny**.
Always is available only when that card offers it on screen and saves the same
perpetual grant. Kora reads back the host-owned
operation before answering that same card. The actual answer channel is recorded
in the approval audit; the original request origin is unchanged. Typed equivalents
use the same exact-card checks and display the operation review.

No card, multiple eligible cards, expiry, changed authority or failed readback
refuses the reply without selecting another card or sending it to a model.

The same rules apply to running-turn check-ins: say **Kora, keep going**,
**Kora, keep going for 10 minutes**, **Kora, keep going until done** or
**Kora, stop this turn** for exactly one waiting check-in. With this setting Off
during a protected call, use the check-in buttons instead
([check-ins](settings.md#check-ins-while-a-turn-runs)).

Permission cards opened while a turn is running have no time limit. They stay
open until you answer or cancel, or until the request, session or ownership
changes, and the running turn's time limits pause while they are open.
MCP local process launch and cleanup reviews accept **Kora, approve once** or
**Kora, deny**, separately for each card. Session and Always are not offered.
Kora reads back the server, process action, executable path, held binary/directory
identity, working directory and argument count, with argument values shown on
screen only. It never speaks argument or environment values. Cleanup consent
covers only the still-owned root, not a process-tree kill. Speech/privacy refusal,
changed authority or protected-call policy leaves native controls available;
the actual voice channel is audited. External authentication prompts remain outside Kora's
voice control ([voice scope](../Design/Session_Permission_Levels.md#voice-approval-and-protected-calls)).

Bundled fixed-script package cards accept the same spoken replies and only the
scopes offered on screen. Kora reads back the package name and version, fixed
action, entry/helper identities and complete declared-file SHA-256 summary.
Speech/privacy refusal or a changed card leaves native controls available.
Protected-call settings still apply. The actual voice answer channel is audited;
separate shutdown/restart confirmation is unchanged
([package readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

Kora-owned web-page and MCP tool-call approval cards also accept these replies.
First Kora reads back the exact URL and host for a web page, or the server,
tool and card's disclosure summary for MCP. The existing speech-output and privacy
policy must permit the complete readback; otherwise the spoken reply is refused
and the card remains clickable. Approval readback names arguments, not their values;
values are not sent to a model or written into logs or audit by this route
([readback contract](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

MCP connection and selected-tool approval cards accept the same **approve once**,
**approve for session**, **approve always** (only where offered), and **deny**
replies. Connection readback names the server, exact destination and account or
local profile, and limits approval to connection and bounded discovery. Selected-tool
readback also names the tool and its schema SHA-256 summary; it does not approve an
invocation. Choosing a tool from the inventory and entering its arguments remain
separate interactions. The same readback/privacy, current-card and protected-call
checks apply ([preparation readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

MCP argument input uses labelled forms for closed tool schemas with one to four string properties, each bounded to at most 500 characters, and prompt/template lists with one to four string parameters. Required fields must be completed; blank optional fields are omitted. Speak a displayed field, then say **Kora, submit answer** after the complete readback. Other schemas keep the native JSON editor.

Submission records input, not execution approval. The original names and string values are serialized to an exact JSON object and validated before use; the separate outgoing MCP approval remains mandatory. Speech/privacy refusal, stale targets and protected-call policy still block spoken submission. Values never enter diagnostics or audit ([argument input](../src/Kora/McpNativeReview.cs), [spoken submission](../src/Kora.Application/ViewModels/MainViewModel.QuestionVoiceCommands.cs)).

MCP resource, resource-template and prompt approval cards accept the same replies
and only the durations offered on screen. Kora names the server, capability kind
and name, and argument names with **values shown on screen**; argument values are
never spoken. Selection approval does not approve an invocation. A separate content
continuation accepts **approve once** or **deny** only after a content-free readback:
server, capability kind/name, text character/line counts, block count and counts of
resource identities and template roles, plus the local or named-provider destination.
Complete content stays on screen; text, resource identities and role values are not
spoken. If speech/privacy policy forbids the readback, use the clickable card.
Denial does not undo the external read. Inventory item selection
and argument entry remain separate interactions
([capability readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

Skill MCP tool-call readback also names the skill. Tool-result continuation cards
accept **approve once** or **deny**, not Always: Kora first names the server, tool,
text character/line counts, structured-data presence and character/line counts,
and local or named-provider destination. Result text and JSON keys/values are
shown on the exact card, never spoken; the readback explicitly says it is Once-only
and that the complete result is on screen, through the same speech/privacy policy.
If playback is forbidden or incomplete, use the clickable card. Denying
continuation does not undo the already completed external read
([continuation contract](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

When a governed Submit result is for the Settings-selected provider, the MCP
readback also names that provider. Metadata consent reads back which session's
metadata will be read; it accepts Once, Session, Always where offered, or Deny.
The same exact-card rules apply to governed Submit page and MCP invocation cards
([D8e/D8f](../Design/Decision_Register.md#mcp-continuation-skill-and-always-spoken-approvals---2026-11-29-d8)).

During protected calls, **approve always** additionally needs **Allow spoken
Always approvals during calls**, a separate default-Off option beside the
ordinary spoken-approvals option. Review and confirm it from native Settings;
closing Settings discards the review. Both options must be On for voice Always,
and saving either does not enable the other
([setting control](../src/Kora.Application/Interaction/SessionPermission/MainViewModel.SpokenAlwaysApprovals.cs),
[authorization policy](../src/Kora.Core/Authorization/HostAuthorizationPolicy.cs)).

Enabling this setting does not enable listening, new speech-capture surfaces,
authentication, model execution or consent. In Review all/Model review the exact
web/MCP tool-call cards use the same spoken approval call gate; Approve all skips
their Kora-owned prompts. Automatic call detection remains unavailable where reported. Call
clearance never accepts rejected speech or replays work.
