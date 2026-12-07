[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$fixture = Join-Path ([IO.Path]::GetTempPath()) "KoraPayloadTests-$([guid]::NewGuid().ToString('N'))"
$version = '0.1.0'
$source = & git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve payload-test source revision.' }
foreach ($name in @('Kora.Msi.wixproj', 'Package.wxs', 'packages.lock.json')) {
    $relative = Join-Path 'installer\Kora.Msi' $name
    & git -C $root ls-files --error-unmatch -- $relative | Out-Null
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $root $relative) -PathType Leaf)) {
        throw "Required MSI source is not tracked or present: $relative"
    }
}
$staging = Join-Path $root 'artifacts\installer'
$before = @(if (Test-Path -LiteralPath $staging) { Get-ChildItem -LiteralPath $staging -Directory | Select-Object -ExpandProperty Name })
$savedActions = $env:GITHUB_ACTIONS
$env:GITHUB_ACTIONS = $null
$script:compilerCalls = 0
$dotnetExecutable = (Get-Command dotnet -CommandType Application).Source

# Invalid fixtures must be refused before any restore, publish or WiX build.
function dotnet {
    $script:compilerCalls++
    throw 'Invalid payload reached dotnet.'
}
function Write-FixtureManifest {
    & (Join-Path $PSScriptRoot 'Test-InstallerPayload.ps1') -PayloadPath $fixture `
        -Version $version -SourceRevision $source -WriteManifest
}
function Assert-RejectedBeforePackaging {
    param([string] $ExpectedMessage)
    $rejected = $false
    try {
        & (Join-Path $PSScriptRoot 'Build-Installer.ps1') -Version $version `
            -ApplicationPayloadPath $fixture -SkipMsiValidation
    }
    catch {
        if ($_.Exception.Message -notlike $ExpectedMessage) { throw }
        $rejected = $true
    }
    if (-not $rejected -or $script:compilerCalls -ne 0) {
        throw 'Invalid payload was not rejected before compiler invocation.'
    }
    $after = @(if (Test-Path -LiteralPath $staging) { Get-ChildItem -LiteralPath $staging -Directory | Select-Object -ExpandProperty Name })
    if (($before -join '|') -cne ($after -join '|')) { throw 'Invalid payload created installer staging.' }
}

try {
    New-Item -ItemType Directory -Path $fixture | Out-Null
    $assetProject = Join-Path $fixture 'asset-exclusion.proj'
    $buildTargets = [Security.SecurityElement]::Escape((Join-Path $root 'Directory.Build.targets'))
    foreach ($case in @(
        @{ target = 'ResolvePackageAssets'; item = 'NativeCopyLocalItems'; path = 'allowed.dll'; package = 'Allowed.Package'; reject = $false },
        @{ target = 'ResolvePackageAssets'; item = 'NativeCopyLocalItems'; path = 'soft_oal.dll'; package = 'Silk.NET.OpenAL.Soft.Native'; reject = $true },
        @{ target = 'ComputeFilesToPublish'; item = 'ResolvedFileToPublish'; path = 'renamed.dll'; package = 'Silk.NET.OpenAL.Soft.Native'; reject = $true },
        @{ target = 'ComputeFilesToPublish'; item = 'ResolvedFileToPublish'; path = 'nested\SOFT_OAL.DLL'; package = ''; reject = $true },
        @{ target = 'ComputeFilesToPublish'; item = 'ResolvedFileToPublish'; path = 'renamed.dll'; package = 'Silk.NET.OpenAL.Soft.Native'; reject = $true; prior = $true }
    )) {
        $priorTarget = if ($case.ContainsKey('prior')) { '<Target Name="ResolvePackageAssets" />' } else { '' }
        $selection = if ($case.ContainsKey('prior')) { "ResolvePackageAssets;$($case.target)" } else { $case.target }
        [IO.File]::WriteAllText($assetProject, @"
<Project>
  <Import Project="$buildTargets" />
  $priorTarget
  <Target Name="$($case.target)">
    <ItemGroup>
      <$($case.item) Include="$($case.path)">
        <NuGetPackageId>$($case.package)</NuGetPackageId>
      </$($case.item)>
    </ItemGroup>
  </Target>
</Project>
"@)
        $output = & $dotnetExecutable msbuild $assetProject -nologo "-target:$selection" 2>&1
        $exitCode = $LASTEXITCODE
        if ($case.reject) {
            if ($exitCode -eq 0 -or ($output -join "`n") -notlike '*OpenAL native assets are not admitted*') {
                throw "OpenAL asset exclusion did not reject $($case.item): $output"
            }
        }
        elseif ($exitCode -ne 0) {
            throw "An unrelated native asset was rejected: $output"
        }
    }
    foreach ($framework in @('net11.0', 'net11.0-windows10.0.19041.0')) {
        $evaluation = & $dotnetExecutable msbuild $assetProject -nologo `
            "-property:TargetFramework=$framework" -getItem:PackageReference
        if ($LASTEXITCODE -ne 0) { throw 'Cannot evaluate the shared OpenAL asset exclusion.' }
        $references = @(($evaluation | Out-String | ConvertFrom-Json).Items.PackageReference |
            Where-Object Identity -eq 'Silk.NET.OpenAL.Soft.Native')
        if ($framework -eq 'net11.0') {
            if ($references.Count -ne 0) { throw 'The Windows-only exclusion added a native dependency to a portable project.' }
        }
        elseif ($references.Count -ne 1 -or $references[0].ExcludeAssets -ne 'all' -or
            $references[0].PrivateAssets -ne 'all') {
            throw 'A Windows consumer did not receive the shared private OpenAL asset exclusion.'
        }
    }
    Remove-Item -LiteralPath $assetProject
    $binary = Join-Path $fixture 'Kora.dll'
    $hidden = Join-Path $fixture '.hidden-notice'
    [IO.File]::WriteAllText($binary, 'Synthetic application bytes; never compiled or executed.')
    [IO.File]::WriteAllText($hidden, 'Synthetic hidden notice.')
    if ($IsWindows) { (Get-Item -LiteralPath $hidden).Attributes = [IO.FileAttributes]::Hidden }
    Write-FixtureManifest
    & (Join-Path $PSScriptRoot 'Test-InstallerPayload.ps1') -PayloadPath $fixture `
        -Version $version -SourceRevision $source

    $nested = Join-Path $fixture 'runtimes'
    New-Item -ItemType Directory -Path $nested | Out-Null
    foreach ($name in @('soft_oal.dll', 'OpenAL32.dll', 'libopenal.so', 'libopenal.dylib')) {
        $unsupported = Join-Path $nested $name
        [IO.File]::WriteAllText($unsupported, 'Synthetic excluded native bytes; never loaded.')
        Assert-RejectedBeforePackaging '*OpenAL native assets are not admitted*'
        $manifestRejected = $false
        try { Write-FixtureManifest }
        catch {
            if ($_.Exception.Message -notlike '*OpenAL native assets are not admitted*') { throw }
            $manifestRejected = $true
        }
        if (-not $manifestRejected) { throw 'Manifest regeneration admitted excluded OpenAL native assets.' }
        Remove-Item -LiteralPath $unsupported
    }
    Remove-Item -LiteralPath $nested

    [IO.File]::WriteAllText($binary, 'Changed application bytes.')
    Assert-RejectedBeforePackaging '*Application payload digest mismatch*'
    Write-FixtureManifest
    if ($IsWindows) { (Get-Item -LiteralPath $hidden -Force).Attributes = [IO.FileAttributes]::Normal }
    [IO.File]::WriteAllText($hidden, 'Changed hidden notice.')
    if ($IsWindows) { (Get-Item -LiteralPath $hidden).Attributes = [IO.FileAttributes]::Hidden }
    Assert-RejectedBeforePackaging '*Application payload digest mismatch*'
    Write-FixtureManifest
    Remove-Item -LiteralPath $hidden -Force
    Assert-RejectedBeforePackaging '*Application payload file count changed*'
    Write-FixtureManifest
    [IO.File]::WriteAllText((Join-Path $fixture 'unexpected.dll'), 'Unexpected bytes.')
    Assert-RejectedBeforePackaging '*Application payload file count changed*'
    Write-FixtureManifest
    $manifestPath = Join-Path $fixture 'payload-manifest.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $manifest.version = '0.1.0-beta99'
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath
    Assert-RejectedBeforePackaging '*Application payload version or source revision*'
    $manifest.version = $version
    $manifest.sourceRevision = '0' * 40
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath
    Assert-RejectedBeforePackaging '*Application payload version or source revision*'
    Remove-Item -LiteralPath $manifestPath
    Assert-RejectedBeforePackaging '*payload-manifest.json*'
    Write-Host 'Payload contract tests passed: build/publish OpenAL exclusions, nested forbidden native assets, manifest-regeneration refusal, tracked MSI authoring, exact/hidden bytes, changed/removed/added files, version/source mismatch and missing manifest; no compiler invocation or installer staging.'
}
finally {
    $env:GITHUB_ACTIONS = $savedActions
    Remove-Item -LiteralPath $fixture -Recurse -Force
}
