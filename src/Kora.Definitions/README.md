# Kora.Definitions

One portable content/resource project for bundled behavior definitions. Start
with [Extending Kora](../../EXTENDING-KORA.md) and
[Contributing](../../CONTRIBUTING.md). The authoritative organization and agent
design is [Bundled Definitions and Agent Profiles](../../Design/Commands_Tools_And_Skills.md#bundled-definitions-and-agent-profiles);
[Built-In Skills](../../Design/Built_In_Skills.md) owns package integrity and
execution admission policy.

## Project structure and definition types

[Kora.Definitions.csproj](Kora.Definitions.csproj) targets `net11.0` and references
Core for portable validation/digest rules. It references neither Tools nor
Application, Windows, desktop, Avalonia or provider SDKs. It is **not** one
project per definition type, and it does not implement C# tool effects.

| Kind | Purpose | Current source/status |
|---|---|---|
| Skills | Versioned outcome, selection guidance, instructions, fixtures and registered task/tool references. | [Skills](Skills): fixed embedded package inspection plus explicit instruction selection for local-model requests; scripts remain unavailable. |
| Prompts | Reusable bounded USER requests with explicit literal inputs. | [Rewrite for clarity](Prompts/rewrite-for-clarity.prompt.md), explicitly registered immutable source using the canonical reviewed conversation submission. |
| Instructions | Guidance for model requests. | [Built-in sensitive data instruction](Instructions/EmbeddedInstructionCatalogue.cs); a skill's own instructions remain in its package. |
| Agents | Named declarative task profiles referencing guidance, skills, admitted tools and runtime/locality/budget constraints. | Planned/gated; no profile loader or agent runtime exists. |

Do not create empty `Agents` folders or placeholder
loaders. The legacy JSON selector/system framing was removed with the unreachable
Windows `api/generate` reasoner, not moved to this project. Its fallback proposal
tree is retired; unmatched requests outside session routing
[reject without sending](../Kora.Application/ViewModels/MainViewModel.cs).
Admitted [SDK/MAF tool-message handling](../../Design/Local_Inference.md#native-tool-message-transport-boundary)
remains runtime code. A template cannot
replace protocol enforcement, authorization or host policy.

The implemented tree is:

```text
Skills/
  EmbeddedSkillCatalogue.cs
  Lock/       manifest.json, skill.md, fixtures.json, entry.ps1
  Shutdown/   manifest.json, skill.md, fixtures.json, entry.ps1
  Restart/    manifest.json, skill.md, fixtures.json, entry.ps1
  session-control.ps1
Prompts/
  EmbeddedPromptCatalogue.cs
  rewrite-for-clarity.prompt.md
Instructions/
  EmbeddedInstructionCatalogue.cs
```

The instruction catalogue shows the same [sensitive data rule](../Kora.Core/Dependencies/sensitive-data.instructions.md)
that Core embeds once as `Kora.Instructions.SensitiveData`. It is read-only and on by
default; the user can turn it off in Customizations like any other item. When it is on,
Ollama, Claude and Copilot add it to the native system message before transport budget
and disclosure checks, not to the user's request or evidence. Unreadable saved choices
keep it on. It guides generation; it does not inspect output, supply secrets or grant
execution rights, so turning it off removes no host approval, privacy or disclosure check.

Keep each skill's instructions, fixtures and scripts together. The shared
helper is embedded once and declared by all three packages. C# catalogue
namespace `Kora.Definitions.Skills` follows its folder; resource IDs do not
follow namespaces or automatically change with source paths.

## Fixed catalogue and identities

[EmbeddedSkillCatalogue](Skills/EmbeddedSkillCatalogue.cs) resolves its own
assembly's explicitly registered resources into Core
[SkillPackageCatalogue](../Kora.Core/Skills/SkillPackageCatalogue.cs). It checks
the `Kora.Skills.*`/`Kora.Scripts.*` resource map against the fixed registration
set, then reads immutable snapshots. This is not arbitrary assembly/directory
discovery or a generic definition loader.

There are **13 distinct immutable embedded resources**: four per package
(manifest, instructions, fixture, entry script) plus one shared helper.
This original skill closure is unchanged. One additional prompt is explicitly
registered as `Kora.Prompts.RewriteForClarity`, with exact source SHA-256
`824ac4c32d5907add04e1b06dfe4ddf59dc94f632850b376fe843683f4a3e295`.
[EmbeddedPromptCatalogue](Prompts/EmbeddedPromptCatalogue.cs) checks its separate
one-resource map and reviewed digest; Core
[BundledPromptSource](../Kora.Core/ArtifactInvocation/BundledPromptSource.cs)
preserves original bytes and literal v2 grammar without inventing an owned-file
revision. No file is extracted or made editable.

| Folder | Skill ID | Declared action | Resource ID prefixes |
|---|---|---|---|
| [Lock](Skills/Lock) | `kora.session.lock` | `session.lock` | `Kora.Skills.Session.Lock.*`, `Kora.Scripts.Session.Lock` |
| [Shutdown](Skills/Shutdown) | `kora.computer.shutdown` | `computer.shutdown` | `Kora.Skills.Session.Shutdown.*`, `Kora.Scripts.Session.Shutdown` |
| [Restart](Skills/Restart) | `kora.computer.restart` | `computer.restart` | `Kora.Skills.Session.Restart.*`, `Kora.Scripts.Session.Restart` |

The `*` suffixes above summarize explicit `.Manifest`, `.Instructions` and
`.Fixtures` IDs, not wildcard embedding. The helper ID is
`Kora.Scripts.Shared.SessionControl`.

Use [Lock's JSON manifest](Skills/Lock/manifest.json) as an **existing fixed
inspection-schema example**, not a universal skill/plugin format. It currently
has schema version `1` and package version `1.0.0`. Its logical entry name
`scripts\session\lock.ps1` maps to source `Skills\Lock\entry.ps1` and explicit
resource ID `Kora.Scripts.Session.Lock`. Logical names, source paths, resource
IDs, skill IDs and action IDs are distinct identities.

Core [SkillPackageManifest](../Kora.Core/Skills/SkillPackageManifest.cs) requires
exact fields/roles, one instruction document and entry point, declared helpers
and matching helper-load order. Every manifest reference must resolve to the
exact name/resource mapping, and the catalogue must reject unlisted resources,
duplicate skill/action IDs and aliases. Nothing is discovered or enabled merely
by adding a file.

## Bytes, bounds and versioning

Use the existing Core validators; do not add a second set of parsing or hashing
rules in a catalogue. Current implementation limits include:

- [SkillResourceSnapshot](../Kora.Core/Skills/SkillResourceSnapshot.cs):
  1-65,536 bytes per resource; strict UTF-8 with optional UTF-8 BOM; reject
  malformed encoding, NUL/UTF-16 and invalid names/IDs. Logical names use bounded
  lowercase ASCII segments and backslashes; aliases/traversal are rejected.
- [SkillPackageCatalogue](../Kora.Core/Skills/SkillPackageCatalogue.cs):
  at most eight packages and 32 unique resources.
- [SkillPackageDigest](../Kora.Core/Skills/SkillPackageDigest.cs):
  at most 16 files and 256 KiB total per digest set; reject empty/aliased sets
  and unknown encoding versions.

Preserve **original bytes**, including BOM, whitespace and line endings.
Review and hashes use the immutable byte snapshot, not decoded/re-encoded or
normalized text. A source-folder/assembly move must preserve explicit logical
IDs, manifest mappings, resource bytes and golden digests unless a separately
reviewed content/version change is intended.

The domain-separated, ordinal-name-sorted, length-framed SHA-256 encodings are:

| Encoding version | Covers |
|---|---|
| `Kora.ScriptSet.v1` | Complete declared entry/helper script set, not just the selected branch or entry point. |
| `Kora.SkillDefinition.v1` | Exact manifest, instructions and declared fixtures. Manifest mappings/load order participate here. |
| `Kora.DeclaredResources.v1` | Entire package closure, including logical names, explicit resource IDs and exact bytes. |

Follow the [canonical digest rules](../../Design/Built_In_Skills.md#deterministic-script-set-hash)
and [definition/grant identity](../../Design/Built_In_Skills.md#definition-identity-and-grant-key).
Content changes need reviewed package version/digest updates; schema changes
need explicit compatibility handling, not silent reinterpretation. A shared
helper change affects all dependent script sets. An instructions/manifest-only
change still changes the definition and requires fresh review, even when scripts
are unchanged. A self-declared checksum or content match is not execution trust.

## Contribute a new definition

1. Choose the kind using [Extending Kora](../../EXTENDING-KORA.md#choose-the-right-extension).
   Check the [roadmap](../../Design/Implementation_Roadmap.md) and distinguish
   passive content delivery from proposed execution/authoring/runtime work.
2. For a bundled skill, keep its manifest, instructions, data-only fixtures and
   complete declared scripts together under `Skills/<Name>`. Assign explicit
   skill/action/schema/package versions and logical names/resource IDs.
   Reuse Core validation; the fixed schema is not a user/profile importer.
3. Add explicit `EmbeddedResource` items with `LogicalName` in the project and
   explicit catalogue registrations. List the full manifest closure and shared
   dependencies; no globs, writable extraction, loose-file overrides or ambient
   path fallback. A deliberate catalogue expansion must update its exact closure
   expectations and tests, including the current 13-resource PE check; do not
   weaken it to accept unspecified extras.
4. For a new prompt, shared instruction or agent category, introduce only actual
   content with a bounded, versioned Core contract, explicit catalogue and real
   consumer. Add its resource/digest/review tests and namespace matching its
   folder. Do not imply that the fixed skill manifest loads arbitrary types.
5. Wire consumption through the host: current passive inspection uses desktop
   Customizations built-in skill selection ([controller](../Kora/CustomizationWindowController.BuiltInSkills.cs)).
   Any new Application orchestration and desktop DI/consumer wiring must retain
   ownership/privacy, original origin, cancellation and content-minimizing
   outcomes. Admitted execution, if separately qualified, uses the same tool
   gateway for applicable command/UI/model routes, never an effect in Markdown.
6. Add independent vectors and negative tests, update availability and
   prerequisite links, and run the existing validation gates. Do not advertise
   execution because content parses, a model selects it or a fixture passes.

## Execution and discovery boundaries

Delivered consumers are native immutable package inspection and
[explicit artifact instruction selection](ArtifactInvocation/EmbeddedArtifactCatalogue.cs)
for the existing local-model request. **Every bundled script action is unavailable**;
PowerShell readiness, package review and model selection do not enable a runner.
Follow [script admission](../../Design/Built_In_Skills.md#script-admission-and-execution).

The bundled prompt instead uses the same complete literal-input preview,
exact Active-conversation retention review and real
[PromptConversationSubmission](../Kora.Application/Definitions/PromptConversationSubmission.cs)
as owned v2 prompts. See [Rewrite for clarity](../../docs/instruction-editor.md#use-bundled-rewrite-for-clarity).
Its content is USER text, not system guidance, model qualification or tool
authority. Unknown model readiness returns the existing truthful unavailable
terminal; no alternate built-in executor or provider fallback is introduced.

Bundled resources are distinct from untrusted
[disk instructions](../Kora.Windows/ArtifactDiscovery/WindowsDiskArtifactDiscovery.cs),
[shared source management](../../Design/Skill_Storage.md) and
[authoring](../../Design/Skill_Authoring.md). They cannot be overwritten by
discovery or confer executable trust. Agent requirements belong in the
[profile guide](../../EXTENDING-KORA.md#agent-profiles), not a second loader/
permission contract here. Definitions confer no tool, approval, settings,
session or egress authority.

## Validation

- [Definitions tests](../../tests/Kora.Definitions.UnitTests/Skills/EmbeddedSkillCatalogueTests.cs)
  prove fixed resources, independent golden package digests, shared-helper
  identity, exact original bytes and unavailable actions.
- [Core skill tests](../../tests/Kora.Core.UnitTests/Skills/SkillPackageTests.cs)
  cover independent canonical vectors, strict schema/encoding, BOM/line endings,
  limits, order, aliases and approval-relevant changes. Expected hashes must not
  be calculated by the same production implementation being tested.
- Resource changes require inspecting the final published
  `Kora.Definitions.dll` with [Test-EmbeddedSkillResources.ps1](../../eng/Test-EmbeddedSkillResources.ps1)
  for **both `win-x64` and `win-x86`**. It reads raw PE resources without loading
  app/interpreter code and compares the exact declared source bytes. Project
  declarations and unit-test assemblies alone are insufficient.
- Follow [development checks](../../CONTRIBUTING.md#development-checks).
  [CI](../../.github/workflows/ci.yml) runs both-RID checks and the unchanged
  **100% portable line/branch coverage gate** across Core, Application, Tools
  and Definitions. No new content kind is grounds to skip those gates.
