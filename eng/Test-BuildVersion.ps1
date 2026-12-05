[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Test-InstallerVersionContracts.ps1')
$gitExecutable = (Get-Command git -CommandType Application | Select-Object -First 1).Source
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
# Main betas, stable tags and unpublished proof builds follow the configured release line.
$next = [regex]::Match([IO.File]::ReadAllText((Join-Path $root 'GitVersion.yml')), '(?m)^next-version:\s*(\d+\.\d+\.\d+)\s*$').Groups[1].Value
if (-not $next) { throw 'GitVersion.yml must declare next-version as major.minor.patch.' }
$mainBeta = "^$([regex]::Escape($next))-beta\d+$"
$proof = "$next-beta1022"
$fixture = Join-Path ([IO.Path]::GetTempPath()) "KoraVersionTests-$([guid]::NewGuid().ToString('N'))"
$saved = @{}
$assertions = 0
$resolutions = 0
$rejections = 0
$binaryChecks = 0
$buildAttempts = 0
$restores = 0
foreach ($name in @('GITHUB_ACTIONS', 'GITHUB_EVENT_NAME', 'GITHUB_REF', 'GITHUB_REPOSITORY', 'GITHUB_SHA', 'KORA_MAIN_BUILD_PROFILE')) {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name)
    [Environment]::SetEnvironmentVariable($name, $null)
}

function Invoke-FixtureGit {
    param([string[]] $Arguments)
    & $gitExecutable -C $fixture @Arguments | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Fixture git failed: $($Arguments -join ' ')" }
}
function Resolve {
    $script:resolutions++
    & (Join-Path $PSScriptRoot 'Get-BuildVersion.ps1') -RepositoryPath $fixture
}
function Assert {
    param([bool] $Condition, [string] $Message)
    $script:assertions++
    if (-not $Condition) { throw $Message }
}
function Reject {
    param([scriptblock] $Operation, [string] $Diagnostic)
    $failure = $null
    try { & $Operation | Out-Null }
    catch { $failure = $_ }
    Assert ($null -ne $failure) 'Expected versioning to fail closed.'
    Assert ($failure.ToString().Contains($Diagnostic, [StringComparison]::Ordinal)) "Lost diagnostic: $failure"
    $script:rejections++
}
function Assert-BinaryVersion {
    param([string] $Expected)
    $project = Join-Path $fixture 'VersionFixture.csproj'
    $arguments = @('build', $project, '--configuration', 'Release', '--nologo', '--no-restore',
        '--property:KoraResolveBuildVersion=true',
        "--property:KoraVersionRepositoryPath=$fixture$([IO.Path]::DirectorySeparatorChar)")
    $script:buildAttempts++
    $output = & dotnet @arguments 2>&1
    $exitCode = $LASTEXITCODE
    Write-Host ($output -join "`n")
    if ($exitCode -ne 0 -and ($output -join "`n") -match 'NETSDK1004' -and
        -not (Test-Path -LiteralPath (Join-Path $fixture 'obj\project.assets.json'))) {
        & dotnet restore $project --locked-mode --nologo
        if ($LASTEXITCODE -ne 0) { throw 'Version fixture locked restore failed.' }
        $script:restores++
        $script:buildAttempts++
        & dotnet @arguments
        $exitCode = $LASTEXITCODE
    }
    if ($exitCode -ne 0) { throw 'Version fixture build failed.' }
    $binary = Join-Path $fixture 'bin\Release\net11.0\VersionFixture.dll'
    $metadata = [Diagnostics.FileVersionInfo]::GetVersionInfo($binary)
    Assert ($metadata.ProductVersion -ceq $Expected) `
        "Compiled binary metadata did not match $Expected."
    $numericVersion = "$(($Expected -split '-')[0]).0"
    Assert ($metadata.FileVersion -ceq $numericVersion) "Compiled file version did not match $numericVersion."
    Assert ([Reflection.AssemblyName]::GetAssemblyName($binary).Version.ToString() -ceq $numericVersion) `
        "Compiled assembly version did not match $numericVersion."
    $script:binaryChecks++
    Write-Host "Binary metadata passed: product=$Expected file=$numericVersion assembly=$numericVersion."
}

try {
    New-Item -ItemType Directory -Path $fixture | Out-Null
    Copy-Item -LiteralPath (Join-Path $root 'GitVersion.yml'), (Join-Path $root 'dotnet-tools.json'),
        (Join-Path $root 'global.json') -Destination $fixture
    Invoke-FixtureGit -Arguments @('init', '-b', 'main')
    Invoke-FixtureGit -Arguments @('config', 'user.name', 'Version tests')
    Invoke-FixtureGit -Arguments @('config', 'user.email', 'version-tests@example.invalid')
    Invoke-FixtureGit -Arguments @('add', '.')
    Invoke-FixtureGit -Arguments @('commit', '-m', 'Initial version fixture')
    $targets = [Security.SecurityElement]::Escape((Join-Path $root 'Directory.Build.targets'))
    [IO.File]::WriteAllText((Join-Path $fixture 'VersionFixture.csproj'), @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
  </PropertyGroup>
  <Import Project="$targets" />
</Project>
"@)
    $first = Resolve
    Assert ($first.Version -cmatch $mainBeta) "Incorrect initial main version: $($first.Version)"
    Assert (-not $first.Publish) 'Local main must not publish.'
    Assert ($first.ProductVersion -ceq (& (Join-Path $PSScriptRoot 'Get-InstallerProductVersion.ps1') -Version $first.Version)) 'Main MSI version mapping differs.'
    Assert-BinaryVersion $first.Version
    Invoke-FixtureGit -Arguments @('commit', '--allow-empty', '-m', 'Second main commit')
    $second = Resolve
    Assert ($second.Version -cmatch $mainBeta -and $second.Version -ne $first.Version) 'Main beta increment did not advance.'
    Assert ([version]$second.ProductVersion -gt [version]$first.ProductVersion) 'Successive betas must increase the MSI/Burn version.'
    Invoke-FixtureGit -Arguments @('tag', "v$($second.Version)")
    $repeat = Resolve
    Assert ($repeat.Version -eq $second.Version) 'A generated beta release tag changed its own rerun version.'
    Invoke-FixtureGit -Arguments @('commit', '--allow-empty', '-m', 'Third main commit')
    $third = Resolve
    Assert ($third.Version -cmatch $mainBeta -and $third.Version -ne $second.Version) 'Beta release tags broke subsequent GitVersion increments.'
    $env:GITHUB_ACTIONS = 'true'
    $env:GITHUB_EVENT_NAME = 'push'
    $env:GITHUB_REPOSITORY = 'roryprimrose/Kora'
    $env:GITHUB_REF = 'refs/heads/main'
    $env:GITHUB_SHA = & git -C $fixture rev-parse HEAD
    $mainCi = Resolve
    Assert ($mainCi.Version -eq $third.Version -and $mainCi.Prerelease -and $mainCi.Publish) 'Main CI did not publish the same beta version.'
    $env:GITHUB_EVENT_NAME = 'schedule'
    Assert (-not (Resolve).Publish) 'An unconfigured schedule must not publish.'
    $env:KORA_MAIN_BUILD_PROFILE = 'hourly-v1'
    Assert ((Resolve).Publish) 'The admitted hourly main schedule must preserve beta publication.'
    $env:KORA_MAIN_BUILD_PROFILE = 'unknown'
    Reject { Resolve } 'Unknown main build profile.'
    $env:KORA_MAIN_BUILD_PROFILE = $null
    $env:GITHUB_ACTIONS = $null
    # Hosted main checkouts are detached without local branches; PR branches containing the source and a
    # main tip that advanced after dispatch must not change the beta line or its increment.
    Invoke-FixtureGit -Arguments @('tag', "v$next-beta40")
    Invoke-FixtureGit -Arguments @('commit', '--allow-empty', '-m', 'Main after published beta')
    $published = Resolve
    Assert ($published.Version -ceq "$next-beta41") "Main did not continue from the published beta: $($published.Version)"
    $source = & git -C $fixture rev-parse HEAD
    $env:GIT_COMMITTER_DATE = $env:GIT_AUTHOR_DATE = [DateTimeOffset]::UtcNow.AddHours(1).ToString('o')
    try { $advanced = & $gitExecutable -C $fixture commit-tree "$source^{tree}" -p $source -m 'Main advanced after dispatch' }
    finally { $env:GIT_COMMITTER_DATE = $env:GIT_AUTHOR_DATE = $null }
    if ($LASTEXITCODE -ne 0) { throw 'Fixture git failed: commit-tree' }
    Invoke-FixtureGit -Arguments @('update-ref', 'refs/remotes/origin/main', $advanced)
    Invoke-FixtureGit -Arguments @('update-ref', 'refs/remotes/origin/feature/based-on-main', $source)
    Invoke-FixtureGit -Arguments @('checkout', '--detach', $source)
    Invoke-FixtureGit -Arguments @('branch', '-D', 'main')
    $env:GITHUB_ACTIONS = 'true'
    $env:GITHUB_EVENT_NAME = 'workflow_dispatch'
    $env:GITHUB_REF = 'refs/heads/main'
    $env:GITHUB_SHA = $source
    $detached = Resolve
    Assert ($detached.Version -ceq $published.Version -and $detached.Publish) `
        "Detached hosted main resolved $($detached.Version) instead of $($published.Version)."
    $env:GITHUB_ACTIONS = $null
    Invoke-FixtureGit -Arguments @('checkout', '-b', 'main', $source)
    Invoke-FixtureGit -Arguments @('update-ref', '-d', 'refs/remotes/origin/main')
    Invoke-FixtureGit -Arguments @('update-ref', '-d', 'refs/remotes/origin/feature/based-on-main')
    $configuration = Join-Path $fixture 'GitVersion.yml'
    $configured = [IO.File]::ReadAllText($configuration)
    [IO.File]::WriteAllText($configuration, ($configured -creplace '(?m)^(\s+label:) beta\s*$', '$1 alpha'))
    Reject { Resolve } "GitVersion resolved prerelease label 'alpha' instead of the main beta line."
    [IO.File]::WriteAllText($configuration, $configured)
    Invoke-FixtureGit -Arguments @('tag', "v$next")
    $stable = Resolve
    Assert ($stable.Version -eq $next -and -not $stable.Prerelease) 'Stable main tag did not produce a stable version.'
    Assert ([version]$stable.ProductVersion -gt [version]$published.ProductVersion) 'Stable must upgrade every beta for its semantic version.'
    Assert-BinaryVersion $stable.Version
    Invoke-FixtureGit -Arguments @('commit', '--allow-empty', '-m', 'Main after stable release')
    Assert ((Resolve).Version -cmatch '^\d+\.\d+\.\d+-beta\d+$') 'Untagged main after stable release is not beta.'
    Invoke-FixtureGit -Arguments @('remote', 'add', 'origin', $fixture)
    Invoke-FixtureGit -Arguments @('update-ref', 'refs/remotes/origin/main', 'HEAD')
    Invoke-FixtureGit -Arguments @('checkout', '--detach', "v$next")
    $env:GITHUB_ACTIONS = 'true'
    $env:GITHUB_EVENT_NAME = 'push'
    $env:GITHUB_REPOSITORY = 'roryprimrose/Kora'
    $env:GITHUB_REF = "refs/tags/v$next"
    $env:GITHUB_SHA = & git -C $fixture rev-parse HEAD
    $tagged = Resolve
    Assert ($tagged.Version -eq $next -and $tagged.Publish) 'Main tag CI did not publish stable.'
    $env:GITHUB_REF = 'refs/tags/v8.0.0'
    Reject { Resolve } 'The workflow release tag does not identify the checkout revision.'
    Invoke-FixtureGit -Arguments @('tag', 'v0.1.1', 'refs/remotes/origin/main')
    $env:GITHUB_REF = 'refs/tags/v0.1.1'
    Reject { Resolve } 'The workflow release tag does not identify the checkout revision.'
    $env:GITHUB_REF = "refs/tags/v$next"
    Invoke-FixtureGit -Arguments @('tag', 'v7.0.0')
    Reject { Resolve } 'Multiple different stable versions tag the same revision.'
    Invoke-FixtureGit -Arguments @('tag', '-d', 'v7.0.0')
    $env:GITHUB_REPOSITORY = 'fork/Kora'
    Assert (-not (Resolve).Publish) 'Fork acquired publication authority.'
    $env:GITHUB_REPOSITORY = 'roryprimrose/Kora'
    Invoke-FixtureGit -Arguments @('checkout', '-b', 'feature/versioning')
    $env:GITHUB_REF = 'refs/heads/feature/versioning'
    $feature = Resolve
    Assert ($feature.Version -eq $proof -and -not $feature.Publish) 'Feature CI is not the proof version.'
    Assert ([version]$feature.ProductVersion -gt [version]$published.ProductVersion -and
        [version]$feature.ProductVersion -lt [version]$stable.ProductVersion) `
        'Proof builds must install over every published beta of the line and below its stable release.'
    $env:GITHUB_REF = 'refs/heads/main'
    $env:GITHUB_EVENT_NAME = 'pull_request'
    Assert ((Resolve).Version -eq $proof -and -not (Resolve).Publish) 'PR acquired main version/publication.'
    $env:GITHUB_ACTIONS = $null
    Assert ((Resolve).Version -eq $proof) "Local feature is not $proof."
    Assert-BinaryVersion $proof
    $configuration = Join-Path $fixture 'GitVersion.yml'
    $configured = [IO.File]::ReadAllText($configuration)
    foreach ($invalid in @(($configured -creplace '(?m)^next-version:.*\r?\n', ''), ($configured -creplace '(?m)^next-version:.*$', 'next-version: 0.2'))) {
        [IO.File]::WriteAllText($configuration, $invalid)
        Reject { Resolve } 'Unpublished proof builds require GitVersion.yml next-version'
    }
    [IO.File]::WriteAllText($configuration, $configured)
    Invoke-FixtureGit -Arguments @('commit', '--allow-empty', '-m', 'Feature-only stable tag')
    Invoke-FixtureGit -Arguments @('tag', 'v9.0.0')
    $env:GITHUB_SHA = & git -C $fixture rev-parse HEAD
    $env:GITHUB_ACTIONS = 'true'
    $env:GITHUB_EVENT_NAME = 'push'
    $env:GITHUB_REF = 'refs/tags/v9.0.0'
    Reject { Resolve } 'A release tag must point to a revision on origin/main.'
    $env:GITHUB_REF = 'refs/tags/v0.1.0-beta1'
    Reject { Resolve } 'Release tag builds require v<major>.<minor>.<patch>'
    $env:GITHUB_REF = 'refs/heads/feature/versioning'
    $env:GITHUB_SHA = '0' * 40
    Reject { Resolve } 'Checkout revision differs from the workflow source revision.'
    Write-Host "Version tests passed: $assertions assertions, $resolutions resolutions, $rejections expected rejections, $binaryChecks compiled binary metadata checks, $buildAttempts build attempts, $restores locked restores."
    Write-Host 'Covered main beta increments/reruns, detached hosted main, stable tag/source binding, local features, PRs, forks and off-main rejection.'
}
finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
    Remove-Item -LiteralPath $fixture -Recurse -Force
}
