[CmdletBinding()]
param(
    # Optional complete retained TRX evidence checks every recorded case against the current partition.
    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string] $RetainedResultsDirectory,

    [Parameter()]
    [string] $ExpectedCatalogPath,

    [Parameter()]
    [string] $ExpectedSourceRevision
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'WindowsTestEvidence.ps1')
$runner = Join-Path $PSScriptRoot 'Run-WindowsIntegrationTests.ps1'
$root = Split-Path -Parent $PSScriptRoot
$workflow = Get-Content -Raw -LiteralPath (Join-Path $root '.github\workflows\ci.yml')
$assertions = 0
if ([bool] $ExpectedCatalogPath -ne [bool] $ExpectedSourceRevision -or ($ExpectedCatalogPath -and -not $RetainedResultsDirectory)) {
    throw 'Source catalog validation requires retained reports, a catalog and its expected revision.'
}

function Assert {
    param([bool] $Condition, [string] $Message)
    $script:assertions++
    if (-not $Condition) { throw $Message }
}

function Get-MatchingShard {
    param([string] $QualifiedName, [object[]] $Definitions = $all)

    $Definitions | Where-Object {
        $matchesFilter = $false
        foreach ($alternative in ($_.Filter -split '\|')) {
            $matchesAll = $true
            foreach ($predicate in ($alternative -split '&')) {
                if ($predicate -cmatch '^FullyQualifiedName(!?)~(.+)$') {
                    $contains = $QualifiedName.Contains($Matches[2], [StringComparison]::Ordinal)
                    $matchesAll = $matchesAll -and $(if ($Matches[1] -ceq '!') { -not $contains } else { $contains })
                }
                else { throw "Unsupported scheduling predicate: $predicate." }
            }
            $matchesFilter = $matchesFilter -or $matchesAll
        }
        $matchesFilter
    }
}

function Assert-CatalogCoverage {
    param($Catalog, [string] $Revision, [int] $ReportCount, [int] $CaseCount, [hashtable] $Methods, [hashtable] $Tests)

    Assert ($Catalog.Version -in @(1, 2) -and $Revision -cmatch '^[0-9a-f]{40}$' -and
        $Catalog.SourceRevision -ceq $Revision) 'Expected catalog must belong to the admitted source.'
    Assert ($ReportCount -eq 12 -and $Catalog.Total -gt 0 -and $Catalog.Total -eq $CaseCount) 'Every discovered source case must have exactly one classified result in twelve reports.'
    Assert ($Catalog.Methods.Count -eq $Methods.Count) 'Actual and discovered method identities must match.'
    Assert ($Catalog.Tests.Count -eq $Tests.Count) 'Actual and discovered theory case identities must match.'
    foreach ($method in $Catalog.Methods) {
        Assert ($Methods.ContainsKey($method.Name) -and $Methods[$method.Name] -eq $method.Cases) "Missing or duplicate theory rows for $($method.Name)."
    }
    foreach ($test in $Catalog.Tests) {
        Assert ($Tests.ContainsKey($test.Name) -and $Tests[$test.Name] -eq $test.Cases) "Missing or duplicate discovered case: $($test.Name)."
    }
}

$expected = @('storage-heavy', 'storage-other', 'ui-definitions', 'native-ux', 'ui-platform')
$all = @(& $runner -ListShards)
$nativePrefixes = @(
    'Kora.Windows.IntegrationTests.NativeUx.'
    'Kora.Windows.IntegrationTests.Presentation.DispatcherEvidenceResponsivenessTests.'
    'Kora.Windows.IntegrationTests.NativeReaderTextScaleTests.'
    'Kora.Windows.IntegrationTests.SpeechCaptionDisplayTests.'
)
$durations = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'windows-test-durations.json') | ConvertFrom-Json
Assert ($durations.Version -eq 1 -and $durations.SourceRun -gt 0 -and $durations.SourceRevision -cmatch '^[0-9a-f]{40}$' -and
    $durations.DefaultCaseSeconds -gt 0) 'Measured durations must identify their complete source run.'
$measuredClasses = @($durations.Classes.PSObject.Properties)
$measuredMethods = @($durations.Methods.PSObject.Properties)
Assert ($measuredClasses.Count -gt 0 -and @($measuredClasses | Where-Object { $_.Value -lt 0 }).Count -eq 0) 'Measured class durations must be complete and nonnegative.'
foreach ($method in $measuredMethods) {
    $class = $method.Name.Substring(0, $method.Name.LastIndexOf('.'))
    Assert ($durations.Classes.$class -gt $WindowsSplitClassSeconds) 'Only measured oversized classes may be packed as whole methods.'
}

# A synthetic catalog of every measured class or split method, plus future and near-match identities.
$fixtureRoot = Join-Path $root ".scratch\windows-scheduling-tests\$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $fixtureRoot -Force | Out-Null
$splitClasses = @($measuredMethods | ForEach-Object { $_.Name.Substring(0, $_.Name.LastIndexOf('.')) } | Sort-Object -Unique)
$futureClasses = @(
    'FuturePlatformTests', 'Storage.FutureStorageTests', 'ArtifactDiscovery.FutureDefinitionTests', 'NativeUx.FutureNativeUxTests'
    'SessionsConversationTestsExtra', 'ArtifactDiscovery.OwnedDefinitionEditorWindowTestsExtra'
    'ArtifactDiscovery.CustomizationWindowTestsExtra', 'ArtifactDiscovery.PromptParameterWindowTestsExtra'
    'EvidenceLiteralFindTestsExtra', 'BoundedSurfaceAccessibilityTestsExtra', 'Presentation.DispatcherEvidenceResponsivenessTestsExtra'
    'NativeReaderTextScaleTestsExtra', 'SpeechCaptionDisplayTestsExtra'
) + @(1..20 | ForEach-Object { 'FutureSpread{0:00}Tests' -f $_ })
$syntheticTests = @(
    foreach ($class in $measuredClasses.Name) {
        if ($class -cnotin $splitClasses) { [pscustomobject]@{ Class = $class; Method = 'Test'; Cases = 1 } }
    }
    foreach ($method in $measuredMethods.Name) {
        [pscustomobject]@{ Class = $method.Substring(0, $method.LastIndexOf('.')); Method = $method.Substring($method.LastIndexOf('.') + 1); Cases = 1 }
    }
    foreach ($class in $futureClasses) {
        [pscustomobject]@{ Class = "Kora.Windows.IntegrationTests.$class"; Method = 'Test'; Cases = $(if ($class.StartsWith('FutureSpread', [StringComparison]::Ordinal)) { 40 } else { 1 }) }
    }
    # Future methods in a split class; the shorter name is a substring of the longer one.
    [pscustomobject]@{ Class = 'Kora.Windows.IntegrationTests.SessionsConversationTests'; Method = 'FuturePrefix'; Cases = 3 }
    [pscustomobject]@{ Class = 'Kora.Windows.IntegrationTests.SessionsConversationTests'; Method = 'FuturePrefixLonger'; Cases = 2 }
)
$syntheticList = @(foreach ($test in $syntheticTests) {
        foreach ($row in 1..$test.Cases) {
            $name = "$($test.Class).$($test.Method)"
            [pscustomobject]@{ Class = $test.Class; Method = $test.Method; DisplayName = $(if ($test.Cases -gt 1) { "$name(row: $row)" } else { $name }); Explicit = $false }
        }
    })
$syntheticListPath = Join-Path $fixtureRoot 'list.json'
ConvertTo-Json -InputObject $syntheticList -Depth 3 -Compress | Set-Content -LiteralPath $syntheticListPath
$syntheticCatalog = [pscustomobject]@{
    Version = 2; SourceRevision = ''; Total = $syntheticList.Count
    Methods = @($syntheticTests | ForEach-Object { [pscustomobject]@{ Name = "$($_.Class).$($_.Method)"; Cases = $_.Cases } })
    Tests = @($syntheticList | ForEach-Object { [pscustomobject]@{ Name = $_.DisplayName; Cases = 1; Explicit = $false } })
}
$syntheticCatalogPath = Join-Path $fixtureRoot 'catalog.json'
$syntheticCatalog | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $syntheticCatalogPath
$partitions = @(& $runner -ListPartitions -CatalogPath $syntheticCatalogPath)
$expectedPartitions = @('storage-heavy', 'storage-other', 'ui-definitions', 'ui-definition-dialogs', 'ui-conversations', 'ui-conversation-core', 'ui-conversation-actions', 'native-ux', 'ui-platform', 'ui-editors', 'ui-workflows', 'ui-presentation')
Assert (($partitions.Name -join ',') -ceq ($expectedPartitions -join ',')) 'Execute exactly twelve disjoint partitions.'
Assert ($all.Count -eq 5) 'Default scheduling must retain all five shards.'
Assert (($all.Name -join ',') -ceq ($expected -join ',')) 'Shard identities or order changed.'
foreach ($name in $expected) {
    $selected = @(& $runner -Shard $name -ListShards)
    Assert ($selected.Count -eq 1) "Selector must return exactly one shard: $name."
    Assert ($selected[0].Name -ceq $name) "Selector returned a different shard: $name."
    Assert ($selected[0].Filter -ceq ($all | Where-Object Name -EQ $name).Filter) 'Selection changed a filter.'
    $selectedPartitions = @(& $runner -Shard $name -ListPartitions -CatalogPath $syntheticCatalogPath)
    $expectedCount = switch ($name) { 'storage-heavy' { 3 }; 'storage-other' { 3 }; 'ui-definitions' { 2 }; 'ui-platform' { 3 }; default { 1 } }
    Assert ($selectedPartitions.Count -eq $expectedCount) "Wrong execution-partition count for $name."
    Assert (@($selectedPartitions | Where-Object HostedShard -CNE $name).Count -eq 0) 'A hosted selector must execute exactly its assigned partitions.'
}
$hostedOwners = @{
    'storage-heavy' = 'storage-heavy'; 'ui-conversations' = 'storage-heavy'
    'ui-conversation-core' = 'storage-heavy'
    'storage-other' = 'storage-other'; 'ui-conversation-actions' = 'storage-other'; 'ui-definition-dialogs' = 'storage-other'
    'ui-definitions' = 'ui-definitions'; 'ui-editors' = 'ui-definitions'
    'native-ux' = 'native-ux'; 'ui-platform' = 'ui-platform'
    'ui-workflows' = 'ui-platform'; 'ui-presentation' = 'ui-platform'
}
foreach ($partition in $partitions) {
    Assert ($partition.HostedShard -ceq $hostedOwners[$partition.Name]) 'Distribute measured UI work across four synchronous hosted runners, not one runner.'
    Assert (($partition.HostedShard -ceq 'native-ux') -eq ($partition.Name -ceq 'native-ux')) 'Only native-UX work may run in the fixed native-UX job.'
}
$selectedAcrossHosts = @($expected | ForEach-Object { & $runner -Shard $_ -ListPartitions -CatalogPath $syntheticCatalogPath })
Assert ((($selectedAcrossHosts.Name | Sort-Object) -join ',') -ceq (($expectedPartitions | Sort-Object) -join ',')) 'All five hosted selectors together must execute every partition exactly once.'
$rejected = $false
try { & $runner -Shard 'unknown' -ListShards | Out-Null }
catch [System.Management.Automation.ParameterBindingException] { $rejected = $true }
Assert $rejected 'Unknown shards must fail, not run a default or empty success.'
$rejected = $false
try { & $runner -ListShards -ListPartitions | Out-Null }
catch { $rejected = $true }
Assert $rejected 'Ambiguous discovery must fail explicitly.'

$classes = [ordered]@{
    'Storage.WindowsSqliteSessionAttachmentTests' = 'storage-heavy'
    'Storage.WindowsSqliteConversationTests' = 'storage-heavy'
    'Storage.WindowsSqliteSessionQueueTests' = 'storage-heavy'
    'Storage.WindowsSqliteMemoryTests' = 'storage-heavy'
    'Storage.WindowsSqliteExactGrantFilterTests' = 'storage-heavy'
    'Storage.WindowsSqliteEvidenceQueryTests' = 'storage-other'
    'Storage.FutureStorageTests' = 'storage-other'
    'ArtifactDiscovery.OwnedDefinitionEditorWindowTests' = 'ui-platform'
    'ArtifactDiscovery.OwnedDefinitionEditorWindowTestsExtra' = 'ui-definitions'
    'ArtifactDiscovery.CustomizationWindowTests' = 'ui-definitions'
    'ArtifactDiscovery.PromptParameterWindowTests' = 'ui-definitions'
    'ArtifactDiscovery.CustomizationWindowTestsExtra' = 'ui-definitions'
    'ArtifactDiscovery.PromptParameterWindowTestsExtra' = 'ui-definitions'
    'ArtifactDiscovery.FutureDefinitionTests' = 'ui-definitions'
    'EvidenceLiteralFindTests' = 'ui-platform'
    'BoundedSurfaceAccessibilityTests' = 'ui-definitions'
    'NativeUx.NativeUxFixtureContractTests' = 'native-ux'
    'NativeUx.NativeFixturePhaseTimingTests' = 'native-ux'
    'NativeUx.FutureNativeUxTests' = 'native-ux'
    'Presentation.DispatcherEvidenceResponsivenessTests' = 'native-ux'
    'NativeReaderTextScaleTests' = 'native-ux'
    'SpeechCaptionDisplayTests' = 'native-ux'
    'EvidenceAdvancedFilterTests' = 'ui-platform'
    'EvidenceLiteralFindTestsExtra' = 'ui-platform'
    'BoundedSurfaceAccessibilityTestsExtra' = 'ui-platform'
    'Presentation.DispatcherEvidenceResponsivenessTestsExtra' = 'ui-platform'
    'NativeReaderTextScaleTestsExtra' = 'ui-platform'
    'SpeechCaptionDisplayTestsExtra' = 'ui-platform'
    'SessionsConversationTests' = 'ui-definitions'
    'SessionsConversationTestsExtra' = 'ui-platform'
    'SettingsSectionNavigationTests' = 'ui-definitions'
    'SettingsResetMenuTests' = 'ui-definitions'
    'SettingsSpecialistNavigationTests' = 'ui-definitions'
    'SettingsSectionNavigationTestsExtra' = 'ui-platform'
    'SettingsResetMenuTestsExtra' = 'ui-platform'
    'SettingsSpecialistNavigationTestsExtra' = 'ui-platform'
    'SessionRoutingTests' = 'ui-definitions'
    'PendingQuestionNavigationTests' = 'ui-definitions'
    'SessionRoutingTestsExtra' = 'ui-platform'
    'PendingQuestionNavigationTestsExtra' = 'ui-platform'
    'NativeQuestionTests' = 'ui-platform'
    'FuturePlatformTests' = 'ui-platform'
}
foreach ($class in $classes.Keys) {
    $qualified = "Kora.Windows.IntegrationTests.$class.Test"
    $matching = @(Get-MatchingShard $qualified)
    Assert ($matching.Count -eq 1) "Partition must cover $class exactly once."
    Assert ($matching[0].Name -ceq $classes[$class]) "Partition placed $class in the wrong shard."
}

# Execution partitions are packed from the catalog; assert their properties rather than fixed class owners.
foreach ($method in $syntheticCatalog.Methods) {
    $execution = @(Get-MatchingShard $method.Name -Definitions $partitions)
    Assert ($execution.Count -eq 1) "Execution must cover $($method.Name) exactly once."
    $native = @($nativePrefixes | Where-Object { $method.Name.StartsWith($_, [StringComparison]::Ordinal) }).Count -gt 0
    Assert (($execution[0].Name -ceq 'native-ux') -eq $native) 'Only native-UX identities may run in the fixed native-UX partition.'
}
Assert ((($partitions | Where-Object Name -CEQ 'native-ux').Filter) -ceq (($nativePrefixes | ForEach-Object { "FullyQualifiedName~$_" }) -join '|')) 'Packing must not change the fixed native-UX filter.'
Assert ((($partitions | Measure-Object Cases -Sum).Sum) -eq $syntheticCatalog.Total) 'Every discovered case must be assigned exactly once.'
$prefixOwners = @('FuturePrefix', 'FuturePrefixLonger') | ForEach-Object {
    @(Get-MatchingShard "Kora.Windows.IntegrationTests.SessionsConversationTests.$_" -Definitions $partitions)[0].Name
}
Assert ($prefixOwners[0] -ceq $prefixOwners[1]) 'Method units whose names overlap must share one process so a substring filter cannot run either twice.'
$spread = @(1..20 | ForEach-Object {
        @(Get-MatchingShard ('Kora.Windows.IntegrationTests.FutureSpread{0:00}Tests.Test' -f $_) -Definitions $partitions)[0].Name
    } | Sort-Object -Unique)
Assert ($spread.Count -ge 5) 'Unmeasured classes must be spread by estimated load, not collected in one catch-all partition.'
$packed = @($partitions | Where-Object Name -CNE 'native-ux')
$heaviest = ($packed | Measure-Object EstimatedSeconds -Maximum).Maximum
$mean = ($packed | Measure-Object EstimatedSeconds -Average).Average
Assert ($heaviest -le 1.1 * $mean) 'Measured work must be balanced across the eleven packed partitions.'
# Run 45801316727 recorded 1,248 seconds of serial work in the former catch-all ui-platform partition.
Assert ($heaviest -lt 0.6 * 1248) 'Packing must shorten the measured critical path, not move it.'
$repeat = @(& $runner -ListPartitions -CatalogPath $syntheticCatalogPath)
Assert ((($repeat | ForEach-Object Filter) -join "`n") -ceq (($partitions | ForEach-Object Filter) -join "`n")) 'Every job must derive the same assignment from the same catalog.'
$guarded = $false
$savedLimit = $WindowsMaximumFilterLength
try {
    $WindowsMaximumFilterLength = 100
    Get-WindowsExecutionPartitions $syntheticCatalog $durations $expectedPartitions 'native-ux' $nativePrefixes | Out-Null
}
catch { $guarded = $true }
finally { $WindowsMaximumFilterLength = $savedLimit }
Assert $guarded 'An oversized generated filter must fail before any process starts.'
$sparse = [pscustomobject]@{ Methods = @([pscustomobject]@{ Name = 'Kora.Windows.IntegrationTests.FuturePlatformTests.Test'; Cases = 1 }) }
$failed = $false
try { Get-WindowsExecutionPartitions $sparse $durations $expectedPartitions 'native-ux' $nativePrefixes | Out-Null } catch { $failed = $true }
Assert $failed 'An empty execution partition must fail instead of reporting empty success.'
$overlap = @($partitions | ForEach-Object { $_.PSObject.Copy() })
$overlap[0].Filter += '|' + $overlap[1].Filter
$failed = $false
try { Assert-WindowsPartitionCoverage $syntheticCatalog $overlap } catch { $failed = $true }
Assert $failed 'Overlapping execution filters must fail coverage validation.'
Assert ($workflow.Contains('shard: [storage-heavy, storage-other, ui-definitions, native-ux, ui-platform]',
    [StringComparison]::Ordinal)) 'CI matrix must include every maintained shard.'
Assert ($workflow.Contains('fail-fast: false', [StringComparison]::Ordinal)) 'One failure must not cancel other evidence.'
Assert ($workflow.Contains('-Partition ''${{ matrix.partition }}''', [StringComparison]::Ordinal)) 'CI must execute its exact independent partition.'
Assert ($workflow.Contains("partition: [$($expectedPartitions -join ', ')]", [StringComparison]::Ordinal)) 'CI must run every discovered process partition on its own hosted job.'
Assert ($workflow.Contains('name: windows-execution-results-${{ matrix.partition }}',
    [StringComparison]::Ordinal)) 'Matrix artifacts must have distinct names.'
Assert ($workflow.Contains('needs: [admission, version, windows-integration-shards]',
    [StringComparison]::Ordinal)) 'The required aggregate must depend on the complete matrix.'
Assert ($workflow.Contains("if: always() && github.event_name != 'pull_request' && needs.admission.outputs.candidate == 'false' && needs.version.outputs.already-published != 'true' && (needs.admission.result != 'success' || needs.admission.outputs.full != 'false')",
    [StringComparison]::Ordinal)) 'Post-merge integration must fail closed on dependencies, but never execute for PRs or candidates.'
Assert ($workflow.Contains('name: Windows integration tests', [StringComparison]::Ordinal)) 'Preserve the required check identity.'
$shardJob = [regex]::Match($workflow, '(?ms)^  windows-test-partitions:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)')
Assert $shardJob.Success 'The consumed Windows matrix job was not found.'
$job = $shardJob.Groups['job'].Value
foreach ($jobName in @('windows-test-build', 'windows-test-partitions')) {
    $sourceJob = [regex]::Match($workflow, "(?ms)^  ${jobName}:\r?\n(?<job>.*?)(?=^  [a-z][a-z-]*:|\z)")
    Assert ($sourceJob.Success -and $sourceJob.Groups['job'].Value.Contains(
        "if: github.event_name != 'pull_request' && needs.version.outputs.candidate == 'false' &&",
        [StringComparison]::Ordinal)) "Only explicitly non-candidate post-merge runs may execute $jobName."
}
Assert ($job.Contains('name: windows-execution-results-${{ matrix.partition }}',
    [StringComparison]::Ordinal)) 'Phase evidence must belong to the current independent execution artifact.'
foreach ($path in @(
    '.net-test-artifacts/windows/**/*.trx'
    '.net-test-artifacts/windows/**/console.log'
    '.net-test-artifacts/windows/**/native-fixture-phases.json.txt'
    '.net-test-artifacts/windows/**/*.diag'
)) {
    Assert ($job.Contains($path, [StringComparison]::Ordinal)) "Execution artifacts must retain $path."
}
Assert ($job.Contains('if: always()', [StringComparison]::Ordinal)) 'Failed execution must still upload observed phase and started-test evidence.'
$deadline = [regex]::Match($job, '(?m)^    timeout-minutes: (?<minutes>\d+)\s*$')
Assert ($deadline.Success -and $deadline.Groups['minutes'].Value -ceq '30') 'Preserve the exact whole-job 30-minute deadline.'
Assert ($job.Contains('ref: ${{ needs.version.outputs.source-revision }}', [StringComparison]::Ordinal)) 'Candidate jobs must consume the admitted source, including its scheduling script.'
Assert ($job.Contains('run: .\eng\Run-WindowsIntegrationTests.ps1 -Partition ''${{ matrix.partition }}''',
    [StringComparison]::Ordinal)) 'The workflow must consume candidate-owned partition assignments.'
Assert ($job.Contains('KORA_TEST_NATIVE_EVIDENCE_MODE: buffered',
    [StringComparison]::Ordinal) -and -not $workflow.Contains('KORA_TEST_NATIVE_EVIDENCE_MODE: synchronous', [StringComparison]::Ordinal)) 'Every CI partition must select the measured buffered fixture evidence profile.'
$nativeFilter = @(
    'Kora.Windows.IntegrationTests.NativeUx.'
    'Kora.Windows.IntegrationTests.Presentation.DispatcherEvidenceResponsivenessTests.'
    'Kora.Windows.IntegrationTests.NativeReaderTextScaleTests.'
    'Kora.Windows.IntegrationTests.SpeechCaptionDisplayTests.'
) | ForEach-Object { "FullyQualifiedName~$_" }
Assert (($all | Where-Object Name -EQ 'native-ux').Filter -ceq ($nativeFilter -join '|')) 'Rebalancing must not change the legacy native-UX shard filter.'
$collection = Get-Content -Raw -LiteralPath (Join-Path $root 'tests\Kora.Windows.IntegrationTests\HeadlessUiTestGroup.cs')
Assert ($collection.Contains('[CollectionDefinition(nameof(HeadlessUiTestGroup), DisableParallelization = true)]',
    [StringComparison]::Ordinal)) 'Headless UI tests must remain serial within each process.'
$tracingCollection = Get-Content -Raw -LiteralPath (Join-Path $root 'tests\Kora.Windows.IntegrationTests\HostTracingTestGroup.cs')
Assert ($tracingCollection.Contains('[CollectionDefinition("Host tracing", DisableParallelization = true)]',
    [StringComparison]::Ordinal)) 'Process-wide tracing listeners must remain isolated within each process.'
$redistributedClasses = @('ForegroundPttUiContractTests', 'PreparedLocalSearchWindowTests', 'LocalFileTextMeasurementWindowTests', 'AdaptiveSessionNameSearchTests')
foreach ($class in $redistributedClasses) {
    $source = Get-Content -Raw -LiteralPath (Join-Path $root "tests\Kora.Windows.IntegrationTests\$class.cs")
    Assert ($source.Contains('[Collection(nameof(HeadlessUiTestGroup))]', [StringComparison]::Ordinal)) 'Whole-class redistribution must preserve the serial dispatcher collection.'
}

# Exact-source successful twelve-job runs; serial durations estimate redistribution, not new-head timing.
foreach ($measurement in @(
    @{ Run = 41687015183; Source = '0cd532a0fb6c74345d8820c1e5a27549bff385b0'; Total = 8012
       BeforeCases = @(507, 951, 535, 170, 599, 190, 400, 116, 3580, 451, 266, 247)
       AfterCases = @(507, 951, 535, 170, 678, 190, 321, 116, 3515, 451, 289, 289)
       Actions = 972.469; Families = 251.503; Conversations = 373.678
       Platform = 1059.792; Foreground = 262.460; PresentationMoves = 135.054
       Workflows = 378.759; Presentation = 291.352; Editor = 659.814 }
    @{ Run = 41695737766; Source = '844a3ec2fb65620a617b610f782f3e9c64bc893c'; Total = 8030
       BeforeCases = @(507, 951, 535, 170, 610, 190, 407, 116, 3580, 451, 266, 247)
       AfterCases = @(507, 951, 535, 170, 689, 190, 328, 116, 3515, 451, 289, 289)
       Actions = 676.384; Families = 168.831; Conversations = 268.124
       Platform = 940.896; Foreground = 196.208; PresentationMoves = 124.820
       Workflows = 370.133; Presentation = 343.534; Editor = 359.183 }
)) {
    $before = [Math]::Max($measurement.Actions, $measurement.Platform)
    $after = (@(
        ($measurement.Actions - $measurement.Families)
        ($measurement.Conversations + $measurement.Families)
        ($measurement.Platform - $measurement.Foreground - $measurement.PresentationMoves)
        ($measurement.Workflows + $measurement.Foreground)
        ($measurement.Presentation + $measurement.PresentationMoves)
        $measurement.Editor
    ) | Measure-Object -Maximum).Maximum
    Assert ($after -lt 0.75 * $before) "Run $($measurement.Run) must project a shorter serial critical path, not merely transfer its bottleneck."
    # 79 Owned/Named rows and four complete classes (23 + 6 + 16 + 20 rows).
    $afterCases = @($measurement.BeforeCases)
    $afterCases[4] += 79
    $afterCases[6] -= 79
    $afterCases[8] -= 65
    $afterCases[10] += 23
    $afterCases[11] += 42
    Assert (($measurement.BeforeCases | Measure-Object -Sum).Sum -eq $measurement.Total) 'Pin the complete source-specific inventory.'
    Assert (($afterCases | Measure-Object -Sum).Sum -eq $measurement.Total) 'Redistribution must preserve all source-specific catalog counts.'
    Assert (($afterCases -join ',') -ceq ($measurement.AfterCases -join ',')) 'Pin every redistributed source-specific partition count, not only the total.'
    Write-Host ("Run {0} source {1}: projected maximum serial work {2:N3}s -> {3:N3}s; new-head hosted timing remains unverified." -f $measurement.Run, $measurement.Source, $before, $after)
}

# Run 40468340968: whole test-step wall times, not sums of concurrently executed test durations.
# Conservatively charge every shard the largest observed setup (including storage-only checks)
# and post-test cost. This is a fixed scheduling regression, not a hosted speed guarantee.
$testSeconds = [ordered]@{
    'storage-heavy' = 311.0
    'storage-other' = 252.0
    'ui-definitions' = 477.0
    'native-ux' = 463.0
    'ui-platform' = 1536.0
}
$setupSeconds = 460.0
$postTestSeconds = 6.0
$conversationSeconds = 544.348
$deadlineSeconds = [int] $deadline.Groups['minutes'].Value * 60
Assert (($testSeconds['ui-platform'] + 264 + 6) -gt $deadlineSeconds) 'The fixture must reproduce the observed whole-job exhaustion despite passing tests.'
$destination = @(Get-MatchingShard 'Kora.Windows.IntegrationTests.SessionsConversationTests.Test')
Assert ($destination.Count -eq 1 -and $destination[0].Name -ceq 'ui-definitions') 'The measured conversation class must move intact to the synchronous definitions shard.'
$testSeconds['ui-platform'] -= $conversationSeconds
$testSeconds[$destination[0].Name] += $conversationSeconds
foreach ($name in $expected) {
    $wholeJobSeconds = $setupSeconds + $testSeconds[$name] + $postTestSeconds
    Assert ($wholeJobSeconds -lt $deadlineSeconds) "Measured $name workload plus complete conservative overhead exceeds the unchanged deadline: $wholeJobSeconds seconds."
}
Assert (($testSeconds.Values | Measure-Object -Maximum).Maximum -lt 1536) 'Rebalancing must reduce the measured critical path, not just move the deadline failure.'

# Run 40781657098: all 6,284 cases passed, but definitions' complete job was cancelled
# at 1,804s. Keep each shard's measured setup, storage-only checks and teardown cost.
# These are retained-run predictions, not execution or timing guarantees for a new head.
$measuredJobs = [ordered]@{
    'storage-heavy' = @{ Cases = 475; Setup = 231.0; Test = 201.0; Post = 5.0 }
    'storage-other' = @{ Cases = 897; Setup = 582.0; Test = 156.0; Post = 6.0 }
    'ui-definitions' = @{ Cases = 1450; Setup = 264.0; Test = 1534.0; Post = 6.0 }
    'native-ux' = @{ Cases = 98; Setup = 241.0; Test = 344.0; Post = 6.0 }
    'ui-platform' = @{ Cases = 3364; Setup = 233.0; Test = 1190.0; Post = 5.0 }
}
$findCases = 115
$findSeconds = 132.769
$originalJobSeconds = @{}
$predictedJobSeconds = @{}
$predictedCases = @{}
foreach ($name in $expected) {
    $measurement = $measuredJobs[$name]
    $originalJobSeconds[$name] = $measurement.Setup + $measurement.Test + $measurement.Post
    $predictedJobSeconds[$name] = $originalJobSeconds[$name]
    $predictedCases[$name] = $measurement.Cases
}
Assert ($originalJobSeconds['ui-definitions'] -eq 1804 -and $originalJobSeconds['ui-definitions'] -gt $deadlineSeconds) 'The exact-run fixture must reproduce the cancelled whole job, not just its successful test step.'
Assert ($originalJobSeconds['ui-platform'] -eq 1428) 'The destination budget must include its complete measured job.'
$findDestination = @(Get-MatchingShard 'Kora.Windows.IntegrationTests.EvidenceLiteralFindTests.Test')
Assert ($findDestination.Count -eq 1 -and $findDestination[0].Name -ceq 'ui-platform') 'Move the complete measured Find class to the synchronous platform shard.'
$predictedJobSeconds['ui-definitions'] -= $findSeconds
$predictedJobSeconds[$findDestination[0].Name] += $findSeconds
$predictedCases['ui-definitions'] -= $findCases
$predictedCases[$findDestination[0].Name] += $findCases
foreach ($name in $expected) {
    Assert ($predictedJobSeconds[$name] -lt $deadlineSeconds) "Run 40781657098 predicted $name whole job exceeds the unchanged deadline: $($predictedJobSeconds[$name]) seconds."
}
Assert (($predictedJobSeconds.Values | Measure-Object -Maximum).Maximum -lt
    ($originalJobSeconds.Values | Measure-Object -Maximum).Maximum) 'Reduce the exact-run critical path without moving its timeout to another shard.'
Assert (($predictedCases.Values | Measure-Object -Sum).Sum -eq 6284) 'The measured rebalance must preserve every recorded case.'
Assert ($predictedCases['ui-definitions'] -eq 1335 -and $predictedCases['ui-platform'] -eq 3479) 'Move all 115 Find cases exactly once.'

# Run 40815883491 cancelled platform at the whole-job cap with 2,516 passed cases
# and no failed assertions; definitions completed in 885s. This partial-run fixture
# checks measured work redistribution, not completion or hosted timing guarantees.
$settingsClasses = [ordered]@{
    'SettingsSectionNavigationTests' = @{ Cases = 14; Seconds = 175.465 }
    'SettingsResetMenuTests' = @{ Cases = 49; Seconds = 118.958 }
    'SettingsSpecialistNavigationTests' = @{ Cases = 7; Seconds = 90.980 }
}
$observedPlatformSeconds = 1818.0
$observedDefinitionsSeconds = 885.0
$settingsSeconds = 0.0
$settingsCases = 0
Assert ($observedPlatformSeconds -gt $deadlineSeconds) 'Reproduce the observed whole-job breach, not a test assertion failure.'
foreach ($class in $settingsClasses.Keys) {
    $target = @(Get-MatchingShard "Kora.Windows.IntegrationTests.$class.Test")
    Assert ($target.Count -eq 1 -and $target[0].Name -ceq 'ui-definitions') "Move the entire measured $class class to synchronous definitions."
    $settingsSeconds += $settingsClasses[$class].Seconds
    $settingsCases += $settingsClasses[$class].Cases
}
Assert ($settingsCases -eq 70) 'Preserve every measured settings case.'
$redistributedPlatformSeconds = $observedPlatformSeconds - $settingsSeconds
$redistributedDefinitionsSeconds = $observedDefinitionsSeconds + $settingsSeconds
Assert ($redistributedPlatformSeconds -lt $deadlineSeconds) 'The retained platform work must fit without extending the job cap.'
Assert ($redistributedDefinitionsSeconds -lt $deadlineSeconds) 'Do not transfer the measured budget breach to definitions.'
Assert ([Math]::Max($redistributedPlatformSeconds, $redistributedDefinitionsSeconds) -lt
    $observedPlatformSeconds) 'Reduce the measured critical path.'

# Run 40836599680 retained only 1,400 of 1,421 definitions cases before cancellation.
# Project only recorded work; the remaining cases still require new-head execution.
$editorCases = 288
$editorSeconds = 381.4
$cancelledDefinitionsSeconds = 1819.0
$completedPlatformSeconds = 1114.0
Assert ($cancelledDefinitionsSeconds -gt $deadlineSeconds) 'Reproduce the exact definitions whole-job cancellation.'
$editorDestination = @(Get-MatchingShard 'Kora.Windows.IntegrationTests.ArtifactDiscovery.OwnedDefinitionEditorWindowTests.Test')
Assert ($editorDestination.Count -eq 1 -and $editorDestination[0].Name -ceq 'ui-platform') 'Move the complete measured editor class to synchronous platform.'
$projectedDefinitionsSeconds = $cancelledDefinitionsSeconds - $editorSeconds
$projectedPlatformSeconds = $completedPlatformSeconds + $editorSeconds
Assert ($projectedDefinitionsSeconds -lt 0.85 * $deadlineSeconds) 'Leave headroom for unfinished definitions work without extending the cap.'
Assert ($projectedPlatformSeconds -lt 0.85 * $deadlineSeconds) 'Do not transfer the measured budget breach to platform.'
Assert ([Math]::Max($projectedDefinitionsSeconds, $projectedPlatformSeconds) -lt
    $cancelledDefinitionsSeconds) 'Reduce the recorded critical path.'
Assert ((1400 - $editorCases) -eq 1112 -and (3454 + $editorCases) -eq 3742) 'Move all 288 recorded editor cases exactly once.'
Assert (((1400 - $editorCases) + (3454 + $editorCases)) -eq (1400 + 3454)) 'Preserve every recorded case despite partial definitions evidence.'

# Run 40840133406 cancelled definitions at 1,815s with only partial results.
# Charge complete measured jobs; serial UI durations only redistribute recorded work.
$editorDestination = @(Get-MatchingShard 'Kora.Windows.IntegrationTests.ArtifactDiscovery.OwnedDefinitionEditorWindowTests.Test')
Assert ($editorDestination.Count -eq 1 -and $editorDestination[0].Name -ceq 'ui-platform') 'Keep the complete editor class on synchronous platform.'
$navigationClasses = [ordered]@{
    'SessionRoutingTests' = @{ Cases = 35; Seconds = 75.08 }
    'PendingQuestionNavigationTests' = @{ Cases = 18; Seconds = 74.11 }
    'AllWorkWaitingQuestionNavigationTests' = @{ Cases = 55; Seconds = 71.86; Retired = $true }
}
$navigationSeconds = 0.0
$navigationCases = 0
foreach ($class in $navigationClasses.Keys) {
    $navigationSeconds += $navigationClasses[$class].Seconds
    $navigationCases += $navigationClasses[$class].Cases
    # Keep retired UI costs in the historical measurement, not the current source schedule.
    if ($navigationClasses[$class].ContainsKey('Retired') -and $navigationClasses[$class].Retired) { continue }
    $target = @(Get-MatchingShard "Kora.Windows.IntegrationTests.$class.Test")
    Assert ($target.Count -eq 1 -and $target[0].Name -ceq 'ui-definitions') "Move the entire measured $class class to synchronous definitions."
    $source = Get-Content -Raw -LiteralPath (Join-Path $root "tests\Kora.Windows.IntegrationTests\$class.cs")
    Assert ($source.Contains('[Collection(nameof(HeadlessUiTestGroup))]', [StringComparison]::Ordinal)) 'Redistributed UI durations must belong to the serial dispatcher collection.'
}
$candidateDefinitionsSeconds = 1815.0 - 376.0 + $navigationSeconds
$candidatePlatformSeconds = 1405.0 + 376.0 - $navigationSeconds
Assert (1815.0 -gt $deadlineSeconds) 'Reproduce the candidate definitions whole-job cancellation.'
Assert ($candidateDefinitionsSeconds -lt $deadlineSeconds - 120) 'Retain two minutes of measured definitions headroom for unfinished work.'
Assert ($candidatePlatformSeconds -lt $deadlineSeconds - 120) 'Do not transfer the measured budget breach to platform.'
Assert ($navigationCases -eq 108) 'Move all recorded navigation cases intact.'
Assert ((1412 - 288 + $navigationCases) + (3475 + 288 - $navigationCases) -eq 4887) 'Preserve every recorded candidate case despite partial definitions evidence.'

# Complete successful runs; retain measured setup/post costs rather than timing test steps alone.
foreach ($measurement in @(
    @{ Run = 41223826625; Definitions = 1483.0; Conversation = 872.376; Actions = 453.666; Dialogs = 202.146; DefinitionsOverhead = 245.0;
       Platform = 1536.0; Editor = 536.596; PlatformOverhead = 257.0 }
    @{ Run = 41229047847; Definitions = 1303.0; Conversation = 592.119; Actions = 304.304; Dialogs = 124.647; DefinitionsOverhead = 244.0;
       Platform = 993.0; Editor = 277.799; PlatformOverhead = 212.0 }
)) {
    $before = [Math]::Max($measurement.Definitions + $measurement.DefinitionsOverhead,
        $measurement.Platform + $measurement.PlatformOverhead)
    # Sum serial UI costs on each hosted runner; extra processes do not grant CPU capacity.
    $hostedSeconds = @(
        (311 + $measurement.Conversation - $measurement.Actions + $measurement.DefinitionsOverhead)
        (252 + $measurement.Actions + $measurement.Dialogs + $measurement.DefinitionsOverhead)
        ($measurement.Definitions - $measurement.Conversation - $measurement.Dialogs + $measurement.Editor + $measurement.DefinitionsOverhead)
        ($measurement.Platform - $measurement.Editor + $measurement.PlatformOverhead)
    )
    $after = ($hostedSeconds | Measure-Object -Maximum).Maximum
    Assert ($after -lt 0.8 * $deadlineSeconds) "Run $($measurement.Run) must predict at least 20 percent deadline headroom."
    Assert ($after -lt 0.75 * $before) "Run $($measurement.Run) must predict at least a 25 percent shorter UI critical path."
    Write-Host ("Run {0}: projected UI critical path {1:N1}s -> {2:N1}s; shared-runner contention still requires new-head timing evidence." -f $measurement.Run, $before, $after)
}

# Run 41255145262 cancelled after 842/857 conversation cases; only project recorded work.
$recordedProcesses = @(803.976, 724.243, 582.331, 725.102)
$recordedCriticalPath = ($recordedProcesses | Measure-Object -Maximum).Maximum + 266 + 7
Assert ((266 + 1535 + 7) -eq 1808) 'Reproduce the hosted whole-job timeout, including setup and cleanup.'
Assert ($recordedCriticalPath -lt 0.8 * $deadlineSeconds) 'Recorded work must leave headroom without dropping the 15 unrecorded cases or extending the job deadline.'
Write-Host ("Run 41255145262: recorded-work projection {0:N1}s; partial evidence does not establish completion or shared-runner timing." -f $recordedCriticalPath)

function Assert-RetainedResults {
    param([string] $RetainedResultsDirectory, [string] $ExpectedCatalogPath, [string] $ExpectedSourceRevision)

    $catalog = if ($ExpectedCatalogPath) { Get-Content -Raw -LiteralPath $ExpectedCatalogPath | ConvertFrom-Json } else { $null }
    $reports = @(Get-ChildItem -LiteralPath $RetainedResultsDirectory -Filter '*.trx' -Recurse -File)
    Assert ($reports.Count -in @($expected.Count, $expectedPartitions.Count)) 'Retained evidence must contain a complete five-shard or twelve-partition report set.'
    $legacyLayout = $reports.Count -eq $expected.Count
    $reportNames = if ($legacyLayout) { $expected } else { $expectedPartitions }
    $executions = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $recordedClasses = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $recordedCases = 0
    $recordedMethods = @{}
    $recordedTests = @{}
    $recorded = [Collections.Generic.List[object]]::new()
    foreach ($name in $reportNames) {
        $report = @($reports | Where-Object { $_.Directory.Name -ceq $name })
        Assert ($report.Count -eq 1) "Retained evidence must contain exactly one $name report."
        [xml] $trx = Get-Content -Raw -LiteralPath $report[0].FullName
        $definitions = @{}
        foreach ($test in $trx.TestRun.TestDefinitions.UnitTest) {
            $definitions.Add($test.id, $test.TestMethod)
        }
        $results = @($trx.TestRun.Results.UnitTestResult)
        Assert ($results.Count -gt 0 -and $results.Count -eq [int] $trx.TestRun.ResultSummary.Counters.total) "Incomplete or empty $name report."
        Assert-WindowsTestReport $trx $catalog
        foreach ($result in $results) {
            Assert ($executions.Add($result.executionId)) 'Retained reports contain a duplicate test execution.'
            Assert ($definitions.ContainsKey($result.testId)) 'A retained result has no test definition.'
            $method = $definitions[$result.testId]
            Assert (-not [string]::IsNullOrWhiteSpace($method.className)) 'A retained test has no class identity.'
            $qualified = "$($method.className).$($method.name)"
            if (-not $recordedMethods.ContainsKey($qualified)) { $recordedMethods[$qualified] = 0 }
            $recordedMethods[$qualified]++
            if (-not $recordedTests.ContainsKey($result.testName)) { $recordedTests[$result.testName] = 0 }
            $recordedTests[$result.testName]++
            $recordedClasses.Add($method.className) | Out-Null
            $recorded.Add([pscustomobject]@{ Report = $name; Method = $qualified; Name = $result.testName })
            $recordedCases++
        }
    }
    if ($ExpectedCatalogPath) {
        Assert-CatalogCoverage $catalog $ExpectedSourceRevision $reports.Count $recordedCases $recordedMethods $recordedTests
    }
    # Current execution partitions are packed from the source catalog, or from the complete recorded method set.
    $packingCatalog = if ($null -ne $catalog) { $catalog } else {
        [pscustomobject]@{ Methods = @($recordedMethods.Keys | Sort-Object -CaseSensitive | ForEach-Object { [pscustomobject]@{ Name = $_; Cases = $recordedMethods[$_] } }) }
    }
    $current = @(Get-WindowsExecutionPartitions $packingCatalog $durations $expectedPartitions 'native-ux' $nativePrefixes)
    Assert-WindowsPartitionCoverage $packingCatalog $current
    $partitionCases = @{}
    foreach ($name in $expectedPartitions) { $partitionCases[$name] = 0 }
    foreach ($case in $recorded) {
        $matching = @(Get-MatchingShard $case.Method)
        Assert ($matching.Count -eq 1) "Partition must cover retained case $($case.Name) exactly once."
        $execution = @(Get-MatchingShard $case.Method -Definitions $current)
        Assert ($execution.Count -eq 1) "Execution must cover retained case $($case.Name) exactly once."
        $sourceName = if ($legacyLayout) { $matching[0].Name } else { $execution[0].Name }
        Assert ($sourceName -ceq $case.Report) 'A retained case must belong to its recorded source partition.'
        $partitionCases[$execution[0].Name]++
    }
    Write-Host "Retained partition: $recordedCases cases across $($recordedClasses.Count) classes covered exactly once."
    foreach ($name in $expectedPartitions) {
        Assert ($partitionCases[$name] -gt 0) "Projected execution partition $name must not be empty."
        Write-Host "$name`: $($partitionCases[$name]) retained cases."
    }
}
if ($PSBoundParameters.ContainsKey('RetainedResultsDirectory')) {
    Assert-RetainedResults $RetainedResultsDirectory $ExpectedCatalogPath $ExpectedSourceRevision
}

$fakeDirectory = Join-Path $fixtureRoot 'cli'
$fakePath = Join-Path $fakeDirectory 'dotnet.ps1'
New-Item -ItemType Directory -Path $fakeDirectory -Force | Out-Null
@'
$arguments = @($args)
if ($arguments -contains '-list') {
    if ($env:KORA_WINDOWS_SCHEDULING_FIXTURE -ceq 'discovery-empty') { Write-Output '[]'; exit 0 }
    if ($env:KORA_WINDOWS_SCHEDULING_FIXTURE -ceq 'discovery-invalid') {
        Write-Output '[{"Class":"Kora.Windows.IntegrationTests.FuturePlatformTests","Method":"Test","DisplayName":"Kora.Windows.IntegrationTests.FuturePlatformTests.Test","Explicit":"false"}]'
        exit 0
    }
    $list = Get-Content -Raw -LiteralPath $env:KORA_WINDOWS_SCHEDULING_LIST
    if ($env:KORA_WINDOWS_SCHEDULING_FIXTURE -ceq 'explicit') {
        $list = $list.TrimEnd().TrimEnd(']') + ',{"Class":"Kora.Windows.IntegrationTests.FuturePlatformTests","Method":"OptIn","DisplayName":"Kora.Windows.IntegrationTests.FuturePlatformTests.OptIn(row: 1)","Explicit":true},{"Class":"Kora.Windows.IntegrationTests.FuturePlatformTests","Method":"OptIn","DisplayName":"Kora.Windows.IntegrationTests.FuturePlatformTests.OptIn(row: 2)","Explicit":true}]'
    }
    Write-Output $list
    exit 0
}
$directory = $arguments[[Array]::IndexOf($arguments, '--results-directory') + 1]
$name = Split-Path -Leaf $directory
$arguments | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $directory 'command.json')
$mode = if ($name -cin @('ui-conversations', 'ui-platform')) { $env:KORA_WINDOWS_SCHEDULING_FIXTURE } else { 'success' }
Write-Output "Fixture execution: $name ($mode)"
try {
    if ($mode -ceq 'exit') { exit 7 }
    # Microsoft.Testing.Platform exits 3 when --timeout aborts the test session.
    if ($mode -ceq 'aborted') { exit 3 }
    if ($mode -ceq 'missing') { exit 0 }
    $report = '<TestRun><Results><UnitTestResult outcome="Passed"/></Results><ResultSummary><Counters total="1" passed="1"/></ResultSummary></TestRun>'
    if ($mode -ceq 'empty') { $report = '<TestRun><Results/><ResultSummary><Counters total="0" passed="0"/></ResultSummary></TestRun>' }
    if ($mode -ceq 'incomplete') { $report = '<TestRun><Results><UnitTestResult outcome="Passed"/></Results><ResultSummary><Counters total="2" passed="2"/></ResultSummary></TestRun>' }
    if ($mode -ceq 'failed') { $report = '<TestRun><Results><UnitTestResult outcome="Failed"/></Results><ResultSummary><Counters total="1" passed="0"/></ResultSummary></TestRun>' }
    if ($mode -ceq 'skipped') { $report = '<TestRun><Results><UnitTestResult outcome="NotExecuted"/></Results><ResultSummary><Counters total="1" passed="0"/></ResultSummary></TestRun>' }
    if ($mode -ceq 'explicit') {
        $report = '<TestRun><Results><UnitTestResult testName="Kora.Windows.IntegrationTests.FuturePlatformTests.Test" outcome="Passed"/><UnitTestResult testName="Kora.Windows.IntegrationTests.FuturePlatformTests.OptIn(row: 1)" outcome="NotExecuted"/><UnitTestResult testName="Kora.Windows.IntegrationTests.FuturePlatformTests.OptIn(row: 2)" outcome="NotExecuted"/></Results><ResultSummary><Counters total="3" passed="1" notExecuted="2"/></ResultSummary></TestRun>'
    }
    if ($mode -ceq 'malformed') { $report = '<TestRun>' }
    Set-Content -LiteralPath (Join-Path $directory 'results.trx') -Value $report
    if ($mode -ceq 'duplicate') { Set-Content -LiteralPath (Join-Path $directory 'duplicate.trx') -Value $report }
    exit 0
}
finally {
    Set-Content -LiteralPath (Join-Path $directory 'terminal.txt') -Value 'joined'
    Set-Content -LiteralPath (Join-Path $directory 'fixture.diag') -Value 'Fixture started-test diagnostic'
}
'@ | Set-Content -LiteralPath $fakePath
$savedPath = $env:PATH
$savedFixture = [Environment]::GetEnvironmentVariable('KORA_WINDOWS_SCHEDULING_FIXTURE')
$savedList = [Environment]::GetEnvironmentVariable('KORA_WINDOWS_SCHEDULING_LIST')
try {
    $env:PATH = $fakeDirectory + [IO.Path]::PathSeparator + $savedPath
    $resolved = Get-Command dotnet -CommandType Application, ExternalScript | Select-Object -First 1
    Assert ($resolved.Source -ceq $fakePath) 'Execution fixtures must resolve only the fake CLI, never real tests or restores.'
    $env:KORA_WINDOWS_SCHEDULING_LIST = $syntheticListPath
    $env:KORA_WINDOWS_SCHEDULING_FIXTURE = 'success'
    $executionRoot = Join-Path $fixtureRoot 'success'
    & $runner -ResultsDirectory $executionRoot
    $commands = @(Get-ChildItem -LiteralPath $executionRoot -Filter 'command.json' -Recurse -File)
    Assert ($commands.Count -eq $expectedPartitions.Count) 'Run every execution partition exactly once.'
    foreach ($partition in $partitions) {
        $receipt = @($commands | Where-Object { $_.Directory.Name -ceq $partition.Name })
        Assert ($receipt.Count -eq 1) "Missing or duplicate actual invocation: $($partition.Name)."
        $arguments = @(Get-Content -Raw -LiteralPath $receipt[0].FullName | ConvertFrom-Json)
        Assert ($arguments[0] -ceq 'test') 'Only the test operation may execute.'
        Assert ($arguments[[Array]::IndexOf($arguments, '--filter') + 1] -ceq $partition.Filter) 'The actual process must use its exact disjoint filter.'
        Assert ($arguments -ccontains '--no-build' -and $arguments -ccontains '--report-trx') 'Each process must use the same built source and retain test evidence.'
        Assert ($arguments[[Array]::IndexOf($arguments, '--explicit') + 1] -ceq 'off') 'Deterministic partitions must never execute explicit qualification tests.'
        Assert ($arguments -ccontains '--diagnostic' -and $arguments -ccontains '--diagnostic-output-directory') 'Each process must retain started-test diagnostics for stalled execution.'
        Assert ($arguments[[Array]::IndexOf($arguments, '--max-threads') + 1] -eq 2) 'Partitioning must preserve the existing per-process thread limit.'
        Assert ($arguments[[Array]::IndexOf($arguments, '--timeout') + 1] -ceq '20m') 'Each process must abort a hung run within its 20-minute default limit.'
        Assert (Test-Path -LiteralPath (Join-Path $receipt[0].Directory.FullName 'console.log')) 'Each invocation must retain its own console output.'
        Assert ((Get-Content -Raw -LiteralPath (Join-Path $receipt[0].Directory.FullName 'console.log')).Contains('Fixture started-test diagnostic',
            [StringComparison]::Ordinal)) 'Process-finalization diagnostics must remain visible in predecessor-compatible console artifacts.'
    }
    Assert (@($partitions | Where-Object { $_.EstimatedSeconds -isnot [double] -or $_.EstimatedSeconds -le 0 }).Count -eq 0) 'Every execution partition must carry a positive estimated duration for local ordering.'
    $throttledRoot = Join-Path $fixtureRoot 'throttled'
    & $runner -ThrottleLimit 1 -ResultsDirectory $throttledRoot
    $started = @(Get-ChildItem -LiteralPath $throttledRoot -Filter 'command.json' -Recurse -File |
        Sort-Object LastWriteTimeUtc | ForEach-Object { $_.Directory.Name })
    $longestFirst = @($partitions | Sort-Object -Stable -Descending -Property EstimatedSeconds | ForEach-Object Name)
    Assert (($started -join ',') -ceq ($longestFirst -join ',')) 'A throttled run must start every partition exactly once, longest estimated partition first.'
    foreach ($mode in @('exit', 'aborted', 'missing', 'empty', 'incomplete', 'failed', 'skipped', 'malformed', 'duplicate')) {
        $env:KORA_WINDOWS_SCHEDULING_FIXTURE = $mode
        $modeRoot = Join-Path $fixtureRoot $mode
        $failure = $null
        try { & $runner -Shard 'storage-heavy' -ResultsDirectory $modeRoot }
        catch { $failure = $_ }
        Assert ($null -ne $failure) "Execution must fail explicitly for $mode partition evidence."
        $terminal = @(Get-ChildItem -LiteralPath $modeRoot -Filter 'terminal.txt' -Recurse -File)
        Assert ($terminal.Count -eq 3) 'Failure reporting must wait for all selected legacy storage/conversation processes to finish.'
    }
    $env:KORA_WINDOWS_SCHEDULING_FIXTURE = 'success'
    $limitedRoot = Join-Path $fixtureRoot 'time-limited'
    & $runner -Partition 'ui-platform' -PartitionTimeoutMinutes 5 -ResultsDirectory $limitedRoot
    $limited = @(Get-Content -Raw -LiteralPath (Get-ChildItem -LiteralPath $limitedRoot -Filter 'command.json' -Recurse -File).FullName | ConvertFrom-Json)
    Assert ($limited[[Array]::IndexOf($limited, '--timeout') + 1] -ceq '5m') 'A chosen partition time limit must reach the test process.'
    & $runner -Shard 'ui-definitions' -ResultsDirectory $executionRoot
    $freshReports = @(Get-ChildItem -LiteralPath $executionRoot -Filter 'results.trx' -Recurse -File)
    Assert ($freshReports.Count -eq 14) 'A repeat run must retain two fresh reports without overwriting or consuming the previous twelve reports.'
    $modules = Join-Path $fixtureRoot 'modules'
    New-Item -ItemType Directory -Path $modules -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $modules 'Kora.Windows.IntegrationTests.dll') -Value 'fixture binary'
    $revision = 'a' * 40
    & (Join-Path $PSScriptRoot 'Publish-WindowsTestArtifact.ps1') -SourceRevision $revision -ModuleDirectory $modules -OutputArchive (Join-Path $fixtureRoot 'test-build.zip')
    & $runner -Partition 'ui-platform' -TestModuleDirectory $modules -ExpectedSourceRevision $revision -ResultsDirectory (Join-Path $fixtureRoot 'artifact-run')
    $receipt = Get-ChildItem -LiteralPath (Join-Path $fixtureRoot 'artifact-run') -Filter command.json -Recurse -File
    $arguments = @(Get-Content -Raw -LiteralPath $receipt.FullName | ConvertFrom-Json)
    Assert ($arguments -contains '--test-modules' -and $arguments -notcontains '--project' -and $arguments -notcontains '--no-build') 'Downloaded artifacts must run through the module adapter, never project restore/build.'
    foreach ($fault in @('source', 'binary', 'assembly', 'path')) {
        $manifestPath = Join-Path $modules 'kora-test-build.json'
        $savedManifest = Get-Content -Raw -LiteralPath $manifestPath
        $manifest = $savedManifest | ConvertFrom-Json
        switch ($fault) {
            'source' { $manifest.SourceRevision = 'b' * 40 }
            'binary' { $manifest.Files[0].Hash = '0' * 64 }
            'assembly' { $manifest.Files = @($manifest.Files | Where-Object Path -CNE 'Kora.Windows.IntegrationTests.dll') }
            'path' { $manifest.Files[0].Path = '..\foreign.dll' }
        }
        $manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath
        $failed = $false
        try { & $runner -Partition 'ui-platform' -TestModuleDirectory $modules -ExpectedSourceRevision $revision -ResultsDirectory (Join-Path $fixtureRoot "artifact-$fault") }
        catch { $failed = $true }
        Assert $failed "Invalid artifact $fault must fail before any test runs."
        Set-Content -LiteralPath $manifestPath -Value $savedManifest
    }
    $env:KORA_WINDOWS_SCHEDULING_FIXTURE = 'explicit'
    $discovered = Get-WindowsTestCatalog $fakePath $modules $revision
    Assert ($discovered.Total -eq $syntheticCatalog.Total + 2 -and @($discovered.Tests | Where-Object Explicit).Count -eq 2) 'Compiled discovery must retain explicit theory rows without executing them.'
    & $runner -Partition 'ui-platform' -ResultsDirectory (Join-Path $fixtureRoot 'explicit-run')
    foreach ($fault in @('discovery-empty', 'discovery-invalid')) {
        $env:KORA_WINDOWS_SCHEDULING_FIXTURE = $fault
        $failure = $null
        try { Get-WindowsTestCatalog $fakePath $modules $revision | Out-Null } catch { $failure = $_ }
        Assert ($null -ne $failure) "Compiled discovery must reject $fault metadata."
    }
    $env:KORA_WINDOWS_SCHEDULING_FIXTURE = 'success'
    $catalog = Get-Content -Raw -LiteralPath (Join-Path $modules 'kora-test-catalog.json') | ConvertFrom-Json
    $catalogMethods = @{}
    foreach ($entry in $catalog.Methods) { $catalogMethods[$entry.Name] = $entry.Cases }
    $catalogTests = @{}
    foreach ($entry in $catalog.Tests) { $catalogTests[$entry.Name] = $entry.Cases }
    Assert-CatalogCoverage $catalog $revision 12 $catalog.Total $catalogMethods $catalogTests
    foreach ($fault in @('source', 'reports', 'total', 'method', 'theory-row')) {
        $methods = $catalogMethods.Clone()
        $tests = $catalogTests.Clone()
        $failed = $false
        try {
            switch ($fault) {
                'source' { Assert-CatalogCoverage $catalog ('b' * 40) 12 $catalog.Total $methods $tests }
                'reports' { Assert-CatalogCoverage $catalog $revision 11 $catalog.Total $methods $tests }
                'total' { Assert-CatalogCoverage $catalog $revision 12 ($catalog.Total + 1) $methods $tests }
                'method' { $methods.Remove($catalog.Methods[0].Name); $methods['different'] = 1; Assert-CatalogCoverage $catalog $revision 12 $catalog.Total $methods $tests }
                'theory-row' { $tests.Remove($catalog.Tests[0].Name); $tests['different'] = 1; Assert-CatalogCoverage $catalog $revision 12 $catalog.Total $methods $tests }
            }
        }
        catch { $failed = $true }
        Assert $failed "Source catalog must reject $fault evidence."
    }
    $catalogRoot = Join-Path $fixtureRoot 'catalog-reports'
    $catalogPath = Join-Path $catalogRoot 'catalog.json'
    $fixtureMethods = @(
        'Storage.WindowsSqliteMemoryTests.Test'
        'Storage.WindowsSqliteEvidenceQueryTests.Test'
        'ArtifactDiscovery.FutureDefinitionTests.Test'
        'ArtifactDiscovery.CustomizationWindowTests.Test'
        'SessionsConversationTests.OwnedExample'
        'SessionsConversationTests.ModelExample'
        'SessionsConversationTests.NativeExample'
        'NativeUx.FutureNativeUxTests.Test'
        'FuturePlatformTests.Test'
        'ArtifactDiscovery.OwnedDefinitionEditorWindowTests.Test'
        'ForegroundPttUiContractTests.Test'
        'PreparedLocalSearchWindowTests.Test'
    )
    $identities = @($fixtureMethods | ForEach-Object { [pscustomobject]@{ Name = "Kora.Windows.IntegrationTests.$_"; Cases = 1 } })
    $fixturePartitions = @(Get-WindowsExecutionPartitions ([pscustomobject]@{ Methods = $identities }) $durations $expectedPartitions 'native-ux' $nativePrefixes)
    $fixtureOwners = @{}
    foreach ($identity in $identities) {
        $qualified = $identity.Name
        $class, $method = $qualified -split '\.(?=[^.]+$)'
        $owner = @(Get-MatchingShard $qualified -Definitions $fixturePartitions)
        Assert ($owner.Count -eq 1 -and -not $fixtureOwners.ContainsKey($owner[0].Name)) 'Each fixture partition must own exactly one recorded case.'
        $fixtureOwners[$owner[0].Name] = $qualified
        $directory = Join-Path $catalogRoot $owner[0].Name
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
        $id = [guid]::NewGuid().ToString()
        $report = "<TestRun><TestDefinitions><UnitTest id=`"$id`"><TestMethod className=`"$class`" name=`"$method`"/></UnitTest></TestDefinitions><Results><UnitTestResult testId=`"$id`" executionId=`"$id`" testName=`"$qualified`" outcome=`"Passed`" duration=`"00:00:01`"/></Results><ResultSummary><Counters total=`"1`" passed=`"1`"/></ResultSummary></TestRun>"
        Set-Content -LiteralPath (Join-Path $directory 'results.trx') -Value $report
    }
    $completeCatalog = [pscustomobject]@{ Version = 1; SourceRevision = $revision; Total = 12; Methods = $identities; Tests = $identities }
    $completeCatalog | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $catalogPath
    Assert-RetainedResults $catalogRoot $catalogPath $revision
    foreach ($fault in @('source', 'total', 'method', 'theory-row')) {
        $invalid = $completeCatalog | ConvertTo-Json -Depth 4 | ConvertFrom-Json
        switch ($fault) {
            'source' { $invalid.SourceRevision = 'b' * 40 }
            'total' { $invalid.Total = 11 }
            'method' { $invalid.Methods[0].Name = 'missing-method' }
            'theory-row' { $invalid.Tests[0].Name = 'missing-theory-row' }
        }
        $invalid | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $catalogPath
        $failure = $null
        try { Assert-RetainedResults $catalogRoot $catalogPath $revision }
        catch { $failure = $_ }
        Assert ($null -ne $failure) "The actual twelve-report join must reject $fault catalog evidence."
    }
    # Explicit rows join a measured class so the packed layout is unchanged by their case count.
    $explicitClass = 'Kora.Windows.IntegrationTests.ForegroundPttUiContractTests'
    $explicitOwner = @($fixtureOwners.Keys | Where-Object { $fixtureOwners[$_] -ceq "$explicitClass.Test" })
    $explicitReportPath = Join-Path $catalogRoot "$($explicitOwner[0])\results.trx"
    $ordinaryReport = Get-Content -Raw -LiteralPath $explicitReportPath
    [xml] $explicitReport = $ordinaryReport
    $explicitCatalog = $completeCatalog | ConvertTo-Json -Depth 4 | ConvertFrom-Json
    $explicitCatalog.Version = 2
    $explicitCatalog.Total += 2
    foreach ($test in $explicitCatalog.Tests) { $test | Add-Member -NotePropertyName Explicit -NotePropertyValue $false }
    $explicitMethod = "$explicitClass.OptIn"
    $explicitCatalog.Methods += [pscustomobject]@{ Name = $explicitMethod; Cases = 2 }
    foreach ($row in 1, 2) {
        $id = [guid]::NewGuid().ToString()
        $displayName = "$explicitMethod(row: $row)"
        $explicitCatalog.Tests += [pscustomobject]@{ Name = $displayName; Cases = 1; Explicit = $true }
        [xml] $definition = "<UnitTest id=`"$id`"><TestMethod className=`"$explicitClass`" name=`"OptIn`"/></UnitTest>"
        [xml] $explicitCaseResult = "<UnitTestResult testId=`"$id`" executionId=`"$id`" testName=`"$displayName`" outcome=`"NotExecuted`" duration=`"00:00:00`"/>"
        $explicitReport.TestRun.TestDefinitions.AppendChild($explicitReport.ImportNode($definition.DocumentElement, $true)) | Out-Null
        $explicitReport.TestRun.Results.AppendChild($explicitReport.ImportNode($explicitCaseResult.DocumentElement, $true)) | Out-Null
    }
    $explicitReport.TestRun.ResultSummary.Counters.total = '3'
    $explicitReport.TestRun.ResultSummary.Counters.SetAttribute('notExecuted', '2')
    $explicitReport.Save($explicitReportPath)
    $explicitCatalog | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $catalogPath
    Assert-RetainedResults $catalogRoot $catalogPath $revision
    foreach ($fault in @('ordinary-skip', 'explicit-passed', 'explicit-failed', 'missing', 'duplicate',
        'counter', 'classification', 'unclassified', 'wrong-source')) {
        [xml] $invalidReport = $explicitReport.OuterXml
        $invalidCatalog = $explicitCatalog | ConvertTo-Json -Depth 4 | ConvertFrom-Json
        switch ($fault) {
            'ordinary-skip' { $invalidReport.TestRun.Results.UnitTestResult[0].outcome = 'NotExecuted' }
            'explicit-passed' { $invalidReport.TestRun.Results.UnitTestResult[1].outcome = 'Passed' }
            'explicit-failed' { $invalidReport.TestRun.Results.UnitTestResult[1].outcome = 'Failed' }
            'missing' {
                $invalidReport.TestRun.Results.RemoveChild($invalidReport.TestRun.Results.UnitTestResult[1]) | Out-Null
                $invalidReport.TestRun.ResultSummary.Counters.total = '2'
                $invalidReport.TestRun.ResultSummary.Counters.notExecuted = '1'
            }
            'duplicate' {
                $duplicate = $invalidReport.TestRun.Results.UnitTestResult[1].CloneNode($true)
                $duplicate.executionId = [guid]::NewGuid().ToString()
                $invalidReport.TestRun.Results.AppendChild($duplicate) | Out-Null
                $invalidReport.TestRun.ResultSummary.Counters.total = '4'
                $invalidReport.TestRun.ResultSummary.Counters.notExecuted = '3'
            }
            'counter' { $invalidReport.TestRun.ResultSummary.Counters.notExecuted = '1' }
            'classification' { $invalidCatalog.Tests[-1].Explicit = 'true' }
            'unclassified' { $invalidCatalog.Version = 1 }
            'wrong-source' { $invalidCatalog.SourceRevision = 'b' * 40 }
        }
        $invalidReport.Save($explicitReportPath)
        $invalidCatalog | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $catalogPath
        $failure = $null
        try { Assert-RetainedResults $catalogRoot $catalogPath $revision } catch { $failure = $_ }
        Assert ($null -ne $failure) "Explicit qualification classification must reject $fault evidence."
    }
    Set-Content -LiteralPath $explicitReportPath -Value $ordinaryReport
    foreach ($reportCount in @(5)) {
        $legacyRoot = Join-Path $fixtureRoot "legacy-$reportCount"
        $legacyReports = @{}
        foreach ($report in Get-ChildItem -LiteralPath $catalogRoot -Filter '*.trx' -Recurse -File) {
            [xml] $trx = Get-Content -Raw -LiteralPath $report.FullName
            $recordedMethod = $trx.TestRun.TestDefinitions.UnitTest.TestMethod
            $sourceName = @(Get-MatchingShard "$($recordedMethod.className).$($recordedMethod.name)")[0].Name
            if (-not $legacyReports.ContainsKey($sourceName)) {
                $legacyReports[$sourceName] = [xml] '<TestRun><TestDefinitions/><Results/><ResultSummary><Counters total="0" passed="0"/></ResultSummary></TestRun>'
            }
            $legacy = $legacyReports[$sourceName]
            $legacy.TestRun.SelectSingleNode('TestDefinitions').AppendChild($legacy.ImportNode($trx.TestRun.TestDefinitions.UnitTest, $true)) | Out-Null
            $legacy.TestRun.SelectSingleNode('Results').AppendChild($legacy.ImportNode($trx.TestRun.Results.UnitTestResult, $true)) | Out-Null
            $count = @($legacy.TestRun.Results.UnitTestResult).Count.ToString([Globalization.CultureInfo]::InvariantCulture)
            $legacy.TestRun.ResultSummary.Counters.total = $count
            $legacy.TestRun.ResultSummary.Counters.passed = $count
        }
        Assert ($legacyReports.Count -eq $reportCount) 'Exercise every maintained historical report shape.'
        foreach ($name in $legacyReports.Keys) {
            $directory = Join-Path $legacyRoot $name
            New-Item -ItemType Directory -Path $directory -Force | Out-Null
            $legacyReports[$name].Save((Join-Path $directory 'results.trx'))
        }
        Assert-RetainedResults $legacyRoot '' ''
    }
}
finally {
    $env:PATH = $savedPath
    [Environment]::SetEnvironmentVariable('KORA_WINDOWS_SCHEDULING_FIXTURE', $savedFixture)
    [Environment]::SetEnvironmentVariable('KORA_WINDOWS_SCHEDULING_LIST', $savedList)
    Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
}

$legacyGuard = [regex]::Match($workflow, '(?ms)^  windows-integration-shards:\r?\n.*?        run: \|\r?\n(?<script>(?:          [^\r\n]*(?:\r?\n|$))+)')
Assert $legacyGuard.Success 'Legacy job identities must retain the fail-closed shared-build guard.'
$legacyGate = [scriptblock]::Create(($legacyGuard.Groups['script'].Value -split '\r?\n' |
    ForEach-Object { $_ -replace '^          ', '' }) -join "`n")
$savedBuild = [Environment]::GetEnvironmentVariable('BUILD_RESULT')
$savedPartition = [Environment]::GetEnvironmentVariable('PARTITION_RESULT')
try {
    foreach ($build in @('success', 'failure', 'cancelled', 'skipped', '', 'unknown', 'SUCCESS')) {
        foreach ($partition in @('success', 'failure', 'cancelled', 'skipped', '', 'unknown', 'SUCCESS')) {
            $env:BUILD_RESULT = $build
            $env:PARTITION_RESULT = $partition
            $failed = $false
            try { & $legacyGate } catch { $failed = $true }
            Assert ($failed -eq ($build -cne 'success' -or $partition -cne 'success')) 'Legacy jobs must fail for every incomplete producer combination.'
        }
    }
}
finally {
    [Environment]::SetEnvironmentVariable('BUILD_RESULT', $savedBuild)
    [Environment]::SetEnvironmentVariable('PARTITION_RESULT', $savedPartition)
}

Assert ($workflow.Contains("if: github.event_name == 'workflow_dispatch' && github.ref == 'refs/heads/main' && inputs.compare_native_evidence",
    [StringComparison]::Ordinal)) 'Native evidence comparisons must remain opt-in and manual-only on main.'
$comparisonCases = @(& (Join-Path $PSScriptRoot 'Compare-NativeFixtureEvidence.ps1') -ListCases)
Assert ($comparisonCases.Count -eq 4) 'The native evidence comparison must retain its four representative case selectors.'
foreach ($selector in $comparisonCases) {
    Assert ($selector.StartsWith('FullyQualifiedName~Kora.Windows.IntegrationTests.', [StringComparison]::Ordinal)) 'Comparison selectors must stay inside the Windows test assembly.'
}

$gateMatch = [regex]::Match($workflow,
    '(?m)      - name: Require every Windows shard to succeed\r?\n[\s\S]*?        run: \|\r?\n(?<script>(?:          [^\r\n]*(?:\r?\n|$))+)')
Assert $gateMatch.Success 'The maintained aggregate guard was not found.'
$gateText = ($gateMatch.Groups['script'].Value -split '\r?\n' | ForEach-Object { $_ -replace '^          ', '' }) -join "`n"
$gate = [scriptblock]::Create($gateText)
$saved = [Environment]::GetEnvironmentVariable('SHARD_RESULT')
try {
    foreach ($result in @('success', 'failure', 'cancelled', 'skipped', '', 'unknown', 'SUCCESS')) {
        [Environment]::SetEnvironmentVariable('SHARD_RESULT', $result)
        $failed = $false
        try { & $gate }
        catch { $failed = $true }
        Assert ($failed -eq ($result -cne 'success')) "Aggregate outcome was not fail-closed for '$result'."
    }
}
finally {
    [Environment]::SetEnvironmentVariable('SHARD_RESULT', $saved)
}
Write-Host "Windows integration scheduling: $assertions assertions passed."
