# Dependency Catalogue: Implemented, Experimental and Planned

Status: source-backed design inventory, not a machine-readable setup manifest
or a claim of release acceptance. Windows is the only supported application OS.
Linux build/packaging tools are not application dependencies on users' machines.

This is the canonical inventory of external capability dependencies and known
future requirements. [Environment Setup](Environment_Setup.md) owns detection,
consent, installation/configuration, cancellation, readiness and refusal policy.
[Distribution](Distribution_And_Updates.md) owns launch prerequisites and
protected installation; the [roadmap](Implementation_Roadmap.md) owns delivery.

## Meaning of Optional

- **Launch prerequisite:** required before the current framework-dependent
  process can run; not something a running Kora setup handler can repair first.
- **Bundled implementation:** library, native asset or first-party adapter
  delivered with Kora. Declining its capability does not currently remove its
  files or establish that its loader requirements can be omitted.
- **User-optional dependency:** external software, model/voice data, device,
  account or permission needed only for a selected capability. Users may decline
  it and keep the supported dependency-qualified deterministic command subset.
- **Experimental/planned requirement:** not composed into the current product.
  An experiment's versions, language bindings and tools are not selected
  production prerequisites.

Optional for a user does not mean optional for required product acceptance:
for example, A2 still needs a proved local inference adapter. Missing or declined
dependencies must not trigger cloud fallback, hidden downloads or repeated
installation attempts. Full durable refusal/re-entry and installer-assistance
reconciliation remain R10/R17 work; existing setup handlers are not proof of
that complete policy.

## Launch, Bundled and Build Requirements

| Requirement | Current evidence and boundary |
|---|---|
| .NET runtime | Current .NET 11 win-x64/win-x86 output declares only `Microsoft.NETCore.App` 11.0.0. Require a supported patched .NET 11 runtime for the payload architecture, not an SDK; the installer's x64 Desktop Runtime prerequisite includes that base runtime. See the [launch baseline](Distribution_And_Updates.md#launch-prerequisite-baseline). |
| Native VC++ runtime | Published ONNX DLL imports include `VCRUNTIME140.dll`, `VCRUNTIME140_1.dll`, `MSVCP140.dll` and `MSVCP140_1.dll`. The WiX/Burn POC pins VC++ v14 x64 Redistributable 14.51.36247.0 as its candidate delivery prerequisite; production qualification, actual loader closure and runtime-only Windows trials remain open. Declining Ollama/Kokoro is not evidence that these launch dependencies disappear. |
| Bundled libraries | [Central versions](../Directory.Packages.props) pin KokoroSharp, MisakiSharp, ONNX Runtime, NAudio, System.Speech, Microsoft.Data.Sqlite, Markdig, SkiaSharp and Avalonia/logging libraries; [third-party notices](../THIRD-PARTY-NOTICES.md) inventory the exact restored versions. These are build inputs, not optional user installations. Microsoft.Data.Sqlite transitively supplies SQLitePCLRaw.bundle_e_sqlite3 and matching native assets; this existing pairing is the approved standard-SQLite route, with no new encrypted codec. Inventory the complete restored/published closure and licences per release. |
| Storage and OS facilities | Bundled standard SQLite serves composed task/question/grant/audit/conversation stores under verified private supplied-profile permissions; it is not a server, optional download or ambient library. [D-009](Decision_Register.md#approved-profile-secured-sqlite-baseline---2026-10-06) supersedes mandatory database encryption/key/rekey/codec admission. Copies outside the private boundary are readable; credentials remain OS protected. [Storage lifecycle](Deferred_Validation.md#storage-admission-follow-up) and packaged native loading/protection retain their separate qualification gates. |
| Source build and packaging | Managed-source installation needs the selected .NET SDK and Git/build tooling; binary users do not. NSIS/SCons acquisition/build code remains retired. Maintained [source delivery](../eng/Invoke-SourceBootstrap.ps1) and [native/runtime inspection](../eng/Inspect-Publish.ps1) now supersede the distribution-only source/native proof executables; their [historical receipts](../experiments/r02-distribution-proof/README.md) retain their original source/profile, not routine Kora launch or new release evidence. The [WiX 7.0.0 MSI/custom Burn installer](../installer/README.md) uses the pinned SDK, Avalonia and self-contained bootstrapper runtime with explicit prerequisite chains. Licence/notice controls run during packaging; external-asset and installed closure qualification remain separate R17 work. Use Linux for portable build/cross-publish and Windows for WiX packaging, not another application OS. |

R04's subsequent actual-package evaluation resolved acquisition and passed
basic x64 encrypted database/WAL and tamper checks, but **SQLite3MC 2.4.0 is
rejected for production** because of post-release VFS corruption/temporary-file
fixes and unresolved component permissions/notices. [D-009](Decision_Register.md#lifecycle-and-integration-closure)
records the historical evidence. The owner then chose standard SQLite/private
profile permissions, so an encrypted source-build/replacement route is no
longer required. Nothing was added to the production dependency closure.

[R30](Implementation_Roadmap.md#optional-and-deferred-work) records optional
database encryption for reconsideration when a suitable maintained,
redistributable provider package becomes available. This is future backlog,
not a current dependency change or a reason to block standard SQLite.

The previously inspected publish closure paired **Microsoft.Data.Sqlite 10.0.12**
with **SQLitePCLRaw bundle/core/provider/lib e_sqlite3 2.1.12**. This is historical
inspection evidence, not a receipt for the current centrally selected packages.
The native dependency metadata declares file version **3.53.3.0**; this is
packaging metadata, not an installed execution receipt. Final x64/x86 native
PE hashes, machines and dependency declarations match the previously inspected
closure; `e_sqlite3.dll` imports KERNEL32 only. No new VC++ prerequisite or
installer dependency is introduced by this continuation. Existing licence/
notice and exact-file payload checks pass; installed loading remains separate.

The OS probes currently require Windows 10 build 19041 or later for speech.
That check is not an accepted Windows support matrix or hardware floor; D-007
still requires actual supported-version, device and packaged-host evidence.

## Bundled Worker Preparation Boundary

The [native contained-runtime registration operation](Environment_Setup.md#bundled-contained-runtime-registration)
now prepares/verifies a device-local pin of an **already installed,
independently protected** PowerShell 7.4-or-later x64 family installation at the
single host-selected Program Files location. It measures the exact local
inventory, declared assets, protection, native metadata and installed notices;
it does not choose upstream distribution bytes or authenticate companion files
as an upstream release. No new runtime acquisition offer, package manager,
native installation, PATH fallback, profile enablement or removal ownership is
introduced. The existing generic PowerShell setup/probe below remains separate.
Protected bundled deployment and external native/OS closure qualification are
still release-owned. Local registration preparation is not W1-W4 or execution
readiness.

## Implemented User-Optional Dependencies

These handlers/probes are registered in the current
[desktop composition](../src/Kora/Program.cs). Detection and scoped setup exist
where stated; production quality, containment and installer assistance are
separate gates.

| Dependency / baseline | Capability and current implementation | When absent or declined; setup/ownership |
|---|---|---|
| PowerShell **7.x, 7.4 or later** | [Setup service](../src/Kora.Windows/Dependencies/WindowsPowerShellSetupService.cs) executes a bounded no-profile version probe at supported locations. [Installation runner](../src/Kora.Windows/Dependencies/PowerShellProcessRunner.cs) requests per-user `Microsoft.PowerShell` from winget and re-probes; no exact installation version is pinned. This is interpreter readiness, **not** a shipping script/worker runner. | Future PowerShell-backed commands are unavailable without an admitted interpreter. Native commands do not acquire an interpreter requirement merely by being built in. Reuse supported existing installations; consented setup does not grant execution authority. R11 still owns protected dependency admission and contained execution. |
| GitHub Copilot CLI **1.x, 1.0.114 or later** | [Setup service](../src/Kora.Windows/Dependencies/CopilotCliSetupService.cs) installs `GitHub.Copilot` for the current user through winget, or runs the verified older 1.x executable's `update stable`. [Discovery](../src/Kora.Windows/Dependencies/CopilotRuntimeLocator.cs) checks fixed supported locations, the GitHub publisher signature and supported version. Installer inspection creates no runtime storage or execution approval. | Copilot requests are unavailable without a verified CLI and separately signed-in account. Installer preparation neither signs in nor grants account, disclosure or request authority. Ready installations are reused; untrusted or unsupported-family executables are not run to update them. |
| Ollama; installation pin **0.35.1**, `Ollama.Ollama` | [Setup service](../src/Kora.Windows/Dependencies/WindowsOllamaSetupService.cs) offers per-user winget installation and can start its owned server at `127.0.0.1:11434`. [Readiness probe](../src/Kora.Windows/Dependencies/LocalInferenceDependencyProbe.cs) checks runtime metadata, the pinned model and functional inference. Existing endpoint identification is not exact-version certification. | Local inference is unavailable; deterministic commands remain. No automatic remote substitute. Preserve existing installations/settings; do not overwrite an unknown/unresponsive endpoint. The install pin is the bootstrap baseline, not a claim that every existing version is supported or D-003 is closed. |
| Ollama model **`qwen3:1.7b`**, approximately **1.36 GB** | Separately downloaded model for current local answers, clarifying questions and bounded registered-action proposals. Its expected SHA-256 model digest is pinned in the [setup service](../src/Kora.Windows/Dependencies/WindowsOllamaSetupService.cs); readiness requires the matching digest and a completed inference response. | An installed server alone does not make inference ready. Explain model download/network/storage before consent; mismatched existing model identity is rejected, not silently replaced. Model licence, CPU/RAM floor, quality, cancellation and network-blocked A2 evidence remain D-003 work. |
| Windows English speech recognition resources, microphone and permission | [Voice probe](../src/Kora.Windows/Dependencies/WindowsVoiceDependencyProbe.cs) checks an installed English Windows recognizer, active capture endpoints/default selection and microphone access. Windows manages speech/language components; no speech-pack downloader is implemented here. | Recognition/listening is unavailable until resources/device/permission and saved consent plus fresh host gates are satisfied. Native typed/mouse recovery remains available. Selecting/installing a pack or device never authorises capture. Resource identities/OS provisioning and actual compatibility must be reviewed before adding automated installation. Current grammar recognition is not the accepted production wake front-end. |
| Windows SAPI TTS voices/language resources and output device | [TTS probe](../src/Kora.Windows/Dependencies/WindowsTextToSpeechDependencyProbe.cs) checks enabled installed voices, culture/default selection and output readiness. [Speech service](../src/Kora.Windows/Audio/WindowsTextToSpeechService.cs) uses installed voices; installing additional OS voices is not a current Kora installer chain. | Missing voice/output, muted output or incompatible selection is reported; visual responses remain. An available voice can be selected explicitly or a compatible Windows speech pack obtained through the OS workflow. Do not equate a recognition language pack with a usable TTS voice. |
| Optional **Kokoro v2.0.0 assets**: FP16 ONNX model and voice archive | [Provider](../src/Kora.Windows/Audio/KokoroTextToSpeechProvider.cs) downloads/verifies model and voices from the pinned KokoroSharpBinaries release into the local Kora speech store. Total download is **229,449,998 bytes**; staging/extracted disk use is additional. This enables local neural TTS, not recognition, wake detection or identity verification. | No download unless selected/approved. Windows voices remain a separate selectable option when ready, and visual output remains available. Preserve user/provider selection; do not claim automatic fallback from a failed selected voice. Code/model/voice redistribution review remains distinct from hash verification. |
| Windows Package Manager **winget** and network access | Current PowerShell/Ollama/Copilot installation runners depend on the user's WindowsApps `winget.exe` and its winget source. Installer preflight checks executable presence without running it; this does not certify its version, source, network or policy access. Model/Kokoro acquisition also needs its declared network sources. | Missing/unverifiable winget blocks fresh PowerShell/Ollama/Copilot installation before approval, not Kora-only installation, model/voice preparation using an existing runtime or a verified Copilot self-update. Kora does not install winget or change sources. Install/repair App Installer through Windows, then check dependencies again. Acquisition failures remain explicit; no arbitrary alternative installer is used. |

### Kokoro Asset Identities

The [WiX/Burn POC](../installer/README.md#selectable-optional-components) exposes
the implemented PowerShell, Copilot CLI, Ollama/Qwen, and Kokoro dependencies as unchecked
install-time selections, reusing these app services and identities. It also
chains hash-pinned .NET Desktop 11.0.0 and VC++ 14.51.36247.0 x64 prerequisites
before Kora, reusing compatible newer installations. This does not close the
installed loader/ownership, model quality, or redistribution gates.

The implementation currently pins the following downloads, separate from the
KokoroSharp NuGet version. These are reproducible observed identities, not
publisher authentication or redistribution clearance.

| Asset | Source | Download bytes | SHA-256 |
|---|---|---|---|
| `kokoro-fp16.onnx` | [KokoroSharpBinaries v2.0.0 model](https://github.com/Lyrcaxis/KokoroSharpBinaries/releases/download/v2.0.0/kokoro-fp16.onnx) | 163,636,560 | `027A25B14AEF7D3AE57FD09301EBEFBEC868E79D55213D07E4F3AF442F5BA352` |
| `voices.zip` | [KokoroSharpBinaries v2.0.0 voices](https://github.com/Lyrcaxis/KokoroSharpBinaries/releases/download/v2.0.0/voices.zip) | 65,813,438 | `313D823EE9EA8828C14B28042B933BBC03955D402AFB785CBE0B877827D3EA1D` |

The current [optional speech offer](../src/Kora.Application/ViewModels/MainViewModel.cs)
records its initial handling/missing-provider notification; that limited
behaviour is not evidence of a universal provider/dependency refusal registry.
Installer-provisioned assets are not trusted merely because the installer said
they were installed.

The [local-inference qualification plan](Local_Inference.md) records additional
candidate metadata: the published Ollama installer is **1,580,352,416 bytes**
and the model blobs total **1,359,293,444 bytes**. A fresh acquisition is roughly
**2.94 GB** before overhead, not merely the 1.36 GB model; expanded runtime,
staging, per-volume disk headroom and inference RAM remain unmeasured. The
current 2 GB model-volume guard is not a total provisioning budget. Tagged
Ollama source MIT and manifest-linked model Apache-2.0 licence evidence is
recorded, but installed executable/weight integrity, native notices and
distribution clearance remain open. Public metadata does not qualify an
installed runtime or close D-003/D-007.

## Hands-Free Preparation Offer, Not Capture Qualification

The [Windows catalogue](../src/Kora.Windows/Audio/HandsFreeSetupCatalogue.cs)
is the single executable authority for exact source URLs, size/SHA-256 and
notice identities. It pins PocketSphinx 5.1.1 official commit
`511126b492dcb267cf30d49d631946d7b61a9530` en-US acoustic files and dictionary,
Silero 6.2 official commit `be95df9152c0d7618fa1edfeb296fc3dae32376f`
`silero_vad.onnx`, and separate CMU/Alpha Cephei/Silero notices. The CMU
dictionary notice is pinned at `74790861f652b15e4ac49015a90074ad62a27690`;
the engine licence is not substituted for acoustic or dictionary notices.

The 13-file data offer downloads **12,222,276 bytes** into the interactive user's
private speech-component store. It excludes general language models and
native executable acquisition. The source-built Windows x64 CPU
[bundled library](../src/Kora.Windows/Audio/Native/README.md) is 668,672 bytes
and imports only KERNEL32. No Python wheel or third-party native package is used.
The shared Settings/Burn service performs exact review, explicit consent,
verified atomic publication, reconstruction, verification and reviewed removal.
Decline/offline/missing assets never cause automatic acquisition.

Only the inert **asset binder** is verified by preparation. Configured-name,
playback and acoustic capture qualification remains absent, and the production
stage is unavailable. The 512 MiB RAM budget is a disclosed planning estimate,
not measured enablement evidence. No native/model inference, microphone
recording, learning or profile selection is performed by this operation.

## Experimental Speech Candidates, Not Production Installs

The [R02 speech inventory](../experiments/r02-speech-proof/candidates.json)
records these reviewed candidates. All require separate code/model licence,
Windows native/.NET packaging and acoustic/privacy acceptance. The experiment's
CPython 3.12 environment and hash-pinned wheels are research tooling, not a
decision to require Python on end-user machines.

| Candidate | Actual evidence / unresolved requirements |
|---|---|
| sherpa-onnx/core **1.13.8**, English GigaSpeech **3.3M KWS 2024-01-01** assets | Windows Python file-based synthetic KORA keyword trial only; no production threshold, packaged .NET admission, acoustic corpus or playback rejection acceptance. Account-free local candidate; model/data-rights review remains separate from the engine licence. |
| openWakeWord **0.6.0** | Not installed/run; no cleared Kora classifier. Apache-2.0 code does not make supplied **CC BY-NC-SA 4.0** pretrained models permissive production assets. Custom-model/data rights and dependency closure are unresolved. |
| Picovoice Porcupine **4.0.3** | Not installed/run; no approved account/AccessKey, custom Windows Kora profile or agreement. Public binding licence does not grant proprietary engine/model redistribution. Cold disconnected licensing and usage metadata are unverified. |

None replaces current recognition or proves D-002/D-007. See the
[speech proof](../experiments/r02-speech-proof/README.md) for actual versus blocked
measurements rather than treating candidate availability as acceptance.

## Proposed Local Transcription Dependency Pins

These are source and package catalogue identities for the
[D-002 proposal](Decision_Register.md#first-additional-local-transcription-profile---2026-12-22),
not approved dependency sets. The target for evaluation is Windows x64 CPU.
No dependencies or lock files change.

| Component | Verified upstream identity and licence |
|---|---|
| Whisper.net and whisper.cpp (first candidate) | [Stable `1.9.6` release](https://github.com/sandrohanea/whisper.net/releases/tag/1.9.6), commit `eb7fdccbe5cfd3ad2102f7360aed8621c0ea4902`; [Whisper.net MIT licence](https://github.com/sandrohanea/whisper.net/blob/1.9.6/LICENSE) and [whisper.cpp MIT licence at the submodule revision](https://github.com/ggml-org/whisper.cpp/blob/96ec4d9823e9d0211944172da35f9f29134af990/LICENSE). Pin [managed `Whisper.net` `1.9.6`](https://www.nuget.org/packages/Whisper.net/1.9.6) and [native `Whisper.net.Runtime` `1.9.6`](https://www.nuget.org/packages/Whisper.net.Runtime/1.9.6). The [tagged API and runtime docs](https://github.com/sandrohanea/whisper.net/blob/1.9.6/readme.md) show `WhisperFactory.FromPath` and `ProcessAsync` for local decoding, and list Windows 11 or Windows Server 2022 or newer, the VS 2022 x64 C++ redistributable, and AVX, AVX2, FMA and F16C for this CPU runtime. [`Whisper.net.Runtime.NoAvx` `1.9.6`](https://www.nuget.org/packages/Whisper.net.Runtime.NoAvx/1.9.6) is published but not part of this profile; it would need separate qualification, not silent substitution. |
| Whisper `base.en` | English-only, non-quantized GGML `classic/ggml-base.en.bin` from the [Whisper.net publisher mirror at the `v5` revision](https://huggingface.co/sandrohanea/whisper.net/blob/3172f1d6a8051229081aeb628e7021e0ee6217a3/classic/ggml-base.en.bin). [OpenAI lists the original code and weights as MIT](https://github.com/openai/whisper#license). The candidate loads a prepared local file; the publisher's downloader is not part of capture or decoding. |
| sherpa-onnx source and .NET packages | [Release `v2.0.4`](https://github.com/k2-fsa/sherpa-onnx/releases/tag/v2.0.4), commit `4d40f91e0ddedf4bc7937aee5a2ca5862785a745`, [Apache-2.0 source licence](https://github.com/k2-fsa/sherpa-onnx/blob/4d40f91e0ddedf4bc7937aee5a2ca5862785a745/LICENSE). NuGet lists [managed `org.k2fsa.sherpa.onnx` `2.0.4`](https://www.nuget.org/packages/org.k2fsa.sherpa.onnx/2.0.4) and [native `org.k2fsa.sherpa.onnx.runtime.win-x64` `2.0.4`](https://www.nuget.org/packages/org.k2fsa.sherpa.onnx.runtime.win-x64/2.0.4). The managed package declares minimum versions for multiple runtime packages; this is not a resolved Windows-only dependency set. |
| Offline Moonshine Tiny English int8 (second candidate) | sherpa-onnx [`asr-models` asset](https://github.com/k2-fsa/sherpa-onnx/releases/tag/asr-models) `sherpa-onnx-moonshine-tiny-en-int8.tar.bz2` (asset `201857349`). The [tagged .NET example](https://github.com/k2-fsa/sherpa-onnx/blob/v2.0.4/dotnet-examples/offline-decode-files/run-moonshine.sh) uses `preprocess.onnx`, `encode.int8.onnx`, `uncached_decode.int8.onnx`, `cached_decode.int8.onnx` and `tokens.txt`. [Moonshine's publisher terms](https://github.com/moonshine-ai/moonshine/blob/v0.1.6/LICENSE) cover the original English model under MIT; that does not verify the converted archive's contents or notices. |
| Silero VAD for near-live segmentation | The [tagged sherpa-onnx segmentation example](https://github.com/k2-fsa/sherpa-onnx/blob/v2.0.4/nodejs-examples/test-vad-with-non-streaming-asr-moonshine.js) pairs that offline model with `silero_vad.onnx` from the same `asr-models` release (asset `271935959`). [Silero's source licence is MIT](https://github.com/snakers4/silero-vad/blob/v6.2/LICENSE); the asset's exact upstream revision and equivalence to Kora's existing Silero `v6.2` payload are not verified. |

At the sherpa-onnx pin, [.NET streaming configuration](https://github.com/k2-fsa/sherpa-onnx/blob/4d40f91e0ddedf4bc7937aee5a2ca5862785a745/scripts/dotnet/OnlineModelConfig.cs)
has no Moonshine entry. The second candidate uses the [.NET VAD segment queue](https://github.com/k2-fsa/sherpa-onnx/blob/v2.0.4/scripts/dotnet/VoiceActivityDetector.cs)
and [.NET offline recognizer](https://github.com/k2-fsa/sherpa-onnx/blob/v2.0.4/scripts/dotnet/OfflineRecognizer.cs)
to decode completed segments. The retired Tiny Streaming model is not a
dependency pin.

**Unverified:** per-file byte digests for the model payloads, native payload
hashes and the exact resolved native dependency sets, and
redistribution terms and notices for the final model/native payloads as
shipped or mirrored by Kora. The upstream licence statements do not close
that review. No model or package bytes were acquired or tested for this
proposal, and existing PocketSphinx/Silero evidence does not qualify it.
Do not install, package or enable the profile on the strength of these pins.
It stays unavailable until the
[Configurable Local Speech Input Gate](Acceptance_Criteria.md#configurable-local-speech-input-gate)
passes for the exact supported stack.

## Known Future Capability Dependencies

The [local speech-input comparison](Speech_Input.md#provider-choices-and-selection)
keeps Windows recognition as the baseline, Whisper.net as the first candidate,
offline Moonshine with Silero VAD as the second and Parakeet as a comparison
reference. No new dependency is admitted.
When qualified, independently installable speech components must appear in the
same approved catalogue for optional install-time assistance and Settings,
following the [speech setup lifecycle](Environment_Setup.md#optional-local-speech-component-lifecycle).
Record model data separately from bundled native libraries and required launch
runtimes; account for sizes, backend/hardware support, shared ownership,
verification, removal and version compatibility. Installed is not selected,
qualified or consented for microphone use.

Existing optional speech data supports native and exact typed/activated
`settings.speech-audio.input.components` install/remove reviews with separate confirm/cancel. Voice must
read the complete inventory and bytes under the speech/privacy policy; removal
still rejects unknown/shared/absent data. Removing the active recognizer stops
voice input, with native reinstall retained in Settings > Speech & audio
([command owner](../src/Kora.Application/ViewModels/MainViewModel.SpeechComponents.cs),
[shared service](../src/Kora.Application/Dependencies/SpeechComponentSetupService.cs)).

Selections/versions below are deliberately unresolved unless already identified
above. Setup must register a reviewed first-party handler only after the
corresponding implementation and decision are admitted; acquiring a package
cannot add missing adapter code to Kora.

| Capability and requirements | Status / delivery gate | Absence, decline and setup boundary |
|---|---|---|
| Additional hosted adapters and their SDK/runtime/CLI, accounts and approved endpoints | Copilot and Claude are already composed in [provider registration](../src/Kora/ProviderProfileComposition.cs); Copilot's external CLI is listed above, while Claude uses the bundled Anthropic client and a separately verified API key. Other adapters, including Codex, need their own [hosted-service control-point proof](Architecture.md#hosted-service-integration-proof) and selected dependencies. | No mandatory generic hosted-provider install package is assumed. Declining disables that remote provider only; a ready local provider or deterministic subset remains. Authentication/credentials/egress are host-owned and must not enable provider tools outside mediation. |
| Independent management inference: supported provider session/concurrency, quota and cost envelope | D-004 / R13; provider-specific runtime/account requirements follow the admitted adapter, not a second blanket AI installation. | Deterministic routing/status fallback remains; enabling management does not approve additional accounts, subscriptions or task context disclosure. |
| Other model adapters: Foundry/OpenAI or additional local engines/models | [Extensibility](Extensibility.md#feature-placement) names directions, not implemented alternatives or pinned packages. New provider admission/egress decisions are required. | Explicit provider selection, credentials, terms/cost and network approval; no automatic installation/sign-in or cloud fallback when a selected provider fails. |
| Production wake/custom activation-name profiles, VAD/endpointing, activated transcription and playback/echo handling | D-002 / D-007 / R09; experimental candidates above do not choose the full stack. Model files, native dependencies, hardware floor, custom-profile training/data rights and any licensed account requirements remain selection work. | Missing ready speech stack disables affected voice activation; typed/native controls remain. Voice assets are optional per user, but required advertised A1 voice must pass its gates. No ambient training/transcription to obtain missing resources. |
| Frequent-speaker learner and derived local profiles; separately enrolled verifier/anti-spoof assets and native reauthentication | D-006 / R24; [optional learning and verification](Extensibility.md#feature-placement). No engine/model version selected. Windows Hello or equivalent protected OS enrollment workflow is a verifier requirement, not compulsory baseline voice biometrics. | Separate consent/enrollment; profile-local protected data, reset/delete and quality/privacy proofs. Missing either does not block baseline voice. Learning is personalization, not identity or grants; no remote biometric processing. |
| Communication detectors: tested Teams local signals; optional Graph own-presence account/API; later Zoom/Slack/Discord/browser adapters | R15; [call-aware contract](Call_Aware_Speech.md#teams-detection). Current composition uses [CommunicationActivityCallStateService](../src/Kora.Application/Communication/CommunicationActivityCallStateService.cs) with the [Windows communication activity source](../src/Kora.Windows/Communication/WindowsCommunicationsActivitySource.cs). Graph requires work/school account and delegated `Presence.Read`; package/adapter versions remain unselected. | Do not install communication apps just to run Kora. Manual call mode remains; automatic detection requires its own enabled and qualified profile. Failed enabled detectors become Unknown, not Clear. Graph requires explicit account/network consent and is unavailable under local-only policy; no tenant-wide/write permission. |
| MCP servers/connectors, chosen transports, server runtime, identity/account and endpoint permissions | R20/R21/R23; [MCP boundary](Extensibility.md#mcp-external-system-functionality). Server-specific packages and supported versions are selected per connection. Node/Python/container tooling is needed only if the admitted selected server actually requires it, not as a blanket Kora dependency. | Missing/declined server disables its tools. Local servers still need executable identity/containment review; remote servers retain service-side responsibility. Kora's possible server exposure is separate deferred R29 work, disabled by default. |
| Enterprise sources such as Work IQ, GitHub, Azure DevOps and SharePoint; later Git/write or desktop/browser automation tools | R20/R26/R28; [feature placement](Extensibility.md#feature-placement). Selected connector may need tenant/service entitlement, authentication and API scopes; no universal credential/package set exists. | Not core prerequisites. Obtain narrow account/source/resource grants per connector and preserve local-only policy. Read support is not write/automation admission, nor permission to mutate Kora repositories. |
| Local file/folder ingestion and lexical retrieval | R26.1/R26.2; the initial [file/folder design](File_And_Folder_Ingestion.md#initial-format-and-scope-boundary) deliberately uses host-owned Windows reads plus deterministic UTF-8 text/Markdown extraction and lexical indexing, with no new parser, embedding, Office, browser or watcher dependency. | Missing R26 host contracts disable ingestion; package availability cannot substitute for source identity, storage, settings, retrieval, citations, retention or acceptance. Unsupported formats are reported, not sent to a cloud parser or treated as text. |
| Isolated embedded browser integration, potentially WebView2-backed, and any renderer runtime | R25; [browser contract](Information_Display.md#browser-content) leaves the package/version unselected. Native embedded-guide Markdown already ships and is not general web/result rendering. | WebView2 is a candidate, not a current required runtime or automatic download. If no admitted embedded viewer is ready, disclose unavailability and offer an explicit external-browser action; retain bounded native/source output. |
| Mermaid and later math/rich renderers; OCR, visual extraction, embeddings/ranking and indexing models | R25/R26; [rich-content rules](Information_Display.md#mermaid) and [feature placement](Extensibility.md#feature-placement). Engine/model/asset identities remain unselected; fixed trusted renderers should be pinned/bundled after admission, not fetched from document URLs/CDNs. | Unsupported content remains labelled text/source. Image/screen/source collection and model downloads require their own consent; no ambient collection, arbitrary plugin loading or silent remote assets. |
| Registered protected workers/interpreters and future executable-skill/application dependency closures | R11/D-013 for fixed bundled actions; R27 for broader executables. Current PowerShell readiness is not containment admission. Future [executable skill requirements](Skill_Storage.md#future-user-provided-executable-skills) derive from actual reviewed imports/profiles. | Unsupported/missing closure disables affected execution, with no PATH/shell substitution or tool-directed installation. Native deterministic controls do not all require PowerShell. Bundled resources/workers are application release content, not writable user dependency setup. |

## Version Hosting and Future Maintenance Requirements

**GitHub Releases is the sole current version host**, for both prereleases and
production releases of `roryprimrose/Kora`. It is not a dependency on a GitHub
CLI, Git checkout or GitHub account for a public binary user's ordinary launch.
Discovery is a trusted maintenance network operation; offline policy may defer
it without disabling local commands or claiming the installation is current.

Production discovery excludes drafts and prereleases. An explicitly chosen
preview channel may discover published prereleases; drafts remain excluded.
GitHub CI artifacts, `main` commits and this experiment's setup EXEs are not
released versions. The [release discovery contract](Distribution_And_Updates.md#hosted-release-feed-and-notify-only-interaction)
owns exact origin/channel/version/architecture/byte identity and failure handling.
Production candidates are built from approved protected version tags, with an
early already-published check and no overwriting released versions; see
[tag and publication rules](Distribution_And_Updates.md#build-versions-and-publication-pre-check).

Current maintenance is **notify-only**, not an implemented install-capable
updater or a new skill. A future in-app "Install update" action needs R29 scope
approval and independent authenticated signed metadata/root trust, protected
maintenance configuration, exact host-owned approval, OS-authorised protected
installation and quiescence/verification/recovery evidence. Release notes,
skill instructions, a release tag or a hash from the same GitHub response
cannot supply independent update trust or installation authority.
Any installer/helper or metadata-verification library is a future packaging
choice, not a selected mandatory dependency. See
[update ownership](Distribution_And_Updates.md#update-ownership-and-deployment-mode).

## Turning This Inventory into Setup and Acceptance

R10 must turn admitted entries into the versioned host-owned catalogue with
capability IDs, platform/architecture/version ranges, reviewed source and
licence identities, hash/signature verification, storage/download/resource
estimates, bounded probes, consent/cancellation, durable refusal and removal
ownership. Do not parse this Markdown into executable installation plans.

R17's optional installer assistance uses those same entries and may be skipped
without any provider choice. Application setup must still detect/reconcile and
verify actual state. Test each absent, declined, incompatible, failed and
pre-existing dependency against advertised command availability, preserving
previous user installations/data and avoiding automatic cloud fallback or
retries. [Environment acceptance](Acceptance_Criteria.md#environment-setup-gate)
and D-001 through D-007/D-013 still apply; this inventory closes no release gate.
