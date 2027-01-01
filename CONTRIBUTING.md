# Contributing to Kora

Thank you for helping improve Kora. Issues, design discussion, documentation,
tests, and focused pull requests are welcome.

## Contribution terms

Kora is source-available under the
[PolyForm Shield License 1.0.0](LICENSE), not an OSI-approved open-source
license. By submitting a contribution, you confirm that:

- you have the right to submit it;
- your contribution is provided under the repository's PolyForm Shield 1.0.0
  terms; and
- it does not knowingly introduce code, assets, models, or other dependencies
  whose terms conflict with Kora's license or intended distribution.

Public forks may be used to develop and propose contributions, subject to the
license. Do not market or provide a fork as a practical substitute for Kora.

## Extending Kora

Start with [product admission](Design/MVP_Scope.md#feature-admission): identify the approved outcome, concrete user scenario and host-versus-extension rationale before choosing a code layout.
New material scope and retired-work revival require an explicit product decision; repairs and proportionate usability within approved outcomes do not. Tests and implementation readiness cannot substitute for this decision.

Read [Extending Kora](EXTENDING-KORA.md) for the tool/skill/prompt/instruction/agent
decision guide, layer boundaries and delivered versus gated functionality.
Use the [Tools guide](src/Kora.Tools/README.md) for action classes and gateway/DI
wiring, and the [Definitions guide](src/Kora.Definitions/README.md) for explicit
catalogue registration, immutable resources and package validation.
These are contributor navigation guides; the linked design documents remain
the authoritative policy sources.

## Run a Debug build

On Windows, install Git, PowerShell 7 and the SDK selected by
[global.json](global.json), then run:

```powershell
.\run.ps1
```

The [launcher](run.ps1) fast-forwards the current branch from its configured
upstream, restores dependencies and tools, builds the desktop app in Debug and
runs it. It stops on failure and never stashes changes, rebases or creates a
merge commit. Use a branch with an upstream and resolve any conflicting local
changes before retrying.

To keep your current source without pulling:

```powershell
dotnet restore .\src\Kora\Kora.csproj --locked-mode
dotnet tool restore
dotnet build .\src\Kora\Kora.csproj --configuration Debug --no-restore
dotnet run --project .\src\Kora\Kora.csproj --configuration Debug --no-build --no-restore
```

Verify that startup completes and Kora's configured window or tray interface is
available; a briefly running process alone does not prove successful startup.
For an unexpected exit, inspect the Windows Application log's `.NET Runtime`
event for the startup exception.

Run `.\eng\Test-Run.ps1` to check launcher ordering, failure handling and working
directory restoration with fake commands; it never updates source or opens Kora.

### Saving Debug UI settings at startup

Debug UI arguments **change saved preferences**. Only use them when the user
has authorized that change. For example, to show Chat on this and later
normal Debug launches, including launches without arguments:

```powershell
dotnet run --project .\src\Kora\Kora.csproj --configuration Debug --no-build --no-restore -- --settings.appearance.response-window.always-show=true
```

Build the current Debug source first. When launching the executable directly,
pass `--settings.appearance.response-window.always-show=true` as its arguments.
Once saved, launch without arguments, even with a tool that can't supply them.
**Always show** also disables idle auto-hide. It doesn't replace a selected
Workbench, keep the separate presence visible, or override explicit Hide/Close,
privacy, call, ownership or output policy. To undo it, select **Hide when idle**
under **Settings > Appearance > Response visibility**, reset that setting, or
use `--settings.appearance.response-window.always-show=false` on a new Debug launch.

Use one `--{setting_id}=value` argument per UI preference, for example
`--settings.appearance.response-window.always-show=true --settings.appearance.theme-and-reading.theme=dark`. Exact IDs from the
[appearance catalogue](src/Kora.Core/Configuration/AppearanceOptionRegistry.cs)
and `settings.appearance.response-window.always-show` / `settings.appearance.response-window.topmost` /
`settings.appearance.response-window.escape-hides` are supported,
using their existing types and ranges. Topmost accepts
`never`, `compact`, `expanded`, `always`, or legacy `true`/`false`.
Escape hides Kora accepts `never`, `chat-window`, `workbench`, or `both`;
for example `--settings.appearance.response-window.escape-hides=never`. Its default is Never.
No voice, consent, privacy, model, permission, retention or startup-registration
setting is admitted. Duplicate IDs and malformed/unsupported values fail startup
explicitly; Release builds reject the argument.

Pass settings alone or with `--manual-startup`, not with other options,
`--exit` or evidence recovery. `--` ends settings parsing. Launching against
an existing owner does not change its preferences. Only the new, admitted
owner saves the supplied values, before loading the UI. They remain editable
and resettable normally. Existing window position and unspecified choices
are preserved. Invalid arguments cause no writes. Saves are atomic per file,
not across the batch: if a save fails, startup stops. Start without arguments
and inspect **Settings > Appearance** before making further changes.

### Inspect model dispatch timings in Debug

For an authorized local measurement, set `KORA_MODEL_DISPATCH_TIMING=1`
in the **Debug owner's launch environment only**, not in saved settings.
Unset or empty means off; other values are invalid in Debug. Release ignores
the variable. Activating another instance does not enable the listener.

After the operation of interest, pause the managed debugger in a Kora frame.
Evaluate `Kora.ModelDispatchTimingCapture.Summary()` in the Debug Console
or Immediate window and expand the returned string. If the capture is busy,
resume and pause again. Reading it neither sends a prompt nor clears samples.
`disabled` means no listener. The owner discards the capture on exit.

For example, `run=2 CopilotPermissionRead Completed count=2 ms=3,5`
means two completed reads for the second host request observed, taking 3 and
5 ms respectively. Run numbers are temporary, not session or turn IDs.
`incomplete` means no samples yet, rejected measurements or overflow after
the first 1,024 samples. A `snapshot` is not proof of a complete turn.
Missing stages are not zeroes. Compare [individual intervals](Design/Architecture.md#model-dispatch-timings);
do not add nested stages or read review start as HTTP dispatch.

### Live XAML design iteration

For a user-authorized stop before rebuilding, follow the repository
[Kora exit skill](.github/skills/kora-exit/SKILL.md). With an updated, already-built
Debug client and matching running owner:

```powershell
dotnet run --project .\src\Kora\Kora.csproj --configuration Debug --no-build --no-restore -- --exit
```

This requests authenticated graceful exit through the existing instance pipe;
it never starts an assistant, installs a package or force-kills a process.
Normal input/editor/work reviews still apply. Verify the reported target-process
exit before replacing binaries; `NO_OWNER` is not a clean-shutdown receipt.
Older clients/owners need a one-time normal exit and update first.

Kora has an opt-in, Debug-only [HotAvalonia](https://github.com/Kira-NT/HotAvalonia)
workflow. Start once, open the relevant screen, edit its `.axaml` layout or
shared styles/resources, and save to update the running UI without rebuilding:

```powershell
dotnet restore .\src\Kora\Kora.csproj --locked-mode -p:KoraHotReload=true
dotnet run --project .\src\Kora\Kora.csproj --configuration Debug -p:KoraHotReload=true --no-restore
```

Exit any existing Kora instance first. This starts the real application with its
normal host services and data; use non-sensitive test content and do not use
this mode to validate permissions, privacy, approvals or functional correctness.
Hot reload does not bypass startup or runtime admission.

The tooling is excluded from ordinary Debug and all Release configurations,
including Release with `KoraHotReload=true`. References remain in the locked
dependency graph so switching configurations does not require different lock
files. Remote hot reload is disabled. Restore and rebuild when switching modes;
`--no-build` can otherwise run a previously enabled binary.

Limitations:

- This reloads XAML, not arbitrary C# edits or C#-constructed UI. Restart for
  constructor changes; reopening a view may be sufficient for other C# changes
  applied separately through .NET Hot Reload.
- Reload does not rerun constructors. Kora views can cache named controls and
  attach handlers in their constructors, so structural edits can leave stale
  references or unbound controls. Restart after such edits before exercising
  commands or reviewing behavior. Local control state can also reset.
- Settings handles this itself: HotAvalonia calls its `InitializeComponentState`
  method after each reload, and the Settings host replaces the view with a
  freshly constructed one on the same page. Unsaved field text, search text and
  scroll position reset. Other views that set up controls in their constructor
  can show blank or unbound content after a reload until they add the same
  hook, so restart if a view goes blank.
- If an edit fails to reload, inspect the development output and correct the
  XAML or restart; an unchanged window is not proof that the edit applied.
- The VS Code Avalonia extension also offers a live XAML previewer, but views
  requiring host-owned constructor arguments are not automatically previewable.

### Iterate from the VS Code Agents window

Use the repository [Kora UI design iteration skill](.github/skills/kora-ui-iterate/SKILL.md)
in a local Windows session opened on the intended checkout. It includes a
copyable starter prompt, desktop-tool preflight, one-time hot-reload build,
window/source map and the edit/save/inspect loop. Mention `kora-ui-iterate`,
or ask the agent to read the skill file if the current session has not indexed it.

Keep the app open between visual changes; restart for C# changes and before
functional validation of structurally reloaded views. The skill reuses the
authenticated exit command rather than requiring tray automation.

## Development checks

### Ordinary capability admission

All builds use the same [D13 admission contract](Design/Acceptance_Criteria.md#ordinary-capability-admission---d13);
there is no Development Preview build profile
([decision](Design/Decision_Register.md#development-preview-removed---2026-12-04)).
On-device answers use the installed, running Ollama model chosen in Settings and
carry the on-device answer label; Kora does not download or start it or fall back
to a hosted provider. Kora-name wake requires prepared, verified assets and
explicit listening consent. Fixed bundled workers require a prepared protected
runtime, exact package grants and action review. Setup starts none of these
operations. Model quality, acoustics and final RC evidence remain truthfully
unqualified where not measured; they are not separate development-build options.

PR merge orchestration can run entirely on GitHub, without a local agent.
See [GitHub-hosted merge admission](eng/merge-queue/README.md) for queue intent,
failure/retry behaviour, the disabled-by-default rollout and administrator setup.
The [dormant five-PR batch profile](eng/merge-queue/README.md#dormant-five-pr-batch-profile)
is a separate versioned rollout. Default singleton admission, four required App
checks and strict protection remain unchanged. Batch implementation tests use
fake GitHub operations; they neither activate the profile nor replace complete
candidate CI. Partial integration is release-blocked until verified recovery or
actual-tip qualification/publication.

The separately administered [independent beta delivery profile](eng/merge-queue/README.md#opt-in-independent-beta-delivery)
keeps exact-source candidate unit/coverage proof but permits later admission before
the preceding source's full main beta finishes. Its trusted conditional installer
policy reports unexecuted MSI/Burn work as not selected; managed setup compilation
and metadata contracts remain mandatory, and actual-source main packaging remains full.
Merging its implementation does not activate the profile. Deterministic
`node .\eng\run-policy-tests.cjs`, `.\eng\Test-CiPreflight.ps1` and
`.\eng\Test-GitHubRelease.ps1` cover the source records, legacy fence, publication
boundaries and conservative impact policy; hosted activation is separate evidence.

The separately administered [hourly main profile](eng/merge-queue/README.md#optional-hourly-main-validation)
coalesces automatic main builds to changed snapshots through the existing App
controller, without slowing
candidate admission. It retains all main tests, payload/installer inspection and
source-bound publication; unchanged failed sources are not automatically retried.
Manual/tag routes retain their existing gates. Automatic dispatches are limited
to one per UTC hour and at least 60 minutes
apart; GitHub wakeups do not guarantee an exact launch time. Default behavior remains per-merge
until the guarded, fully qualified administrator transition activates
`KORA_MAIN_BUILD_PROFILE=hourly-v1`. Merging code alone does not activate it.
The [separate timer](.github/workflows/merge-queue-timer.yml) requests protected
reconciliation only; it cannot start CI directly. Waiting-PR feedback callbacks
do not occupy a controller runner, while candidate/main lifecycle events retain
their reconciliation path.

Restore, build, and test with the pinned SDK and locked dependencies:

The maintained solutions target .NET 11 using SDK 11.0.100 (latest patch
roll-forward), with portable `net11.0` projects and
`net11.0-windows10.0.19041.0` Windows projects. CI installs the SDK from
`global.json`. Historical experiments and their recorded toolchains are not
retargeted. .NET 11 is an STS release supported through November 14, 2028.
Keep a supported .NET 10 runtime alongside .NET 11 for the pinned local tools
(including ReportGenerator). CI explicitly installs the .NET 10 SDK in jobs
that restore those tools; `global.json` still selects .NET 11 for all builds.
The x86/x64 runtime now requires the x86-64-v2 instruction-set baseline;
ReadyToRun code can fall back to JIT on supported CPUs below its v3 target.
See the [.NET 11 announcement](https://devblogs.microsoft.com/dotnet/announcing-dotnet-11/)
and [runtime hardware requirements](https://learn.microsoft.com/dotnet/core/whats-new/dotnet-11/runtime#updated-minimum-hardware-requirements).

Logging abstractions are supplied by the .NET 11 shared framework rather than
explicit package references. Other package versions remain independently
pinned; retargeting is not a blanket dependency update. Runtime/JIT and SDK
startup improvements need no application rewrite. Preview Runtime Async,
Native AOT publishing, C# union/closed-hierarchy refactors and process API
replacements are not enabled by this migration: they need separate focused
compatibility and behavioral evidence. MAUI/Blazor changes do not apply to
Kora's Avalonia UI.

The migration preserves canonical quiet-hours `HH:mm` values (including
rejection of `24:00`) and the existing retained trace-flag allowlist. New
framework parsing behavior and enum members must not widen saved-data admission.
Fractional capture timing remains exact to a tick; tests assert integer ticks
rather than relying on floating-point-to-decimal conversion.

```powershell
dotnet restore .\Kora.slnx --locked-mode
dotnet tool restore
dotnet build .\Kora.slnx --configuration Release --no-restore
dotnet test --solution .\Kora.UnitTests.slnx --configuration Release --no-build --timeout 10m
dotnet build .\tests\Kora.Windows.IntegrationTests\Kora.Windows.IntegrationTests.csproj --configuration Release --runtime win-x64 --no-restore
.\eng\Run-WindowsIntegrationTests.ps1
```

Run the smallest checks covering the change. Tests use xUnit v3 and
AwesomeAssertions; logging fixtures use Neovolve.Logging.Xunit. Compiler and
analyzer warnings are errors. Portable CI requires **100% line and branch
coverage across Core, Application, Tools and Definitions**, retaining reports
even when the gate fails. Non-destructive Windows integration tests are not
physical audio, provider or installed acceptance; CI must never lock or restart
its runner.

The full Windows integration check is the partitioned runner, not a single
`dotnet test` of the project. Headless UI and tracing collections stay serial
inside each process, so one process takes as long as the whole suite's summed
duration (about two hours). The runner uses the same `win-x64` build output and
filters as CI, runs at most one partition per two logical processors by default
(`-ThrottleLimit <n>` overrides it), starts the longest measured partitions first,
and writes each partition's TRX and console log under `.net-test-artifacts\windows`.
For a focused check, build the project without `--runtime` and run
`dotnet test --project .\tests\Kora.Windows.IntegrationTests\Kora.Windows.IntegrationTests.csproj --configuration Release --no-build --timeout 15m --long-running 60 --filter-class <class>`.

When a native test owns a `SessionsWindowController`, await its asynchronous
disposal before disposing the storage fixture. Closing its window cancels input
but does not complete pending store reads. The controller retains list reloads,
automatic chat selection, close saves and Stop All work from closed presentations
until those operations finish; fixture cleanup must not race them.
Likewise, await `ResponseWindowController` disposal before removing the
placement store: closing the response window can enqueue a final save after
the previous placement operation has completed.

Always give a test run a time limit, so a hung test fails the run instead of
holding it. `--timeout` aborts the test process with exit code 3 when the limit
passes; `--long-running <seconds>` names each test still running after that
long, which identifies the hung test. CI's unit tests abort after 10 minutes and
the runner aborts each partition after 20 minutes (`-PartitionTimeoutMinutes <n>`
overrides it), leaving each CI job time to upload the failed run's evidence.
Tests themselves wait for an expected state with a bounded wait that reports
what it last saw, never an unbounded loop or `Task.Delay(Timeout.Infinite)`.

`MainViewModel.InitializeAsync` starts the optional dependency probe without
joining it so the window can become available first. Tests that require applied
dependency readiness or otherwise idle handoff resources must join
`DependencyStartupCheck.WaitAsync(TestContext.Current.CancellationToken)` before
acting. Startup-in-progress tests instead hold the probe's fake completion gate
and assert that readiness is pending and handoff remains denied.

PR candidates run the four portable unit modules with unchanged 100% line and
branch coverage. Windows integration/UI tests, their shared build and twelve
partitions run only in post-merge main/release validation, not ordinary PR events
or queue candidate dispatches. Main/tag/manual release gates still require their
full integration evidence; the opt-in native comparison is main-only.
Waiting PRs retain cheap policy feedback; only the selected candidate receives
the expensive exact-source admission build. A skipped integration job is not
integration success. The reviewed `parallel-pr-v1` inventory requires eight
candidate jobs while main qualification retains all 27 identities. Historical
`unit-pr-v1` six-job candidates keep their original proof requirements.

Feedback changes must update the affected native contracts as well as portable
tests. Assert the reviewed user-facing outcome and recovery separately from typed
retained outcomes and diagnostic exception evidence; raw exception text is not
ordinary feedback. Include downstream assertions and notification waiters, since
an obsolete status predicate can stall a test before its final assertion.

Appearance preference writes coalesce by option under one synchronized owner.
Keep that owner through confirmed-state notifications: an observer can queue
another value, which must join the same update task rather than start a competing
drain. Reader readiness is separate from ownership; confirmed typography is
available to notification observers once its physical write has completed.
Other native preference writes use the same ownership invariant: enqueue,
dequeue and idle release share one gate, and the join task is published before
callbacks run. Do not enumerate the pending preferences while another input can
change them or release the owner between an empty check and a fresh enqueue.

Portable policy/architecture fixtures run alongside unit compilation and coverage,
not inside the unit producer's critical path. Their independent job restores its
own production/analyzer fixture graph and keeps both Debug/Release boundary checks.
The portable aggregate requires unit, policy and payload producers to succeed.
Managed setup compilation and installer metadata fixtures also start after
preflight, alongside payload publication. Installer validation still joins both
producers before selected packaging or an explicit not-selected outcome. No
cached binaries or proof from another run replace exact-source validation.

The existing [version job](.github/workflows/ci.yml) is also the exact-source
early preflight barrier: scheduling contracts, static source-tool policy,
locked dependency/tool restore and the complete dependency license/notice
check must succeed before portable, payload, Windows or installer work fans
out. No build, broad test suite or coverage collection is serialized there.
The [preflight regressions](eng/Test-CiPreflight.ps1) exercise failure,
cancellation, skipped/missing evidence and wrong-source rejection; run
`.\eng\Test-CiPreflight.ps1` after changing this ordering.

Payload production downloads the immutable license audit from the same
workflow run, named for the admitted revision, and verifies its source receipt
before publishing bytes. It does not import another run's evidence or rescan
the same dependency graph. Complete portable coverage, Windows discovery and
partition evidence, payload inspection, installer validation and actual-tip
qualification/publication remain downstream requirements; the
[workflow inventory regressions](eng/merge-queue/workflows.test.cjs) preserve
current and predecessor job identities.

The [policy test selector](eng/run-policy-tests.cjs) runs every queue test
module, its own [discovery/execution regressions](eng/tests/policy-test-selection.test.cjs),
and all installed campaign `*.test.cjs` modules before candidate fanout and in
waiting-PR feedback. Run `node .\eng\run-policy-tests.cjs` locally.
An entirely absent campaign directory/marker reports `NOT_INSTALLED`, not a
campaign pass, so the infrastructure and campaign PRs can integrate independently.
Any campaign directory or marker requires `eng/pr-campaign/campaign.test.cjs`;
partial installation, missing mandatory queue modules, unknown filesystem
state, empty discovery or unsuccessful Node execution fails closed.

The [installed SAPI stream fixture](tests/Kora.Windows.IntegrationTests/Audio/BlockingAudioStreamTests.cs) owns recognizer construction through completion and disposal on a thread-pool task, independent of the caller's synchronization context. Its regression withholds caller-context callbacks while retaining the five-second completion budget, real stream-consumption assertion and error/cancellation checks.
This fixture correction does not qualify installed recognizer latency or enable a runtime capability.

The push-to-talk button and foreground-shortcut headless contracts share the
[native activation helper](tests/Kora.Windows.IntegrationTests/HeadlessSession.cs)
instead of waiting for OS focus acknowledgement. They retain active-owner,
focus and key-admission preconditions alongside the
foreground, consent, ownership and capture-quiescence assertions; this fixture
evidence does not qualify physical keyboard or microphone behavior.

Native permission-card presenters that capture a spoken approval target use the
same helper's `ShowActivatedAsync`. Headless `Show` and `Activate` post their
activation callbacks, so `QuestionWindow.ActivationOperation` read immediately
afterwards joins nothing; the later activation refresh then correctly fails the
captured target closed (`Denied`). The helper runs the posted callbacks and joins
the refresh before review or capture, without changing approval assertions.

The [voice-input composition fixture](tests/Kora.Windows.IntegrationTests/Audio/VoiceInputCompositionTests.cs) supplies in-memory preferences, audit and
audio-control admission dependencies while resolving the production timing
service and recognition aliases. Composition alone must not write preferences,
emit configuration audit events, create control tasks or open audio. The [listening
grammar regression](tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.cs) includes capture-timing phrases and their assistant-name
variants without relaxing exact phrase-set equality.

Sessions metadata regressions hold both Refresh and Next reads across viewer
closure, including stores that complete despite cancellation. Late pages must
not repopulate rows or publish content through change notifications, alter
session lifecycle, or admit work.

The [local-event retirement regressions](tests/Kora.Windows.IntegrationTests/LocalEventBrokerWindowTests.Filters.cs#L197) preserve the exact closed Sessions status across late notice cancellation and source failure, including sources that ignore cancellation.
Open-viewer failures retain unavailable feedback; neither path restores event selection/detail or changes durable work, questions, retention, history or audit.
The [native notice-response regression](tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NoticeResponse.cs#L49) also preserves closed Sessions status when its owner closes during question focus admission, without answering, activating a presenter or restoring notice content.

The [bundled computer-power regressions](tests/Kora.Windows.IntegrationTests/ApplicationLifecycle/SessionsConversationTests.BundledActions.cs)
wait for enabled native question controls after the activation-triggered source
refresh before editing or confirming. Window-open notification alone does not
prove the question is ready for input. Exact typed shutdown/restart requests
exercise the composed controller, separate power confirmation, fake countdown
and fixed platform callback with terminal readback. Non-deadline native eligibility
uses the shared frozen fixture clock; lifecycle review and countdown timers remain
explicitly controlled. All power effects and worker
qualification are deterministic fakes; these tests do not enable a runtime.

Portable CI restores and builds [Kora.UnitTests.slnx](Kora.UnitTests.slnx), not the desktop/integration solution. Its four production dependencies are explicit solution members so all outputs use Release. The four unit modules run together using [MTP's processor-count-based module concurrency](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-mtp#options). Architecture guard fixtures are restored/built separately; both Debug/Release boundary checks remain mandatory. The [workflow](.github/workflows/ci.yml) isolates TRX and coverage output in per-module directories and aggregates every module's coverage before enforcing the existing thresholds.

Portable fixtures that require host-resolved absolute source paths must construct
host-native paths with `Path.GetFullPath`, not hard-coded Windows drive paths.
Keep relative-path rejection intact; fixture portability must not relax source authority.

Headless pointer fixtures must synchronize the rendered frame after layout and
scroll changes before asserting `InputHitTest` reachability. Dispatcher/layout
completion alone does not establish that the compositor's hit-test scene is current.
Keep the real pointer route and target-hit assertions intact.

Prompt parameter fixtures join the controller's owned `ActiveOperation` after
native clicks, then assert feedback and private-field state. Status text is not
a completion signal: a changed feedback contract must fail an assertion rather
than leave the fixture waiting for a notification that will never arrive.

Native UX fixture shutdown must join its audited preference writer's physical
work, including terminal audit, before evidence sinks close or its owned directory
is deleted. Write outcomes remain on the individual write tasks; quiescence is
not a success receipt. Synchronous fixture disposal uses that join without UI
continuations. Window-owning fixtures use asynchronous disposal to drain queued
preference results on the UI context before retiring their view model. Do not
mask an active writer with deletion retries or swallowed
I/O errors; pending-work regressions use an explicit write barrier.

The [explicit-link fixture](tests/Kora.NativeUxFixture/NativeUx/NativeUxFixtureSession.cs) joins buffered evidence delivery before returning seeded spans for inspection. Its [contract](tests/Kora.Windows.IntegrationTests/NativeUx/NativeUxFixtureContractTests.cs) exercises synchronous and buffered delivery without changing missing-link or cross-session assertions.
Tests that seed a diagnostic under their own activity call the fixture's `FlushEvidenceAsync` before taking an exact evidence snapshot. Under buffered delivery the seed's span arrives later and changes the record's related segment, which exact revalidation correctly treats as a changed source.

Fixtures release storage only after joining the store work their own actions started. After `Close`, await a separately created `SessionsViewModel`'s `JoinStoreWorkAsync()`: it joins the posted list reload and any unsent-text save started by closing its last window, so a fixture that disposes the model covers windows its tests close. Await `SessionsPresentationOwner.CloseOperation` when a test also needs the window's own close to finish.

The [prompt retention regression](tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/PromptParameterWindowTests.Bundled.cs) hides an already inactive form: presentation loss must retire review even without another deactivation callback. The [physical submission regression](tests/Kora.Windows.IntegrationTests/SessionsConversationTests.cs) preserves the original memory buffer and denies replay after a selection change at commit.

Private-fixture recovery requires both joined privacy retirement and a new
host-resolved local-user gesture before private inspection hooks are used again.
Do not treat restored access, a readiness refresh or an ambient host-system
operation as renewed presentation authority.

Streaming privacy fixtures distinguish the native presentation waiter from the
submitted worker's physical join. After immediate bound-text withdrawal and
observed provider cancellation, keep the noncooperative provider held while the
presentation waiter ends. Join the conversation service's owned workers and the
model host's quiescence after releasing the provider, before asserting retained
content and forbidden effects. Restored access must not revive the closed
presentation or replay its original answer.

Queued-conversation fakes must derive each terminal message/task pair from the
exact request-owned retained record before updating shared observation fields.
Concurrent expiry must preserve both originals' identity, body, generation,
sequence and UTC timestamp, with exact terminal revisions and retained readback;
fixture repairs do not relax production authority or receipt checks.
Await interleaving hooks outside the fixture lock, then run the original-source
terminal guard and write together under the lock using that request-local pair.

Conversation completion regressions must distinguish an explicitly admitted
reader page from `ConversationUpdates`. With a nonempty admitted page, reviewed
context completion preserves those messages and publishes the exact new retained
request separately. Assert both surfaces and unchanged unrelated unsent input;
only an explicit fresh read admits the completion into the reader page.
For independently submitted work, await the completion's UI publication signal;
joining the service receipt does not join its posted dispatcher notification.

Run [Test-PortableTestScheduling.ps1](eng/Test-PortableTestScheduling.ps1) to check the bounded portable build graph, explicit Release dependencies, architecture prerequisites, parallel scheduling, report isolation, and coverage-gate arguments without building or running test modules.

For a controlled comparison, manually dispatch [CI](.github/workflows/ci.yml) with `compare_portable_tests=true`. Its opt-in job builds the portable unit solution once, then runs [Compare-PortableTestScheduling.ps1](eng/Compare-PortableTestScheduling.ps1) in sequential/parallel/parallel/sequential order with identical coverage and reporting options. The artifact retains all four runs and their mean wall times.

The separate `compare_native_evidence=true` input runs [17 representative headless cases](eng/Compare-NativeFixtureEvidence.ps1) in synchronous/buffered/buffered/synchronous order on one Windows runner. The [test-only selector](tests/Kora.Windows.IntegrationTests/NativeUx/NativeUxFixtureSession.PhaseTimings.cs) applies the profile to every headless native fixture session through the fixture's existing buffering option (an explicitly buffered fixture stays buffered) and rejects unknown profiles.

Normal CI selects buffered evidence for every Windows partition; unconfigured local runs retain synchronous delivery ([workflow](.github/workflows/ci.yml), [profile defaults](tests/Kora.Windows.IntegrationTests/NativeFixtureEvidenceMode.cs)). Buffered delivery is the production composition: audits stay synchronous, diagnostics are buffered and copied to the daily file. Complete comparison [run 46084335792](https://github.com/roryprimrose/Kora/actions/runs/46084335792) passed all four runs and measured 170.7s synchronous against 102.9s buffered for the 17 cases. To reproduce CI locally, set `KORA_TEST_NATIVE_EVIDENCE_MODE=buffered` before running `.\eng\Run-WindowsIntegrationTests.ps1`.

Stop All notification-failure fixtures inject once at the first accepted
cancellation notification and retain the observer through joined terminal
completion. Later Cancelling publications are not additional injected failures;
every accepted request still requires its physical join and terminal receipt,
while the operation truthfully retains its partial/unconfirmed outcome.

Submitted-conversation store fixtures keep immutable request-local receipts
through acceptance, dispatch and completion callbacks. A shared observation
cursor cannot select the record to commit: running and pending originals can
complete concurrently during lifecycle confirmation. Controlled overlap cases
require both exact terminal receipts and physical joins; uncertain readback
still denies lifecycle confirmation and a fresh review.

Speech-suggestion receipt-pin regressions explicitly join voice-consent
withdrawal and capture closure in both notification orders. Assert the exact
command presentation and canonical request/task receipt independently of the
later consent notification; the shared current response title is not a durable
command outcome. Withdrawal must still prevent review, confirmation, capture
restart and any future speech-limit write.

To reproduce CI's Windows test scheduling after a locked `win-x64` build, run
`.\eng\Run-WindowsIntegrationTests.ps1 -Partition <name>`. CI builds once,
packages the runnable modules and complete unfiltered discovery catalog, then
scales out to twelve independent standard Windows hosted jobs. Consumer jobs
download this run's exact-source artifact, verify its revision and file hashes,
and run MTP through `--root-directory` / `--test-modules`, without restore or
compilation. No larger host or increased per-process thread limit is requested.
Partition contents are packed, not hand-assigned. Every job derives the same
assignment from the exact discovery catalog (the artifact's, or local discovery)
and the measured durations in [windows-test-durations.json](eng/windows-test-durations.json).
`native-ux` keeps its fixed filter and job identity. The other
eleven partitions receive whole classes, or whole methods of classes measured
above 240 seconds, longest first into the least-loaded partition. Methods whose
names overlap as substrings share a partition, so every theory row of a method
runs in one process exactly once. Unmeasured classes and methods are weighted
by their discovered case count and spread the same way, so no catch-all
partition accumulates new tests. Before any process starts, the runner verifies
that every catalog method matches exactly one generated filter and that each
filter stays within the Windows command-line budget. Partition names are stable
job identities, not ownership categories.
All twelve execution partitions preserve serial headless UI
execution within each process and the existing per-process thread limit.
Each partition retains its own TRX and console output under a fresh run directory;
MTP diagnostics retain started-test identities and terminal state, with diagnostic
tails appended to console logs for predecessor artifact compatibility.
nonzero exits or missing, duplicate, empty or incomplete passing reports fail
the run. `-Partition <name>` selects one independent execution process.
`-Shard <name>` retains the five-job bootstrap assignments while trusted main
still consumes the predecessor workflow;
`-ListShards` lists legacy logical ownership filters for retained-data comparison;
`-ListPartitions` lists actual process filters, `HostedShard` assignments and
estimated seconds without running tests; `-CatalogPath <catalog.json>` lists them
for an existing discovery catalog without a build.
CI retains the five legacy Windows job names as lightweight fail-closed joins
of the shared build and twelve execution jobs. This preserves queue retirement
of predecessor runs without adding required job names to queue policy.
`windows-execution-results-<partition>` artifacts retain every TRX and console log.
The unchanged required **Windows integration tests** check validates all twelve
reports against the admitted-source catalog: every mandatory method and theory case must
pass exactly once. The [catalog producer and shared validator](eng/WindowsTestEvidence.ps1)
use compiled xUnit discovery with pre-enumerated theory rows to retain each case's explicit classification.
Already-explicit qualification cases must appear exactly once as `NotExecuted`, never as passing qualification.
Partitions explicitly select `--explicit off`; unexpected skips, omitted or duplicate cases,
executed explicit cases, failure, cancellation, missing or skipped jobs cannot pass.
This does not authorize or qualify the separately gated [actual-native evaluation](tests/Kora.Windows.IntegrationTests/Audio/README.md#separately-authorized-actual-native-execution).
Run [interactive screen qualification](tests/Kora.Windows.IntegrationTests/Screen/README.md) separately on an active, unlocked Windows desktop with a monitor.
Payload/bootstrap fixtures still run once in the build producer.
This scheduling isolates competing test processes without removing tests or
changing test/product or 30-minute Windows job timeouts. Run
`.\eng\Test-WindowsIntegrationScheduling.ps1` for deterministic selection,
partition and aggregate-gate checks.

The [scheduling regression](eng/Test-WindowsIntegrationScheduling.ps1) checks
both hosted ownership and exact process partitions, exercises the real runner
with a fake CLI, and rejects missing/malformed execution evidence. Its optional
`-RetainedResultsDirectory <path>` accepts a complete legacy five-report or
current-layout twelve-report dataset. It checks every recorded case against its
legacy logical shard (five reports) or against the partitions packed from the
supplied catalog, or from the recorded method set when no catalog is given
(twelve reports), exactly once. Complete successful runs
[41223826625](https://github.com/roryprimrose/Kora/actions/runs/41223826625) and
[41229047847](https://github.com/roryprimrose/Kora/actions/runs/41229047847)
project at least a 25% shorter UI critical path with measured setup/post costs.
Those projections are not new-head execution evidence or a guarantee about
contention between processes sharing a hosted runner. The initial seven-process
repair still timed out in [run 41255145262](https://github.com/roryprimrose/Kora/actions/runs/41255145262):
only 842 of 857 conversation cases were recorded. The nine-process repair
retains every unfinished method and splits recorded conversation/dialog work
further; partial timings are not proof that the repaired hosted job completes.
[Run 41288388916](https://github.com/roryprimrose/Kora/actions/runs/41288388916)
then timed out both UI runners: extra processes on the same runner did not
provide enough execution capacity. The subsequent cross-runner assignment uses
the spare storage-job capacity, leaves native buffering isolated, and sums
serial UI costs per hosted runner in timing regressions instead of assuming
process-level parallel speedup. Every filter and recorded test case is retained.
The twelve-job pipeline replaces those shared-runner assignments after
integration; its larger matrix does not execute during its own candidate's
trusted-main workflow. Local contracts and archive round-trip checks do not
establish hosted timing. Aim for 12-15 minutes end-to-end, but measure actual
runner scheduling, artifact transfer, build and slowest-test time before claiming
that target. More jobs cannot fix a test that stalls.

The twelve-job layout is now packed from measured durations. The current
[durations](eng/windows-test-durations.json) come from complete successful
[run 52772287524](https://github.com/roryprimrose/Kora/actions/runs/52772287524)
(source `228725865b245ecea99e110dbab7daa3f2da0f75`, 11,518 cases); that run's
reports reflect the layout packed from the previous durations. Historically,
complete successful
[run 45801316727](https://github.com/roryprimrose/Kora/actions/runs/45801316727)
(source `3a0a1341316a5e0aad6ff7b2f7fb2e1fe73c1e01`, 10,351 cases) recorded 1,248
seconds of serial work in the former catch-all `ui-platform` partition; its
durations packed every partition except `native-ux` to about 640 seconds. Applied
to the same layout, [run 45957457830](https://github.com/roryprimrose/Kora/actions/runs/45957457830)
summed to at most 774 seconds per partition. These are estimates, not
revised-source runtime evidence. Theory rows, per-test fixture lifecycle,
headless/tracing isolation, native profiles and all twelve/five job identities
remain unchanged ([runner](eng/Run-WindowsIntegrationTests.ps1),
[regressions](eng/Test-WindowsIntegrationScheduling.ps1)).
Historical reports keep their historical partition ownership; do not pass
pre-packing twelve-report evidence as current-layout execution proof.
The current-layout twelve-report join validates the complete source catalog
after collecting every report, including exact method and theory-row counts.
Refresh the measured durations from a later complete successful twelve-report
run with `.\eng\Update-WindowsTestDurations.ps1 -RetainedResultsDirectory <results-root> -SourceRun <run-id> -SourceRevision <sha>`.

To reproduce downloaded-artifact execution after packaging:

```powershell
.\eng\Publish-WindowsTestArtifact.ps1 -SourceRevision (git rev-parse HEAD) -OutputArchive '.net-test-artifacts\windows-build\test-modules.zip'
Expand-Archive -LiteralPath '.net-test-artifacts\windows-build\test-modules.zip' -DestinationPath '<fresh-test-module-directory>'
.\eng\Run-WindowsIntegrationTests.ps1 -Partition 'ui-platform' -TestModuleDirectory '<fresh-test-module-directory>' -ExpectedSourceRevision (git rev-parse HEAD)
.\eng\Test-WindowsIntegrationScheduling.ps1 -RetainedResultsDirectory '<complete-twelve-report-directory>' -ExpectedCatalogPath '.net-test-artifacts\windows-build\kora-test-catalog.json' -ExpectedSourceRevision (git rev-parse HEAD)
```

Keep extracted modules beneath the source checkout at the test binary layout
so fixture source/resource discovery retains its repository context.
Approval-flow fixtures use a shared injected clock and explicitly controlled
timers rather than allowing runner load to consume an unrelated review budget.
The lifecycle controller's one-minute cancellation budget uses its injected
clock; shutdown/restart regressions exercise cancellation at 60 seconds without
a Windows effect, separately from the 30-second physical-effect countdown.
The native fixture still defaults to system time when no test clock is supplied.
Cancellation and deferred-cleanup regressions wait for the actual token or
callback signal before releasing their fake work. This preserves exact denial,
resource-release and no-effect assertions without sleeps or widened deadlines.
Native approval fixtures await exact-review publication and restored editability
before selecting an answer; review text can appear before the operation is idle.
Adaptive interaction fixtures join the exposed session-navigation operation
before asserting unchanged selected-row identity and independent composer text.

MCP skill regressions keep approval and denial on fully SQLite-backed admission.
The eighteen follow-up cases retain native controls, real MCP approvals and
execution, captured results, and SQLite-backed conversation receipts. Only their
repeated local source-use admission bookkeeping uses the shared in-memory
control-store fixture; the real admission/coordinator logic still records intent
and terminal transitions. All twenty scenarios remain in PR validation.

Portable tests and exact-source payload production run independently after
version resolution. The installer consumes the verified payload immediately,
without waiting for unrelated portable tests. The existing required
**Portable build, tests, coverage, and package** check joins both producers
fail-closed; release still requires this check, all Windows jobs and the
installer. No test category has moved to main-only or nightly validation.

Cancellation-ignoring playback fixtures wait for the fake speech stop to complete
before releasing playback. An incomplete command task alone does not establish
that cancellation was accepted or that the owned resource has joined.
The speech-interruption regression covers both immediate and gated stop completion,
then separately releases and joins the original playback; neither phase may
publish a late successful read.

The Customizations editor publishes its foreground voice target after the
window's `IsActive` property becomes true; it cannot rely on `Activated` alone,
which Avalonia raises before updating that property. The editor push-to-talk
integration cases await the actual active-state notification and cover
consent/read-only denial and capture release without retargeting.

Metadata-search publication regressions revoke admission at the completed service
read activity's disposal, after its final admission check and before native
publication. Keep these cases in the nonparallel `Host tracing` collection; do
not trigger revocation by counting revision-property reads from UI notifications.

The native MCP review/exchange fixture uses its existing frozen test timers:
it verifies exact native approval, real fake-broker results and physical joins,
not elapsed-time policy. Deadline regressions retain their explicit clock/timer
boundaries; production model and transport deadlines are unchanged.
The one-task output regressions separately verify `ProviderBusy` for another
session while the unqualified shared runtime is held, and successful queued
work followed by a fresh review after the exact terminal receipt and resource join.
The native metadata-discovery success/source-edit fixture uses the shared frozen
clock across admission, storage and model execution; production deadlines remain unchanged.
The speech-suggestion receipt-pin consent race controls capture closure to cover
both notification orders; its canonical receipt and consent-withdrawal checks
are described above.
Native stop-and-delete assertions await the exact cancellation-accepted event.
Paging gestures await the existing Next readiness notification when passive
work refresh is outstanding; draining dispatcher jobs does not join that I/O.
The portable speech-quarantine fixture observes the actual output-stop entry
before submitting a new request and releases its held stop in `finally`.
Native cancellation and clarification fixtures separately await exact-task
terminal UI publication after the real operation/resource join.
The native Claude failed-stop fixture awaits its stream's cancellation callback
before releasing the physical reader. Starting asynchronous disposal alone does
not prove cancellation reached that reader; terminal cancellation, joined
disposal failure and retained quarantine remain separate assertions.

Headless input selectors use the intended control's accessible name rather than
assuming there is only one descendant of its type; templates can contain their
own text editors. Keep aggregate and per-tab reset inventories aligned with
delivered controls without dropping command, placement or guard assertions.
For incomplete native operations, include reported status and admission flags in
assertion context, not original source or response content.

Owned-definition fixtures create originals with the existing
`WindowsOwnedInstructionStoreTests.WriteOwnedFile` helper when current-user
ownership is part of the contract. Generic file writes can inherit an elevated
token's default owner instead; a restricted parent directory alone does not
prove the file owner. Keep replacement originals explicitly owned too, and
retain the production reader's exact-owner rejection.

The [desktop bootstrap integration tests](tests/Kora.Windows.IntegrationTests/DesktopBootstrapIntegrationTests.cs)
validate production service registrations and run the actual `App` framework
binding and main-window startup on the headless dispatcher. Only platform ports
are replaced; preferences and SQLite use isolated owned storage. Keep both DI
validation and late-bound service resolution covered, await window startup
quiescence before teardown, and restore shared application, renderer and tray
state. These tests do not acquire real instance ownership, audio devices or
network access, and are not native-renderer qualification evidence.

The [runner's legacy shard filters](eng/Run-WindowsIntegrationTests.ps1) retain the existing logical shard names for retained-data comparison: `ui-definitions` also covers conversation and bounded accessibility tests; `native-ux` also covers dispatcher responsiveness, reader scale, and speech caption tests. `ui-platform` covers Evidence Find and the remainder, with exclusions derived from the same prefix lists to avoid gaps or overlaps. Execution partitions are packed separately, as described above.

Rebalance by refreshing the measured durations from a complete successful run, not by hand-assigning classes or using test counts; the packer keeps each method's theory rows together. Keep the [headless UI collection](tests/Kora.Windows.IntegrationTests/HeadlessUiTestGroup.cs) serial within each process; isolated processes must not relax its process-wide dispatcher protection. Every class that uses [`HeadlessSession`](tests/Kora.Windows.IntegrationTests/HeadlessSession.cs) needs `[Collection(nameof(HeadlessUiTestGroup))]` (or another collection that disables parallelization); `HeadlessSession` rejects other callers, because a parallel class races the per-test Avalonia setup and fails only intermittently with a dispatcher thread-ownership error. Update the [scheduling contracts](eng/Test-WindowsIntegrationScheduling.ps1) when changing the packing rules.
Validate complete retained five- or twelve-report TRX evidence with `.\eng\Test-WindowsIntegrationScheduling.ps1 -RetainedResultsDirectory <results-root>`; this checks every recorded case against the current layout, not revised-source hosted timing.

Documentation-only changes need local link/heading, exact example and availability
checks. Changes to the embedded user guide also run its focused tests. They do
not require device/provider trials. Preserve existing anchors or update their
consumers, including links embedded in the guide and historical experiments.

### Native fixture phase evidence

Headless dispatch and the shared native fixture retain a per-test
`native-fixture-phases.json` attachment through xUnit's existing attachment API.
The adapter writes this string attachment as `native-fixture-phases.json.txt`
under the original test's unique-ID directory and links its retained copy in TRX.
It uses MTP's `TimingProperty`, `StepTimingInfo` and `TimingInfo` field shapes,
with the original xUnit execution `TestUniqueId` (including distinct theory
rows), not a reconstructed name or source attribute. The runner's ordinary
adapter-generated per-case timing remains unchanged; its empty `StepTimings`
is not the fixture attachment.
The attachment's `GlobalTiming` covers its observation window, not the entire
test's execution duration.

The stable phase allowlist is `native-ui`, `owned-storage`, `setup`, `context`,
`join`, `evidence-flush` and `disposal`. `native-ui` measures the dispatched
callback, not its queue wait; storage measures fixture construction, context
measures task/interaction-store initialization, and setup measures the complete
fixture initialization. The timed setup wrapper forwards the optional typed
Details and conversation-execution configuration services to the core
initializer unchanged; omitted services remain unavailable. The native settings
regression covers all four composition combinations, independent review and
confirmation, and terminal phase evidence without granting voice consent.
Submitted-conversation completion joins terminal observers before signaling
the worker result. Late-publication regressions defer native presentation with
the existing dispatcher seam, not by blocking a terminal observer while
awaiting that same worker. Keep both dismissal/reset cases and the exact
new-publication, preference-write and forbidden-effect assertions.
Join and evidence flush measure the existing shutdown
owners inside disposal. These intervals can nest and must not be summed as
exclusive CPU time. Repeated phases have distinct ordinal IDs.

Each entered phase publishes `running`; only observed terminal phases enter
`Timing.StepTimings`, with a matching `completed`, `cancelled` or `failed`
`PhaseStates` entry. Elapsed durations and timestamp offsets use a monotonic
clock anchored once to UTC, independent of product clocks and deadline modes.
No exception text, display-name arguments, filenames, content, scope or audit
payload is collected. Report-delivery failure is rethrown after the owning
operation's cleanup boundary, failing the test rather than skipping physical
joins or pretending evidence was retained. During a dispatched callback,
fixture verification defers to that callback's exception boundary so disposal
cannot replace an original failure. Concurrent operation and report-delivery
failures surface together as an `AggregateException`, preserving both original
exceptions without adding their payloads to the attachment. Ambient capture is
valid only while its owning callback is active; inherited late callbacks cannot
reuse an ended ambient operation.

Each of the twelve `windows-execution-results-<partition>` artifacts retains
these test attachments alongside TRX, console output and MTP diagnostics under
its fresh execution directory. Phase attachments and started-test diagnostics
do not substitute for the complete admitted-source catalog and passing reports.

The [foreground PTT lifecycle theory](tests/Kora.Windows.IntegrationTests/ForegroundPttUiContractTests.cs) also retains a separate `foreground-ptt-start.json` string attachment around its unchanged startup wait.
Its [test-only snapshots](tests/Kora.Windows.IntegrationTests/ForegroundPttUiContractTests.StartupEvidence.cs) record allowlisted UI eligibility, focus categories, bubble-observed key handling and synthetic capture state before/after the press and at startup exit.
Bubble `Handled` is an observed routed-event state, not proof of which handler admitted input. Opening cancellation is explicitly `NotExposed`; the fixture does not inspect private production state or infer a timeout from missing capture. No content, control text, device/session identities or exception messages enter this attachment.
The [shared evidence owner](tests/Kora.Windows.IntegrationTests/NativeFixturePhaseTimings.cs) defers attachment failures until cleanup and preserves an original operation failure. These snapshots neither change focus/admission nor extend waits, weaken lifecycle assertions or establish hosted qualification.

A killed host may never publish a terminal test report
or its attachments; absent evidence is not a completed/cancelled phase or a
recoverable historical trace. This instrumentation does not establish the
cause or repair of a hosted job deadline breach, runtime performance
qualification, or eligibility for a different evidence profile. Run the focused
`NativeUx.NativeFixturePhaseTimingTests` with the existing integration test
runner to verify the exact shape, original identity and real headless output.

### Reliable fixture patterns

- Native fixture setup-phase wrappers must forward every supplied dependency,
  including admitted-wake recognition and speech-input configuration, unchanged.
- Coordinate races with explicit completion signals, not sleeps, property-read
  counts or an incomplete command task. Await cancellation acceptance, owned
  resource completion and the exact UI publication separately. Drain dispatcher
  work only after the operation it presents has joined.
- An immediate dispatcher does not serialize UI-bound collection access across
  worker continuations. Gate persistence while enqueuing native inputs, then join
  the owning update before reading saved values or audit snapshots. Independently
  completing operations share current response state; capture each complete
  presentation and verify its exact receipt rather than treating the last title
  as a durable command outcome.
- Concurrent terminal-storage fakes must build message/task receipts from each
  original request's retained snapshot, not mutable fixture-wide selection.
  Force interleaving deterministically and verify both exact retained readbacks.
- Inject one-shot observer faults atomically: cancellation acceptance and
  completion can publish the same Cancelling state concurrently. Retain the
  observer through physical join and verify the exact terminal receipt.
- Preserve production deadlines; use existing fake clocks for non-deadline
  scenarios. Dispose asynchronous fixture owners and release held operations in
  `finally`. See the [microphone ownership regressions](tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.MicrophoneRefreshOwnership.cs).
- Freeze the interaction-storage fixture's timers when holding fake provider
  turns under its frozen clock. The [queued task-output regressions](tests/Kora.Windows.IntegrationTests/SessionsConversationTests.TaskResponseOutput.cs)
  assert that no system timer is created, successful work joins, and original
  expiry at and beyond 15 seconds still withholds pending output.
  Legacy single-execution adapters cannot dispatch another session while the
  original owns its resource. Hold that session's dispatch through exact worker
  joins; keep explicit overlap coverage for the fail-closed `ProviderBusy` result.
- The [pending-clear regressions](tests/Kora.Windows.IntegrationTests/SessionsConversationTests.PendingClear.cs)
  also freeze timers for held fake work and await exact pending-control property
  publication after refresh. An awaited storage read does not join a posted UI
  snapshot; preserve manual-hold and per-original terminal assertions.
- Queued task-output fixtures hold the provider reply, assert exact cross-session
  `ProviderBusy` refusal during overlap, and join the exact queued completion and
  provider quiescence before a fresh review. See the [native output cases](tests/Kora.Windows.IntegrationTests/SessionsConversationTests.TaskResponseOutput.cs).
- A lifecycle acceptance-notification fault must not race into terminal
  retention. The [lifecycle cases](tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ApplicationLifecycle.cs)
  hold the existing model terminal-audit seam until acceptance publication,
  cover both audit/publication orderings, and separately assert terminal
  notification, retained original request/body and exact receipt revisions,
  authoritative task readback, and physical join. Terminal readback failure
  still prevents fresh lifecycle review.
- Concurrent conversation expiry fixtures derive the message/task terminal pair
  from the exact request-owned snapshot before any awaited callback, not mutable
  last-observed fixture slots.
  A concurrent dictionary does not make shared selection/commit atomic; force
  interleaving deterministically and preserve each original's exact receipt.
  The [manual-release regressions](tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ManualDispatch.cs)
  await the shared completion hook for nested completions and held expired
  workers, verifying both exact retained readbacks and preserving original
  authority, timestamps and recovery holds without model execution or answer
  publication.
- Put restricted-storage fixtures under the discovered repository root to avoid
  native path-length limits. Keep unique names, non-reparse checks and owner-only
  ACLs. Explicitly protect every enumerated root, including editor `User`,
  `prompts` and managed `Mcp`; see the [original-edit fixture](tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/WindowsCustomizationStoreTests.InstructionOriginal.cs)
  and [MCP missing-root fixture](tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/WindowsCustomizationStoreTests.Mcp.cs).
  Default directory ownership may differ on elevated runners; a changed-binding
  regression must establish the admitted owner before testing that boundary.
- Missing-root customization fixtures create a unique private current-user-owned
  ancestor, not the storage root itself. The [MCP preparation regression](tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/WindowsCustomizationStoreTests.Mcp.cs)
  asserts that preparation leaves the ancestor empty and its security unchanged;
  the [metadata fixtures](tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/WindowsCustomizationStoreTests.Metadata.cs)
  explicitly protect their enumerated source directories. Reuse exclusive
  restricted-directory creation; never repair an existing source's owner or ACL.
- Reuse migration staging helpers; remove only empty later-version tables,
  never current authority records. Resolve a fresh admitted invocation for each
  grant use. Metadata-only reads must not create/edit files or publish journals.

The [scoped testing guidance](.github/instructions/testing.instructions.md)
owns behavioral regression requirements. Keep case-specific synchronization
details beside the relevant fixture rather than appending delivery notes here.

### Windows theory rows

Every Windows integration theory row replays the native fixture, host
composition and window flow, so rows cost seconds, not milliseconds. Add a row
only when it reaches a distinct native branch: a different control, dispatcher,
window, storage or platform path, or a different end-to-end outcome. Cover
policy variants that one portable owner decides, such as validation reasons,
limits, ordering or eligibility, with portable unit tests against that owner.
Keep one or two native rows that prove the composition reaches it. When the
deciding logic lives in a desktop controller, extract it into
`Kora.Application` first rather than adding native rows per variant. Removing
or moving existing rows still needs its own review proving equivalent coverage.

### Documentation ownership

Use the [design topic index](Design/README.md#topic-owners) to find the canonical
contract. The roadmap owns live delivery/dependencies, Acceptance Criteria owns
qualification, Deferred Validation owns remaining environment trials, Commands
owns exact syntax, and Settings owns current preference controls.
Keep introductions short; link policy rather than paraphrasing it in every
guide. User workflows should not reproduce architecture, test receipts or
planned model schemas. Keep short local safety/unavailability warnings where
their omission could mislead.

Retain dated source/test/trial receipts in evidence or the
[archive](Design/Archive/README.md), not in live status pages. Do not overwrite
failed/blocked observations, transfer old approvals or relabel old bytes as
current qualification.

### Guide links

In `docs/*.md`, use `[Getting started](getting-started.md)`, `[Start here](#start-here)`
or `[Appearance](settings-appearance-and-voice.md#appearance)`. Match the embedded
filename and the GitHub-style heading ID exactly. Use a short, descriptive label.
For one setting, use **Copy Setting ID** from its cog menu, for example
`[Always show](setting:settings.appearance.response-window.always-show)`.
This filters Settings to that row without changing its value. Don't link to a
group, command, source file, website or external resource. Use ordinary paragraph
wrapping, not hard breaks to fit a particular window width.

### Guide pictures

Embedded guides may show bundled pictures from `docs/images` on a line of their
own, for example `![Kora presence in the listening state: teal dots](images/presence-listening.png)`.
Follow the [image profile](Design/Information_Display.md#markdown-and-extensions):
lowercase hyphenated `.png` names, at most 256 KiB and 1024 pixels per side,
drawn at twice the displayed size, with an optional same-size `<name>.light.png`
for the Light theme. Always write meaningful alternative text.

The presence state pictures are generated from the production presence drawing
code. After changing presence colours, particles or drawing, regenerate them,
rebuild and rerun the drift check:

```powershell
$env:KORA_UPDATE_DOCUMENTATION_IMAGES = '1'
dotnet test --project .\tests\Kora.Windows.IntegrationTests\Kora.Windows.IntegrationTests.csproj --configuration Debug --no-build --filter-class "Kora.Windows.IntegrationTests.Presentation.PresenceDocumentationImageTests"
Remove-Item Env:KORA_UPDATE_DOCUMENTATION_IMAGES
dotnet build .\tests\Kora.Windows.IntegrationTests\Kora.Windows.IntegrationTests.csproj --configuration Debug --no-restore
dotnet test --project .\tests\Kora.Windows.IntegrationTests\Kora.Windows.IntegrationTests.csproj --configuration Debug --no-build --filter-class "Kora.Windows.IntegrationTests.Presentation.PresenceDocumentationImageTests"
```

## Logging conventions

Always use source-generated `[LoggerMessage]` partial methods for `ILogger<T>`
diagnostic messages instead of `Log*` extension methods or `LoggerMessage.Define`
delegates. Keep the declarations in `{ClassName}.Logging.cs` beside the class's
other source files, with the same namespace and a matching partial class.
Logging-only helper classes follow the same filename convention; reuse the
existing layer helpers for shared events.

Use structured templates and typed properties, not interpolated messages.
Preserve event IDs, levels, templates, property names, exception parameters, and
callers when reorganizing definitions. Security audit events must continue
through the trusted typed audit path, not ordinary diagnostic messages.

Desktop startup checkpoint diagnostics buffer fixed phase names and monotonic
durations in memory until the existing host logger and retention-policy reads
have completed. Event 304 reports milliseconds since the preceding checkpoint
and since managed `Main` entry; its log timestamp is the later emission time.
The checkpoints distinguish instance verification, ownership, file logging,
store initialization, service composition, policy preparation, Avalonia
platform and XAML setup, main view-model construction and desktop framework
initialization without recording content, paths or identities. The final
`StartupUiIdle` checkpoint is marked by a background-priority dispatcher post
after the startup windows have laid out and rendered, immediately before
deferred startup retention starts. They do not measure process-to-`Main` time
and are not emitted if startup stops before the existing startup-log boundary.

From managed entry, a background warm-up runs SQLite's one-time setup and
builds the interaction store's JSON serializer metadata while ownership and
logging are prepared; startup joins it before service registration. It reads no
stored data and only fills process caches, so a warm-up failure leaves the
normal store path to build the same metadata on first use.

Voluntary Exit emits one typed terminal diagnostic for each invocation: event
125 identifies the phase, actual rejected check or unconfirmed owner, outcome
and exception type when Close was not dispatched; event 126 records
`CloseDispatched`, not process exit or clean resource release. These events use
the current trusted host correlation and contain no input, review bodies,
paths or exception messages. Opaque native boolean/null preparation results
remain `OwnerNotConfirmed`, not inferred user cancellation or unsaved text.
The attempt's first actual failure is retained through final reporting;
reentry and later attempts have independent evidence. Existing generic events
101/102 remain compatible. Confirm actual process exit separately before
replacing binaries.

When Exit arrives while the Sessions window is running a foreground step, such
as opening the chat session just after startup or reading a conversation page,
conversation shutdown waits up to 30 seconds for that step to finish before it
checks whether the session view can be read and saves unsent text. A closed or
no-longer-owned session view ends the wait at once. If the step is still
running after the wait, Exit is refused as before (`ConversationPreparation`,
`OwnerNotConfirmed`) rather than skipping the unsent-text check.

## Test and dependency policies

Tests that install process-wide activity listeners belong to the nonparallel
`Host tracing` collection. Its collection definition prevents unrelated host
requests in other test collections from entering a test's evidence sink or
changing its sampling assumptions. Other collections remain parallel.
Project-specific action/definition layout and registration belong in the
[extension guides](EXTENDING-KORA.md), not another policy copy here.

Run the dependency-license gate before adding or upgrading a package:

```powershell
.\eng\Test-DependencyLicenses.ps1
```

The gate covers projects in `Kora.slnx`, not isolated experiments. Experimental
dependencies require separate recorded review and cannot enter production or
publish archives without the admission steps in the
[dependency license policy](DEPENDENCY-LICENSES.md#experimental-dependencies).

For changes to source delivery, also run the
[managed-source ownership/failure and stage-inspection tests](Design/Distribution_And_Updates.md#verification-snapshot-2026-10-06)
with fresh dedicated scratch directories outside all repositories. These
script checks do not install or launch Kora; a real exact-revision source
publish/static verification is a separate permitted build check, not
protected/installed acceptance.
Distribution tooling and static native/runtime/import/resource checks now live
under `eng`, including the [both-RID publish contracts](eng/Test-PublishContracts.ps1).
Use fresh inspection evidence outside the payload and fresh fixture outputs
outside all repositories. Source interface 1.1.0 does not adopt/relabel older
owner/tool-path receipts; historical experiment evidence is archived unchanged.
The synthetic source-bootstrap fixtures temporarily isolate `GITHUB_ACTIONS`
and restore it afterward, so their scratch revisions do not inherit the
calling workflow's source identity. Production revision checks remain enforced.

If an intentional dependency change alters the notice report, review the new
license and provenance first. Add an approved license identifier or a
version-specific metadata override only with evidence, then regenerate:

```powershell
.\eng\Test-DependencyLicenses.ps1 -UpdateNotice
```

Commit the resulting `THIRD-PARTY-NOTICES.md` change with the package and lock
file changes.

KokoroSharp's unused LGPL OpenAL native dependency remains visible in the
license report but is excluded from Kora's Windows build/publish assets.
Run `.\eng\Test-InstallerPayloadContracts.ps1` after changing those exclusions;
it checks actual MSBuild asset rejection and refuses forbidden native payloads
before installer staging, including attempts to regenerate their manifests.
See the [reviewed dependency disposition](DEPENDENCY-LICENSES.md#automated-nuget-control).

Avalonia 12.2 queues bring-into-view requests until layout. Native table
inspection flushes that layout before its existing admission recheck and focus;
the row-inspection regressions preserve retirement during scrolling or focus.

Package versions are centralized in `Directory.Packages.props`; project-level
overrides are rejected. After an intentional reviewed version change, refresh
locked dependencies with `dotnet restore .\Kora.slnx --force-evaluate`, then run
the license gate and review the lock/notice changes.
