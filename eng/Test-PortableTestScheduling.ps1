[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$assertions = 0

function Assert {
    param([bool] $Condition, [string] $Message)
    $script:assertions++
    if (-not $Condition) { throw $Message }
}

[xml] $solution = Get-Content -Raw -LiteralPath (Join-Path $root 'Kora.UnitTests.slnx')
[xml] $mainSolution = Get-Content -Raw -LiteralPath (Join-Path $root 'Kora.slnx')
$projects = @($solution.SelectNodes('/Solution//Project') | ForEach-Object { $_.Path.Replace('\', '/') })
$mainProjects = @($mainSolution.SelectNodes('/Solution//Project') | ForEach-Object { $_.Path.Replace('\', '/') })
$expected = @(
    'tests/Kora.Application.UnitTests/Kora.Application.UnitTests.csproj'
    'tests/Kora.Core.UnitTests/Kora.Core.UnitTests.csproj'
    'tests/Kora.Definitions.UnitTests/Kora.Definitions.UnitTests.csproj'
    'tests/Kora.Tools.UnitTests/Kora.Tools.UnitTests.csproj'
)
$sources = @(
    'src/Kora.Application/Kora.Application.csproj'
    'src/Kora.Core/Kora.Core.csproj'
    'src/Kora.Definitions/Kora.Definitions.csproj'
    'src/Kora.Tools/Kora.Tools.csproj'
)
Assert ($projects.Count -eq ($expected.Count + $sources.Count)) 'The portable solution must contain exactly four unit modules and their four production projects.'
Assert (@($projects | Sort-Object -Unique).Count -eq $projects.Count) 'The portable solution must not duplicate projects.'
foreach ($project in $sources) {
    Assert ($projects -ccontains $project) "Explicit portable dependencies must use the solution's Release configuration: $project."
}
foreach ($project in $expected) {
    Assert ($projects -ccontains $project) "The portable solution is missing $project."
    Assert ($mainProjects -ccontains $project) "The main restore/build must include $project before --no-build testing."
    Assert (Test-Path -LiteralPath (Join-Path $root $project.Replace('/', '\')) -PathType Leaf) "Project does not exist: $project."
}

$configuration = Get-Content -Raw -LiteralPath (Join-Path $root 'global.json') | ConvertFrom-Json
Assert ($configuration.test.runner -ceq 'Microsoft.Testing.Platform') 'Solution test execution requires the MTP runner.'
$workflow = Get-Content -Raw -LiteralPath (Join-Path $root '.github\workflows\ci.yml')
foreach ($jobName in @('version', 'portable-policy', 'portable-tests')) {
    $toolJob = [regex]::Match($workflow, "(?ms)^  ${jobName}:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)")
    Assert $toolJob.Success "The tool-consuming CI job was not found: $jobName."
    $toolSteps = $toolJob.Groups['job'].Value
    Assert ($toolSteps.Contains('global-json-file: global.json', [StringComparison]::Ordinal)) "Build SDK selection must follow global.json in $jobName."
    $runtime = $toolSteps.IndexOf('dotnet-version: 10.0.x', [StringComparison]::Ordinal)
    $restore = $toolSteps.IndexOf('run: dotnet tool restore', [StringComparison]::Ordinal)
    Assert ($runtime -ge 0 -and $restore -gt $runtime) "Provision the pinned tools' .NET 10 runtime before restoring them in $jobName."
}
$portable = [regex]::Match($workflow, '(?ms)^  portable-tests:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)')
Assert $portable.Success 'The portable CI job was not found.'
$job = $portable.Groups['job'].Value
foreach ($command in @(
    'dotnet restore Kora.UnitTests.slnx --locked-mode'
    'dotnet build Kora.UnitTests.slnx --configuration Release --no-restore'
)) {
    Assert ($job.Contains($command, [StringComparison]::Ordinal)) "Missing portable build or architecture prerequisite: $command."
}
Assert (-not $job.Contains('dotnet build Kora.slnx', [StringComparison]::Ordinal)) 'Unit validation must not compile desktop or integration fixtures.'
Assert ([regex]::Matches($job, '(?m)^\s+dotnet test\s*$').Count -eq 1) 'Portable CI must use one multi-project test invocation.'
$step = [regex]::Match($job,
    '(?m)      - name: Test portable projects with coverage\r?\n        run: >\r?\n(?<command>(?:          [^\r\n]*(?:\r?\n|$))+)')
Assert $step.Success 'The portable multi-project coverage command was not found.'
$command = $step.Groups['command'].Value
foreach ($argument in @(
    '--solution Kora.UnitTests.slnx'
    '--configuration Release'
    '--no-build'
    '--timeout 10m'
    '--results-directory .net-test-artifacts/unit'
    '--results-directory-layout per-module'
    '--report-trx'
    '--coverlet'
    '--coverlet-output-format cobertura'
    '--coverlet-file-prefix unit'
)) {
    Assert ($command.Contains($argument, [StringComparison]::Ordinal)) "Missing test argument: $argument."
}
Assert (-not $command.Contains('--project', [StringComparison]::Ordinal)) 'The test command must not select a single project.'
Assert (-not [regex]::IsMatch($command, '--max-parallel-test-modules\s+1(?:\s|$)')) 'Portable modules must not be forced to run sequentially.'
Assert ($job.Contains('-reports:.net-test-artifacts/**/*.coverage.cobertura.*.xml', [StringComparison]::Ordinal)) 'Coverage aggregation must include every module directory.'
Assert ($job.Contains('-MinimumLine 100', [StringComparison]::Ordinal)) 'Preserve the complete line-coverage gate.'
Assert ($job.Contains('-MinimumBranch 100', [StringComparison]::Ordinal)) 'Preserve the complete branch-coverage gate.'
$payload = [regex]::Match($workflow, '(?ms)^  payload:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)')
Assert $payload.Success 'The independent payload producer was not found.'
Assert ($payload.Groups['job'].Value.Contains('needs: version', [StringComparison]::Ordinal)) 'Payload production must not wait for portable tests.'
Assert ($payload.Groups['job'].Value.Contains('dotnet restore Kora.slnx --locked-mode', [StringComparison]::Ordinal)) 'The payload producer must restore its complete graph independently.'
Assert ($payload.Groups['job'].Value.Contains('name: dependency-license-audit-${{ needs.version.outputs.source-revision }}', [StringComparison]::Ordinal)) 'The payload producer must consume this run''s exact-source preflight license evidence.'
Assert ($payload.Groups['job'].Value.Contains("throw 'Dependency license audit does not match the admitted source.'", [StringComparison]::Ordinal)) 'The payload producer must reject wrong-source license evidence before distributing bytes.'
Assert ($workflow.Contains('needs: [admission, version, portable-tests, portable-policy, payload]', [StringComparison]::Ordinal)) 'The required portable check must join tests, policy contracts and payload production.'
$policy = [regex]::Match($workflow, '(?ms)^  portable-policy:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)')
Assert $policy.Success 'The independent portable policy job was not found.'
Assert ($policy.Groups['job'].Value.Contains('needs: version', [StringComparison]::Ordinal)) 'Portable policy fixtures must run alongside, not after, unit tests.'
foreach ($command in @('./eng/Test-BuildVersion.ps1', './eng/Test-GitHubRelease.ps1', './eng/Test-Run.ps1',
    'node --test eng/release-comments.test.cjs', './eng/Test-CodeCoverage.ps1', './eng/Test-Architecture.ps1',
    'dotnet restore src/Kora.Application/Kora.Application.csproj --locked-mode',
    'dotnet restore src/Kora.Definitions/Kora.Definitions.csproj --locked-mode',
    'dotnet restore tests/Kora.Architecture.Tests/Kora.Architecture.Tests.csproj --locked-mode',
    'dotnet build tests/Kora.Architecture.Tests/Kora.Architecture.Tests.csproj --configuration Release --no-restore')) {
    Assert ($policy.Groups['job'].Value.Contains($command, [StringComparison]::Ordinal)) "Missing independent policy contract: $command."
    Assert (-not $job.Contains($command, [StringComparison]::Ordinal)) "Unit execution must not serialize independent policy contracts: $command."
}
$setup = [regex]::Match($workflow, '(?ms)^  installer-validation:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)')
Assert $setup.Success 'The independent managed setup and metadata job was not found.'
Assert ($setup.Groups['job'].Value.Contains('needs: version', [StringComparison]::Ordinal)) 'Managed setup must validate alongside payload production.'
Assert (-not $setup.Groups['job'].Value.Contains('packaging ==', [StringComparison]::Ordinal)) 'Setup and metadata validation must not depend on packaging selection.'
$installer = [regex]::Match($workflow, '(?ms)^  installer:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)')
Assert ($installer.Success -and $installer.Groups['job'].Value.Contains('needs: [version, payload, installer-validation]', [StringComparison]::Ordinal)) 'The installer must require both verified payloads and successful independent setup validation.'
Assert ($workflow.Contains("if: github.event_name == 'workflow_dispatch' && inputs.compare_portable_tests",
    [StringComparison]::Ordinal)) 'Scheduling comparisons must remain opt-in and manual-only.'
Assert ($workflow.Contains("(inputs.compare_portable_tests || inputs.compare_native_evidence) && '-test-comparison' || ''",
    [StringComparison]::Ordinal)) 'Manual comparisons must not cancel the PR validation run.'
$comparisonInput = [regex]::Match($workflow, '(?ms)^      compare_portable_tests:\r?\n(?<input>.*?)(?=^\S|\z)')
Assert $comparisonInput.Success 'The manual comparison input was not found.'
Assert ($comparisonInput.Groups['input'].Value.Contains('default: false', [StringComparison]::Ordinal)) 'Scheduling comparisons must default to disabled.'
$comparisonJob = [regex]::Match($workflow, '(?ms)^  portable-test-comparison:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)')
Assert $comparisonJob.Success 'The comparison job was not found.'
Assert ($comparisonJob.Groups['job'].Value.Contains('dotnet restore Kora.UnitTests.slnx --locked-mode',
    [StringComparison]::Ordinal)) 'The comparison must restore the same portable graph as unit CI.'
Assert ($comparisonJob.Groups['job'].Value.Contains('dotnet build Kora.UnitTests.slnx --configuration Release --no-restore',
    [StringComparison]::Ordinal)) 'The comparison must build all portable dependencies in Release.'
Write-Host "Portable test scheduling: $assertions assertions passed."
