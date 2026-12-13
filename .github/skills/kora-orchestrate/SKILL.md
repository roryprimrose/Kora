---
name: kora-orchestrate
description: 'Use for Kora child-chat orchestration, delivery starvation, stalled owners, reservations, and finite message-driven coordinator turns. No automation.'
---

# Kora event-turn orchestration

## Runtime

Runtime support: `LocalOnly`. Requires a local Windows checkout and discovered host session tools; no Azure SRE-native execution adapter is supplied. Scripts validate local inputs, not host configuration or authority.

## Version selection and preservation

Recover the actual state version before choosing a protocol. The
[opt-in version10 contract](./README.md#opt-in-version10-lifecycle) separates
immutable work history, current reservation custody, execution grant generations,
logical closure and optional physical cleanup. Loading/merging is not adoption.
Versions1-9 retain the legacy events, slot/cleanup rules and anchors below.

For version10 use only `lifecycleProjection` and `lifecycle` commands from the
[registry](./scripts/registry.cjs). Register, allocate custody, dispatch once,
then verify actual attachment and `validateSourceGrant` before source operations.
An allocated reservation is not execution permission. Every source continuation,
amendment, compatibility decision, repair, recovery, exclusion and cleanup reads
that same projection. Legacy continuation/supersession rules cannot bypass it.

Actual final human/holder/independent host evidence remains mandatory. UNKNOWN
is not zero, a digest is not consent, and cooperative fences are not OS isolation.
Bind affected revisions; unrelated bookkeeping need not force reapproval, but
every persistence write still needs the actual global checkpoint revision.

Publication alone is not closure. Version10 closes only after joined terminated
grants, durable bytes/refs/history, verified delivery (or explicit cancellation/
abandonment) and exact remaining custody disposition. Retained worktrees/chats
do not consume delivery capacity after logical closure. Repeated A-to-B-to-C
transfers and same-PR repair require fresh bounded grants, never old-grant revival.
Physical cleanup is separate, explicit and optional; no automatic deletion,
archival, expiry reclamation, queue daemon or live adoption.

## Scratch usage

`SkillName=kora-orchestrate`; `RepoRoot` is the owning control workspace.
Verify its `.scratch/` ignore rule, then use native filesystem operations for
absolute assigned receipt/checkpoint paths. Preserve active/resumable records
outside any removable worker worktree. Tool-owned/host-managed paths are exempt.

## Bootstrap and transport

1. Discover the exact coordinator chat and existing related owners using host
   session tools. Include nested chat IDs, not just the enclosing session.
2. Recover the registry; do not start a second workflow for the same owners.
   Verify repository-owned `.scratch/` is ignored before writing checkpoints.
   Use an absolute `.scratch\orchestration\<coordinator-id>` path outside any
   worktree scheduled for removal. Pass that path and required access to children.
3. Discover supported session/messaging tools. Related chats use
   `currentSession`; set an explicit workspace and isolation for worker writes.
   Do not use blocking subagents, synchronous waits, or automatic replacements.
4. Record requested/effective model settings separately. Request `gpt-6.1-sol`
   for workers. Apply the worker agent/high effort only through supported host
   controls; the current `create_session` API has no agent/effort parameter.
   Loading a contract in prompt text does not select its profile. Unexposed
   effective settings are permitted but must remain `UNVERIFIED`.
5. Reserve the reusable planner before launch. Give it the
   [planner contract](./planner.md), exact return address, registry exclusions,
   current source, separate available capacities, and a bounded scan frontier.
   Require STARTED and incremental reports, not a blocking whole-pass result.
6. Finish bootstrap after dispatch. Do not hold the coordinator turn open
   awaiting STARTED or worker completion. Persist `enabled=true`; ending a turn
   must not archive the coordinator or disable the workflow.

Every child report uses host messaging before the child ends. Read coordinator
status immediately before sending: **steer an active turn; queue a separate
turn when idle**. Record the returned message ID/status. If steering is refused
because the target became idle and no delivery occurred, queue once. Do not
blindly replay an ambiguous send. Event IDs make retries idempotent.

Queue success proves acceptance, not consumption or idle resumption. On a genuine
event, read a known child's context/status to recover missing reports. Do not
poll. Inactivity means suspect, not stopped; retain ownership. If no child report,
host notification, or user event arrives, this workflow cannot wake itself.
Report `AwaitingExternalEvent`, not guaranteed continuous operation.

## Decision ownership

The scope-owning child asks clarification, approval, failed-check and continuation
questions through its own structured blocking tool. Before asking, it reports
`AwaitingUserDecision` and the affected scope/dependencies; afterward, it reports
the actual answer or unresolved outcome. Pause affected work and retain ownership.
Independent work may continue.

The coordinator does not present a child's form, synchronously wait for its
answer, or treat child-held work as a coordinator-owned continuation gate.
Assign cross-scope decisions to a named child where possible; the coordinator
asks directly only for genuinely coordinator-owned bootstrap or orchestration
decisions. Do not transfer an unanswered child question to bypass unavailable
or automatic input, or re-ask an already answered scoped question.

Include question ownership in every assignment: **You own blocking questions
for this scope; ask through your own structured tool, report affected holds and
the outcome, and do not ask the coordinator to present your form.**

These routing rules do not grant source authority, release reservations or
weaken human approval, native authentication, cancellation or safety requirements.
Any scope change still follows the applicable registry protocol before writes.

## Registry and deterministic decisions

### Scope/source authority and quiescence

The human user and coordinator may post in any coordinator, planner or worker
session at any time. User messages, coordinator status messages and answers to
blocking `ask_user` questions are never scope/source authority. They do not
widen scopes, resume writes or invalidate quiescence. Never ask users to promise
silence or attest that they have not posted. An explicit human proof decision
may satisfy a transaction's human-decision requirement; it is not a source grant.

For all versions, `pendingInstructions` counts **unconsumed coordinator
scope/source-authority instructions**, not total transport messages.
`processingInstructions`, where present, counts the processing subset of that
same authority set. Preserve field/schema names, including
`enumerated-pending-zero`; enumeration means authority reconciliation, not sender
enumeration. Establish zero from the coordinator's own sent-instruction readback
(exact IDs/revisions, accepted transaction/action and delivery disposition)
plus the owner's consumed-instruction record (consumed or explicitly rejected
IDs/revisions and no remaining earlier authority). Message acceptance alone is
not consumption; a sender list, empty transport count or user silence is not proof.

Reconcile earlier broad assignments/continuations, including ambiguous sends.
Only an accepted transaction **plus a separate exact coordinator continuation**
naming the accepted checkpoint/scope revision (or version10 grant/revision) may
widen or resume writes. A proposed proof, whole-proof acknowledgment, user
answer or informational post cannot substitute. Initial bounded launch still
requires its recorded dispatch/attachment and actual source ownership.

UNKNOWN and the existing human-approved fence routes apply only to genuinely
unknown **authority**, such as stale broad source instructions whose consumption
status cannot be reconciled. Unavailable total queue/sender enumeration or the
possibility of ordinary posts is not unknown authority. Keep exact proofs,
whole-proof acknowledgments, frozen unions, separate continuation, existing
fences and cleanup proofs; never infer source stop/join or physical enforcement
from authority counts. See [zero versus UNKNOWN](./README.md#pending-zero-versus-unknown-reconciliation).

Use [the registry reducer](./scripts/registry.cjs) for every state change. It
enforces pool limits, duplicate ownership, overlapping scopes, freshness,
publication-before-release, coalesced discovery, and paused-state dispatch.
It does **not** verify GitHub, filesystem, host configuration, or receipts:
the coordinator must derive its verified inputs from concrete child evidence.

The CLI reads one JSON object from standard input and writes one JSON result;
it never schedules, sends messages, accesses a registry/network, or persists files.
Initialize with `{"operation":"init","coordinator":"<exact chat>","head":"<main SHA>","mode":"observe"}`.
`observe` is the default and never emits implementation launch actions.
Use `"mode":"delivery"` only with recorded user ready-PR/repair authority.
Authority is fixed at initialization: do not silently promote a discovery pilot.
If source is not yet known, explicitly use `"head":null`: reserve/start the
planner immediately, but admit no candidates until its verified SOURCE_CHANGED
report supplies a `refresh` head. Do not inspect production yourself or invent
a SHA merely to bootstrap the registry.
Subsequent input is `{"state":<checkpoint>,"event":<event>}`.

Example using an approved absolute scratch input path:

```powershell
Get-Content -LiteralPath $InputPath -Raw |
    node .\.github\skills\kora-orchestrate\scripts\registry.cjs
```

For live operation use the [durable checkpoint CLI](./scripts/checkpoint.cjs),
not a conversation-only JSON blob. It wraps the same reducer with an atomic
checkpoint, exclusive write lock, expected revision, and pending-action journal.
It has no timer, scheduler, network, session tool, or autonomous execution.

Pass the absolute approved scratch checkpoint path as its only argument, and
one input object on stdin:

```powershell
Get-Content -LiteralPath $InputPath -Raw |
    node .\.github\skills\kora-orchestrate\scripts\checkpoint.cjs $CheckpointPath
```

- `init`: `expectedRevision=0`, coordinator, head, and authorized mode.
- `read`: no mutation; recover state, revision, action journal and event times.
- `apply`: current `expectedRevision` and one reducer `event`.
- `ack`: current `expectedRevision`, `actionId`, `status=done|blocked`, and
  concrete `evidence` (exact child/message identity, verified result, or blocker).

Never treat a pending action as a successful send. Reconcile unknown results
through the exact host chat before acknowledging. A lock failure or stale
revision is an explicit ownership/concurrency blocker; do not delete another
writer's lock or overwrite state. Atomic replacement failure preserves the old
checkpoint. This local helper is synchronous and exits after one operation.

Persist the returned state and pending actions before carrying out those actions.
Keep action statuses, host message IDs/revisions, and receipt links beside that
state in session storage or approved scratch. One coordinator is the only
registry writer. On resume, reconcile pending actions before replaying anything.
Ambiguous launch results retain the reservation: inspect known sessions before
any retry. A reserved item without an attached owner is not permission to create
a second child.

| Event | Required inputs / action |
| --- | --- |
| `planner` | Attach its exact `owner`; at most one reusable planner. |
| `reserve-planner-replacement` | Explicit current-revision user authorization and verified terminal old owner/pass; emits standby initialization only. See [authorized recovery](./README.md#explicit-user-authorized-planner-recovery). |
| `replace-planner` | Exact reservation, unused distinct owner, freshly reverified old proof and verified new standby; emits exactly one pass+1 discovery with retained frontier. |
| `candidate` | Planner `owner`, assigned `pass`, `key`, unique `outcome`, `pool`, `kind`, `head`, `scopes`, admission `evidence`; repair also requires `pr`. |
| `revalidate-candidate` | Active planner `owner/pass`, existing unowned candidate `key`, complete `expectedItemDigest`, current `head`, canonical complete `scopes`, fresh `evidence`, `manifestComplete=true`. Atomic current-checkpoint apply; held conflict rejects without mutation. See [same-key input and migration](./README.md#same-key-unowned-candidate-revalidation). |
| `adopt` | Existing worker `owner` and the candidate fields, with concrete exclusive-ownership evidence; no new launch. |
| `attached` | Reserved `key`, exact worker `owner`, and optional assigned `pr`. |
| `launch-blocked` | Unattached reserved `key` and explicit `reason`; retain slot, scope and unknown launch evidence. |
| `published` | Worker `owner/key`; coordinator-verified `proof`: matching `pushedHead/remoteHead`, `pr`; ready also `ready=true`, `enrolled=true`. |
| `blocked` | Worker `owner/key`, explicit `reason`; retain slot and scope. |
| `refine-scopes` | Attached stopped running/published `owner/key`, `expectedScopeRevision`, complete versioned `proof` and fresh exact-owner `acknowledgment`; shrink only, retain ownership and cleanup. See [exact input and sequencing](./README.md#shrink-only-reservation-protocol). |
| `extend-scopes` | Attached running nonretired `owner/key`, current `expectedScopeRevision`, complete actual/planned/preservation, temporary pause, exact additional union/exclusivity `proof` and fresh whole-proof `acknowledgment`. Coverage only; continuation is separate. See [mutable input and migration](./README.md#active-mutable-owner-scope-extension). |
| `recover-scope-incident` | Opt-in same-owner prospective coverage; exact incident/current proof, fresh owner acknowledgment, new human decision and independent supplied host readback. No actions or blocker clearance. See [exact input and UNKNOWN fencing](./README.md#explicit-human-authorized-scope-incident-recovery). |
| `renew-recovery-continuation` | Explicit same-owner unchanged-grant/source/scopes/fence renewal for compatible main advancement; fresh current item/revision/held guards, complete independent compatibility readback and whole-proof owner acknowledgment. No actions or new authority. See [renewal input and sequencing](./README.md#same-owner-continuation-renewal). |
| `supersede-write-reservations` | Versioned whole `proof` and explicit human `authorization`, bound to the current durable revision/source/coordinator, complete candidate and every exact prior holder. Local-ledger activation only; external preparation never launches. See [exact input and limitations](./README.md#exact-path-write-reservation-supersession). |
| `completed` | Published worker `owner/key`; verified cleanup `proof`: matching `remoteHead`, `stoppedWriting`, `worktreeAbsent`, `branchAbsent`, `pendingInstructions=0`. |
| `pass-ended` | Planner `owner`, assigned `pass`, `readyExamined=true`, `repairExamined=true`, boolean `inventoryComplete`, unique nonempty trimmed string array `remainingFrontier`, boolean `remaining = (!inventoryComplete || remainingFrontier.length > 0)`; optional shortage receipt. |
| `refresh` | Verified current `head`; invalidate stale undispatched candidates and coalesce discovery. |
| `pause` | Disable dispatch, notify owned children; retain unfinished ownership. |
| `handoff` | Paused workflow, exact `fromCoordinator/toCoordinator`, verified stopped old-owner addresses and `pendingInstructions=0`; retain reservations and stay paused. |
| `resume` | Exact coordinator `owner`, `authorityConfirmed=true`, explicit `discover=true|false`; preserve authority mode. |

Each event needs a unique `id`. Unknown/malformed events fail explicitly.
Resume clears cached source freshness. Retained candidates cannot dispatch until
the planner supplies a newly verified source `refresh`; retained owners remain
reserved while that discovery runs.
Initial source discovery belongs to the current pass; unchanged source reports
do not request another pass. Use `refresh` with `rescan=true` only for an explicit
new eligibility/ownership refresh request, not an empty liveness message.
Only admitted, currently eligible proposals become `candidate` events. Keep
parked product/authority/prerequisite proposals alongside the checkpoint; do not
insert them into the dispatchable backlog until their blockers are resolved.
Canonical scopes are repository-relative Windows paths, with no globs or `..`.
Name directories when exact file scope is not yet known; broad scopes deliberately
exclude conflicting work. Scope expansion requires reconciliation before writes.
For a mutable running owner, use `extend-scopes` only after fresh complete
temporary-pause/current-union/exclusivity/owner proof. Preserve all original
scopes and blockers, persist the accepted grant, then issue continuation
separately. Neither a proposed union nor acknowledgment alone authorizes writes.
This does not replace product/effect authority or qualify runtime.
For a non-incident closure omission with genuinely unknown source authority, use only
the [explicit human-approved version-2 extension](./README.md#explicit-human-approved-unknown-extension).
Keep UNKNOWN counts; independently establish same-owner source pause/all-work
join and a fresh effective source-authority revocation fence. Freeze complete
item/source/revision/union/exclusive guards; require the actual owner's whole-proof
acknowledgment, new human decision over proof plus acknowledgment and separate
host readback. Fixtures, digests and implementation approval authenticate none
of these facts. All actual writes must already be covered by original scopes.
Acceptance preserves blockers/history and emits no actions. Later exact
continuation must separately pass `validateScopeExtensionContinuation` against
current item/source/guards and latest coverage/fence with fresh owner response;
the host still owns consent, enforcement and delivery deduplication.
Do not silently drop a mutable fence through later zero claims. Other protocols
retain their pending-zero requirements; missing live evidence withholds writes
([exact schemas and synthetic input](./README.md#explicit-human-approved-unknown-extension)).
After accepted refinement the original owner's source writes are permanently
retired, including inside its retained scopes. Refinement is not reconciliation
for expansion or permission to restart. It preserves slots, PRs, publication,
blockers and cleanup obligations; only disjoint independently admitted work can
gain eligibility. Never infer an acknowledgment or stopped state from idle.

For an incidental unauthorized write, ordinary extension remains forbidden.
Use only [explicit incident recovery](./README.md#explicit-human-authorized-scope-incident-recovery)
with new final-proof human authority and independently observed live pause/join.
UNKNOWN authority pending/processing counts remain UNKNOWN; the separately typed
human-approved source-fence mode requires an actually established same-owner
revocation epoch/nonce, not an idle status, digest or receipt alone.
Recovery preserves dirty/restored history, unauthorized provenance, owner and
blockers; it emits no actions. Later exact continuation must revalidate the
accepted current grant/fence using `validateRecoveryContinuation` and real host
authority. Stale broad instructions cannot restore authority. Missing host
proof withholds continuation; deterministic helpers do not authenticate consent.

Unrelated main advancement is not permission to discard or rewrite an accepted
grant. Use [explicit continuation renewal](./README.md#same-owner-continuation-renewal)
only after fresh independent whole-change compatibility/source/exclusivity
review and the same owner's complete acknowledgment. Version-2 continuation
binds the latest durable renewal at its immediately following checkpoint revision;
it retains source base, recovered scopes, UNKNOWN counts and the original fence,
emits no action and still confers no execution authority. No automatic fallback.

For [accepted exact-path supersession](./README.md#exact-path-write-reservation-supersession), use exported `heldReservations(state,key)` for effective planner/worker/external-consumer exclusions, never subtract ancestors or overwrite historical item scopes.
Original owners keep publication, blockers, slots and cleanup; derived prior source retirement is permanent even when the legacy item flag is false.

Only a verified controlling single ledger can activate a transfer. Complete external snapshots can be recorded as nonactivating preparation; retain all their effective guards and withhold the beneficiary. No snapshot, merged publication, supplied receipt string or digest proves fresh human authority, host quiescence or a live authority handoff. Unknown facts stay unknown.

For published local holders with genuinely unknown source authority, use only
[human-fenced supersession proof version 2](./README.md#human-fenced-local-holder-handoff).
Retain literal UNKNOWN; require complete current state/beneficiary/holder history,
effective guards, preserved bytes, actual stopped/joined commands, fresh cooperative
authority-revocation fences, every whole-proof owner response, a new exact human
decision and independent host readback. No receipt, UI/idle/sender list, implementation
approval or digest authenticates these facts or proves queue drain/OS enforcement.
Acceptance emits no actions, releases no slot/blocker/cleanup, permanently retires
each entire prior source identity and keeps remaining exclusions/history/publication.
Separate current execution authority and ordinary guarded dispatch/attachment plus
actual new-owner/source verification remain required. External preparation cannot
use this path; verified-zero revocation, cleanup, shrink and handoff remain unchanged
([exact schemas and synthetic example](./README.md#human-fenced-local-holder-handoff)).

`launch` actions already hold reservations. Send the relevant worker contract,
one bounded assignment, publisher/authority, exclusions, scratch, and return
address. Record the created chat through `attached`. Do not infer agent selection
from the contract link. Independent pool dispatch must continue when another
pool contains blocked workers.

Generate production launch arguments with [worker-launch.cjs](./scripts/worker-launch.cjs)
using one JSON stdin object containing `state`, the recorded `action`, and
`settings`: `repository`, `publicationAuthorized=true`, absolute
`controlWorkspace`, `productionWorkspace`, control-owned `scratch`, and optional
verified `expectedPublisher`. Read its one JSON result, then pass those arguments
to the supported host create-session tool. This helper does not create sessions
or prove source/GitHub/host settings; it rejects observation authority, stale or
attached reservations, unsafe receipt paths, and control-checkout production use.

Workers have separate isolated worktrees (`worktree=true`) and asynchronous
related chats (`currentSession`). The exposed host `independent` option is only
for work unrelated to the current plan; do not pretend coordinated workers are
unrelated to obtain standalone sessions. Execution/file isolation is required;
standalone session isolation remains a distinct host capability.

`discover` starts one bounded pass; `steer-planner` coalesces changed state into
an active pass. Send its numbered `pass`, current reservations, free capacities,
and changed keys. When the action has `frontier`, forward its `inventoryComplete`
and `remainingFrontier` unchanged; absence means legacy inventory is unknown,
not complete. See [structured inventory](./README.md#structured-planner-inventory).
Reject delayed reports from earlier passes without ending the
current pass or changing its frontier.
Ready-feature candidates precede maintenance within the delivery backlog.
Maintenance waits for the finite discovery pass to finish so early maintenance
reports cannot occupy all slots before feature candidates arrive. Feature and
repair candidates dispatch incrementally without waiting for the whole pass.
Every pass examines both pools, even when repair capacity is full.

### Terminal planner report and serialized next turn

A matching final PASS_ENDED with both examined flags, final receipt, numbered
pass, `inventoryComplete`, `remainingFrontier` and consistent `remaining` is the
event for the planner transition. The reducer validates and retains the latest
metadata as optional `planner.frontier`; do not infer it from prose or shortage.
Do not
wait for a later host `complete` status before queuing the next pass: that later
status may not produce another coordinator event.

After validating that terminal report, apply `pass-ended` once and persist the
resulting discover action. Send the next pass with `delivery=queue` to the
**same planner chat**, even if its previous turn still shows `inProgress`.
This is an intended separate turn, never steering permission to begin a new
pass inside the old turn. Host queue serialization prevents overlapping
execution. Retain the returned message ID/status and accept STARTED only for
the assigned pass; do not create another planner or replay an uncertain send
outside the [explicit user-authorized recovery protocol](./README.md#explicit-user-authorized-planner-recovery).
If the host cannot serialize queued turns, report `UnsupportedQueuedTurns`
instead of automatically replacing the planner or assuming safe overlap.

Recovery is never a liveness response. Only an explicit user decision bound to
the exact old owner/current pass/revision permits `reserve-planner-replacement`,
after independently verified archived/error/admission-rejected terminal state,
actual stopped writing and reconciled authority zero. Persist the standby-only
action before creating one replacement; an ambiguous launch retains that
reservation. Do not scan in standby. Reconcile all old-planner pending actions
and verify the standby initialization result before `replace-planner`.
Freshly reverify both owners; attach once, forward the persisted frontier and
queue the one pass+1 discovery. Keep the coordinator as sole checkpoint writer,
retain retired-owner history and reject old-owner reports or reuse.

This rule only schedules the next read-only pass. It does not release file
ownership, archive a child, or weaken worker publication/cleanup proof.
Interim `productionWrites=false` is not terminal `stopped_writing=true`.
If a report is missing, inconsistent, or from an obsolete pass, retain ownership
and reconcile only on a genuine event; do not infer completion from silence.

For legacy versions1-9, after publication preserve ownership; after proven cleanup, archive the exact
worker chat, communicate released capacity to the planner, and refill. Cancel
superseded pending authority instructions using exact IDs/revisions before replacement
or archival. An already-processing instruction requires steering, not fictional
cancellation. Never archive an enclosing session containing other owners.

When a pass has no remaining unexamined scope and no changed state, do not repeat
it to keep the chat alive. Park evidence-backed shortages. Finish the event turn
with the workflow enabled and wait for genuine notifications.

## Interruption

On explicit interruption, apply `pause` before sends. Stop dispatch, cancel only
owned pending assignments, steer active owners to pause safely, and record their
actual stopped-writing state. Preserve unfinished work and receipts. Do not
delete worktrees as interruption cleanup or affect unrelated sessions/processes.
For a caller-created genuinely new standalone session, follow
[the handoff contract](./handoff.md). Freeze old authority and verify stopped
owners before adopting the same checkpoint; never create a second live registry.

## Learnings

Before any dependency command inspect and reserve the complete affected tracked
manifest/lock/license-notice closure, including all solution-project locks the
command restores even without source edits. Direct project references alone
are not that closure; see [the worker rule](./worker.md#implementation-and-publication).

Keep original grant provenance immutable while explicitly renewing current
compatibility when unrelated main advances. A current-main mismatch requires
fresh evidence, not permanent stranding of unchanged work or an ignore-main
switch; see [same-owner renewal](./README.md#same-owner-continuation-renewal).

## Validation

Run the dependency-free [regressions](./scripts/registry.test.cjs):

```powershell
node --test .\.github\skills\kora-orchestrate\scripts\registry.test.cjs .\.github\skills\kora-orchestrate\scripts\checkpoint.test.cjs .\.github\skills\kora-orchestrate\scripts\worker-launch.test.cjs
```

See [runtime evidence and limitations](./README.md). Deterministic tests do not
establish client loading, effective reasoning effort, or idle callback delivery.
Use the [delivery trial contract](./trial.md) when a user authorizes an observed
production run. It measures actual delivery instead of counting launched chats.
