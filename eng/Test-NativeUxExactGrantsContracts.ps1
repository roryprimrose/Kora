#requires -Version 7.5
[CmdletBinding()]
param([Parameter(Mandatory)][string] $OutputDirectory)
. (Join-Path $PSScriptRoot 'NativeUxValidation.Common.ps1')
$OutputDirectory = Assert-NativeUxOutput $OutputDirectory
New-ProofDirectory $OutputDirectory
$driver = Join-Path $PSScriptRoot 'Invoke-NativeUxExactGrants.ps1'
$passed = [Collections.Generic.List[string]]::new()
function Reject-Exact {
    param([string] $Name, [hashtable] $Arguments, [string] $Message)
    $failure = $null
    try { & $driver @Arguments | Out-Null } catch { $failure = $_ }
    if ($null -eq $failure -or !$failure.Exception.Message.Contains($Message, [StringComparison]::Ordinal)) {
        throw "Admission contract failed: $Name"
    }
    $passed.Add($Name)
}
$unused = Join-Path $OutputDirectory 'must-not-be-created'
Reject-Exact 'Prepare refuses desktop approval before any build or launch' @{
    OutputDirectory = $unused; ApproveDesktopAutomation = $true
} 'Prepare accepts no'
Reject-Exact 'Prepare refuses a supplied deadline rather than starting an interactive hour' @{
    OutputDirectory = $unused; DeadlineUtc = [DateTimeOffset]::UnixEpoch
} 'Prepare accepts no'
Reject-Exact 'Prepare refuses ValidateOnly misuse' @{
    OutputDirectory = $unused; ValidateOnly = $true
} 'Prepare accepts no'
Reject-Exact 'Prepare refuses an existing prepared input' @{
    OutputDirectory = $unused; PreparedDirectory = $OutputDirectory
} 'Prepare accepts no'
Reject-Exact 'Run refuses missing deadline even with an approval switch' @{
    Stage = 'Run'; OutputDirectory = $unused; ApproveDesktopAutomation = $true
} 'Run requires an explicit future'
Reject-Exact 'Run refuses expired deadline even with an approval switch' @{
    Stage = 'Run'; OutputDirectory = $unused; DeadlineUtc = [DateTimeOffset]::UnixEpoch; ApproveDesktopAutomation = $true
} 'Run requires an explicit future'
Reject-Exact 'Run refuses overlong deadline even with an approval switch' @{
    Stage = 'Run'; OutputDirectory = $unused; DeadlineUtc = [DateTimeOffset]::MaxValue; ApproveDesktopAutomation = $true
} 'Run requires an explicit future'
Reject-Exact 'ValidateOnly cannot infer a deadline' @{
    Stage = 'Run'; OutputDirectory = $unused; ValidateOnly = $true
} 'Run requires an explicit future'
if (Test-Path -LiteralPath $unused) { throw 'A refusal created a proof directory.' }
$passed.Add('All rejected admissions leave output absent; no current interactive deadline was generated')
$errors = $null
$tokens = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($driver, [ref]$tokens, [ref]$errors)
if ($errors.Count -ne 0) { throw ($errors.Message -join "`n") }
$passed.Add('Exact native driver parses without execution')
function Assert-PageDiscoveryBody {
    param([Management.Automation.Language.ScriptBlockAst] $Body)
    $commands = @($Body.FindAll({ param($node)
        $node -is [Management.Automation.Language.CommandAst]
    }, $true) | ForEach-Object { $_.GetCommandName() })
    foreach ($forbidden in 'Discover-ExactPage', 'Select-Exact', 'Refresh-Exact', 'Next-Exact') {
        if ($forbidden -in $commands) { throw "Page discovery cannot call $forbidden; it must inspect only the current page." }
    }
}
$discovery = @($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq 'Discover-ExactPage'
}, $true))
if ($discovery.Count -ne 1) { throw 'One page discovery function is required.' }
Assert-PageDiscoveryBody $discovery[0].Body
$passed.Add('Page discovery AST forbids direct self-recursion, indirect selection recursion and inventory reset/advance')
foreach ($forbidden in 'Discover-ExactPage', 'Select-Exact', 'Refresh-Exact', 'Next-Exact') {
    $invalid = [Management.Automation.Language.Parser]::ParseInput(
        "function Discover-ExactPage { $forbidden }", [ref]$tokens, [ref]$errors)
    $invalidBody = $invalid.Find({ param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst]
    }, $true).Body
    $failure = $null
    try { Assert-PageDiscoveryBody $invalidBody } catch { $failure = $_ }
    if ($null -eq $failure) { throw "Recursion/reset guard failed to reject $forbidden." }
}
$passed.Add('AST guard rejects synthetic direct/indirect recursive and page-reset regressions without executing them')
$trials = @($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -ceq 'Trial'
}, $true))
$g01 = @($trials | Where-Object { $_.CommandElements[1].Extent.Text -ceq '$acceptance[0]' })
$g02 = @($trials | Where-Object { $_.CommandElements[1].Extent.Text -ceq '$acceptance[1]' })
if ($g01.Count -ne 1 -or $g02.Count -ne 1) { throw 'Unique G01 and G02 trials are required.' }
$setup = $ast.Extent.Text.Substring($g01[0].Extent.EndOffset,
    $g02[0].Extent.StartOffset - $g01[0].Extent.EndOffset)
$setupCalls = @($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.CommandAst]
}, $true) | Where-Object {
    $_.Extent.StartOffset -ge $g01[0].Extent.EndOffset -and $_.Extent.EndOffset -le $g02[0].Extent.StartOffset
} | ForEach-Object { $_.GetCommandName() })
$setupOrder = ($setupCalls | Where-Object { $_ -cin 'Refresh-Exact', 'Discover-ExactPage', 'Select-Exact' }) -join ','
if ($setupOrder -cne 'Refresh-Exact,Discover-ExactPage,Select-Exact' -or
    $setup -cnotmatch '\$overflowId\s*=\s*\$overflowIds\[0\]') {
    throw 'G02 must refresh/discover the populated first page and inspect its assigned exact overflow ID after G01.'
}
$passed.Add('G02 setup occurs after G01 and binds its inspected overflow ID outside page discovery')

& {
    # The list shows readable targets only; the exact ID comes solely from opt-in Technical details.
    $inspectedId = $ast.Find({ param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq 'Exact-InspectedId'
    }, $true)
    if ($null -eq $inspectedId) { throw 'One Technical details exact ID parser is required.' }
    if ($null -ne $ast.Find({ param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq 'Exact-DisplayedId'
    }, $true)) { throw 'Ordinary row text must not be parsed for exact approval IDs.' }
    if (!$inspectedId.Extent.Text.Contains("Exact-Value 'Current exact grant inspection'", [StringComparison]::Ordinal)) {
        throw 'The exact ID parser must read only the Technical details inspection value.'
    }
    . ([scriptblock]::Create($inspectedId.Extent.Text))
    $id = 'abcdef01-2345-4678-9abc-def012345678'
    $other = 'fedcba98-7654-4321-8fed-cba987654321'
    $script:inspection = ''
    function Exact-Value {
        param([string] $Name)
        if ($Name -cne 'Current exact grant inspection') { throw 'The exact ID parser read a control other than Technical details.' }
        $script:inspection
    }
    $script:inspection = "Approval ID: $id; revision: 1`nOriginal session: $other; approved generation: 1`nOriginal proposal ID: $other; revision: 1"
    if ((Exact-InspectedId) -cne $id) {
        throw 'Only the labelled approval ID in Technical details may identify the grant; session and proposal IDs are not approval IDs.'
    }
    $passed.Add('Technical details ID parser returns one labelled approval ID and ignores other labelled IDs')
    $rejected = [ordered]@{
        absent = "Original session: $other; approved generation: 1"
        empty = ''
        rowText = "Recorded target unavailable`nAlways`n$id"
        unlabelled = "$id; revision: 1"
        uppercase = "Approval ID: $($id.ToUpperInvariant()); revision: 1"
        truncated = "Approval ID: $($id.Substring(0, 35)); revision: 1"
        unterminated = "Approval ID: $id"
        ambiguous = "Approval ID: $id; revision: 1`nApproval ID: $other; revision: 1"
        repeated = "Approval ID: $id; revision: 1`nApproval ID: $id; revision: 2"
        malformedThenValid = "Approval ID: $($id.Substring(0, 35)); revision: 1`nApproval ID: $id; revision: 1"
        validThenMalformed = "Approval ID: $id; revision: 1`nApproval ID: $($id.ToUpperInvariant()); revision: 1"
        validThenUnterminated = "Approval ID: $id; revision: 1`nApproval ID: $other"
        relabelledThenValid = "approval id: $other; revision: 1`nApproval ID: $id; revision: 1"
        indented = "  Approval ID: $id; revision: 1"
    }
    foreach ($case in $rejected.GetEnumerator()) {
        $script:inspection = $case.Value
        $failure = $null; $result = $null
        try { $result = @(Exact-InspectedId) } catch { $failure = $_ }
        if ($null -eq $failure -and $result.Count -ne 0) { throw "Technical details ID parser must fail closed for $($case.Key) text." }
    }
    $passed.Add('Technical details ID parser rejects absent, row-only, unlabelled, malformed, ambiguous, repeated and mixed malformed+valid approval IDs in either order')
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
& {
    # Evaluate only extracted helper definitions with local fakes; never dot-source the driver launch path.
    $script:grantWindow = [pscustomobject]@{ SyntheticContractOnly = $true }
    . ([scriptblock]::Create($discovery[0].Extent.Text))
    $state = @{
        scrollable = $false; page = 0; positions = [Collections.Generic.List[double]]::new()
        actionCount = 0; waitedReady = 0; ownedChecks = 0
    }
    $mockScroll = [pscustomobject]@{ State = $state; Current = [pscustomobject]@{
        VerticallyScrollable = $true; VerticalViewSize = 20.0; VerticalScrollPercent = 0.0
    } }
    $mockScroll | Add-Member ScriptMethod SetScrollPercent {
        param($Horizontal, $Vertical)
        if ($Horizontal -ne -1) { throw 'Discovery changed horizontal scrolling.' }
        $this.State.positions.Add($Vertical)
        $this.Current.VerticalScrollPercent = $Vertical
    }
    $mockList = [pscustomobject]@{ State = $state; Provider = $mockScroll }
    $mockList | Add-Member ScriptMethod TryGetCurrentPattern {
        param($Pattern, [ref]$Provider)
        $Provider.Value = $this.Provider
        $this.State.scrollable
    }
    function Exact-List { $mockList }
    function Assert-OwnedElement {
        param($Element)
        if ($null -eq $Element) { throw 'Mock owner unresolved.' }
        $state.ownedChecks++
    }
    function Check-Native {
        param([bool]$Condition, [string]$Description)
        if (!$Condition) { throw $Description }
    }
    function Wait-Native {
        param([scriptblock]$Condition, [string]$Description)
        $result = & $Condition
        if (!$result) { throw "Deterministic observation failed: $Description" }
        $result
    }
    function Refresh-Exact { throw 'Current-page discovery or Next must never refresh inventory.' }
    function Select-Exact { throw 'Current-page discovery must never select or inspect a record.' }
    function Exact-Items {
        if ($state.page -eq 1) {
            [pscustomobject]@{ Id = 'next-only' }
        } elseif (!$state.scrollable -or $mockScroll.Current.VerticalScrollPercent -lt 50) {
            [pscustomobject]@{ Id = 'first' }
            [pscustomobject]@{ Id = 'shared' }
        } else {
            [pscustomobject]@{ Id = 'last' }
            [pscustomobject]@{ Id = 'shared' }
        }
    }
    function Exact-ItemId {
        param($Item)
        $Item.Id
    }
    function Invoke-Named {
        param($Root, [string]$Name)
        if ($Name -cne 'Read next bounded exact grant page') { throw 'Unexpected action in mocked helper.' }
        $state.actionCount++
        $state.page++
    }
    function Wait-ExactReady { $state.waitedReady++ }
    $ids = @(Discover-ExactPage)
    if (($ids -join ',') -cne 'first,shared' -or $state.positions.Count -ne 0) {
        throw 'Nonoverflow discovery must enumerate the current page once without scrolling or resetting.'
    }
    $passed.Add('Deterministic nonoverflow helper reads current page without reset, selection or scroll')
    $state.scrollable = $true
    $ids = @(Discover-ExactPage)
    if (($ids -join ',') -cne 'first,last,shared' -or $state.positions.Count -ne 21 -or
        $state.positions[0] -ne 0 -or $state.positions[-1] -ne 100) {
        throw 'Overflow discovery must deduplicate IDs and reach both endpoints in a bounded scan.'
    }
    $passed.Add('Deterministic overflow helper performs bounded endpoint discovery and deduplicates viewport rows')
    $state.positions.Clear()
    $found = @(Discover-ExactPage -FindId 'last')
    if ($found.Count -ne 1 -or $found[0].Id -cne 'last' -or $state.positions[-1] -ne 50) {
        throw 'Exact ID lookup must return one item and stop at its first discovered viewport.'
    }
    $passed.Add('Deterministic exact lookup returns one current-page item without calling selection')
    $missing = @(Discover-ExactPage -FindId 'absent')
    if ($missing.Count -ne 0 -or $state.page -ne 0) { throw 'Missing ID discovery must not advance or reset the page.' }
    $passed.Add('Deterministic missing lookup leaves page authority unchanged and returns no item')
}
& {
    # Mock page sequences: the store filters after each bounded advance, so loaded pages may be empty before or after matches.
    $script:grantWindow = [pscustomobject]@{ SyntheticContractOnly = $true }
    foreach ($name in 'Exact-PageState', 'Exact-Cursor', 'Wait-ExactReady', 'Next-Exact', 'Exact-AllIds', 'Select-Exact') {
        $definition = $ast.Find({ param($node)
            $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name
        }, $true)
        if ($null -eq $definition) { throw "Paging helper $name is required." }
        . ([scriptblock]::Create($definition.Extent.Text))
    }
    $continueEmpty = 'No matches on this page. Choose Next page to check more saved records.'
    $continueRows = 'More saved records may match. Choose Next page to check.'
    $lastRows = 'No more saved records in this view.'
    $lastEmpty = 'No matches on this last page. Choose Refresh to return to the first page.'
    $noneFirst = 'No saved permissions match this view.'
    $failed = 'The permission-grant operation could not be confirmed. Refresh the list, then check the current permission.'
    function Cursor { param([int] $Number) '00000000-0000-4000-8000-{0:x12}' -f $Number }
    function Page {
        param([string[]] $Ids, [string] $Message, [string] $Cursor, [bool] $Next, [bool] $Loaded = $true)
        @{ Ids = @($Ids); Message = $Message; Cursor = $Cursor; Next = $Next; Loaded = $Loaded }
    }
    $sim = @{ pages = @(); page = 0; actions = 0; refreshes = 0; selected = $null; inspected = $null; wrongInspection = $false }
    function Current { $sim.pages[$sim.page] }
    function Control {
        param([bool] $Enabled)
        [pscustomobject]@{ Current = [pscustomobject]@{ IsEnabled = $Enabled } }
    }
    function Get-NamedElement {
        param($Root, [string] $Name, [switch] $Prefix)
        switch -CaseSensitive ($Name) {
            'Refresh permission inventory: exact page and device URI rules' { return Control (Current).Loaded }
            'Read next bounded exact grant page' { return Control ((Current).Loaded -and (Current).Next) }
        }
        throw "Unexpected mocked control: $Name"
    }
    function Exact-Text {
        param([string] $Name)
        switch -CaseSensitive ($Name) {
            'Exact grant operation status' { return "Exact grant operation status: $((Current).Message)" }
            'Exact inventory query scan bounds, omitted rows and continuation: ' {
                return "Exact inventory query scan bounds, omitted rows and continuation: Matches in this page: $((Current).Ids.Count); advanced through exact ID: $((Current).Cursor); row scan bound reached: False"
            }
        }
        throw "Unexpected mocked text: $Name"
    }
    function Open-ExactExpander {
        param([string] $Header)
        if ($Header -cne 'Troubleshooting filters') { throw 'Paging opened an unexpected expander.' }
    }
    function Check-Native {
        param([bool]$Condition, [string]$Description)
        if (!$Condition) { throw $Description }
    }
    function Wait-Native {
        param([scriptblock]$Condition, [string]$Description)
        $result = & $Condition
        if (!$result) { throw "Deterministic observation failed: $Description" }
        $result
    }
    function Invoke-Named {
        param($Root, [string] $Name)
        switch -CaseSensitive ($Name) {
            'Read next bounded exact grant page' {
                if (!(Current).Next) { throw 'Next was invoked on a terminal page.' }
                $sim.actions++; $sim.page++; return
            }
            'Inspect current selected exact grant ID' {
                $sim.inspected = if ($sim.wrongInspection) { 'wrong' } else { $sim.selected }; return
            }
        }
        throw "Unexpected mocked action: $Name"
    }
    function Refresh-Exact { $sim.refreshes++; $sim.page = 0 }
    function Discover-ExactPage {
        param([string] $FindId)
        $ids = (Current).Ids
        if ($FindId) { $ids | Where-Object { $_ -ceq $FindId } | ForEach-Object { [pscustomobject]@{ Id = $_ } } } else { $ids }
    }
    function Select-ExactItem { param($Item, [switch] $Add) $sim.selected = $Item.Id }
    function Exact-Enabled { param([string] $Name) $Name -ceq 'Inspect current selected exact grant ID' -and $null -ne $sim.selected }
    function Exact-InspectedId { $sim.inspected }
    function Run {
        param([object[]] $Pages, [scriptblock] $Action)
        $sim.pages = $Pages; $sim.page = 0; $sim.actions = 0; $sim.refreshes = 0
        $sim.selected = $null; $sim.inspected = $null; $sim.wrongInspection = $false
        & $Action
    }
    function Refuse {
        param([object[]] $Pages, [scriptblock] $Action, [string] $Expected, [string] $Name)
        $failure = $null
        try { Run $Pages $Action | Out-Null } catch { $failure = $_ }
        if ($null -eq $failure -or !$failure.Exception.Message.Contains($Expected, [StringComparison]::Ordinal)) {
            throw "Paging contract failed to refuse: $Name ($($failure.Exception.Message))"
        }
    }

    $result = Run @((Page @('a', 'b') $continueRows (Cursor 1) $true), (Page @('c') $lastRows (Cursor 2) $false)) { Next-Exact; $sim.page }
    if ($result -ne 1 -or $sim.actions -ne 1 -or $sim.refreshes -ne 0) {
        throw 'Next must advance exactly once, observe changed IDs and wait for readiness without refresh/retry.'
    }
    $passed.Add('Deterministic Next advances once and preserves the next page without refresh or action retry')

    $result = Run @((Page @() $continueEmpty (Cursor 50) $true), (Page @('a', 'b') $lastRows (Cursor 52) $false)) { Exact-AllIds }
    if ((@($result.ids | Sort-Object) -join ',') -cne 'a,b' -or ($result.pageSizes -join ',') -cne '0,2' -or $sim.actions -ne 1 -or $sim.refreshes -ne 1) {
        throw 'An empty filtered first page must continue to later matches.'
    }
    $result = Run @((Page @('a', 'b') $continueRows (Cursor 50) $true), (Page @() $lastEmpty (Cursor 52) $false)) { Exact-AllIds }
    if ((@($result.ids | Sort-Object) -join ',') -cne 'a,b' -or ($result.pageSizes -join ',') -cne '2,0' -or $sim.actions -ne 1) {
        throw 'Matches followed by a valid empty terminal page must finish with the earlier matches.'
    }
    $result = Run @((Page @() $continueEmpty (Cursor 50) $true), (Page @() $continueEmpty (Cursor 100) $true),
        (Page @('c') "$lastRows" (Cursor 101) $false)) { Exact-AllIds }
    if ((@($result.ids) -join ',') -cne 'c' -or ($result.pageSizes -join ',') -cne '0,0,1' -or $sim.actions -ne 2) {
        throw 'Consecutive empty loaded pages must be followed by their advanced cursors.'
    }
    $result = Run @((Page @('a') "$continueRows Only the first 50 file-access rules are shown." (Cursor 50) $true),
        (Page @('b') 'Only the first 50 file-access rules are shown.' (Cursor 52) $false)) { Exact-AllIds }
    if ((@($result.ids | Sort-Object) -join ',') -cne 'a,b') { throw 'The file-access overflow note must not hide the page continuation.' }
    $passed.Add('Deterministic paging follows empty pages before matches, finishes on a valid empty terminal page and keeps the bounded aggregate')

    Refuse @((Page @('a') $continueRows (Cursor 50) $true), (Page @() $failed (Cursor 50) $false)) { Exact-AllIds } 'advanced store cursor' 'failed next page'
    Refuse @((Page @('a') $continueRows (Cursor 50) $true), (Page @() $continueEmpty (Cursor 52) $true $false)) { Exact-AllIds } 'advanced store cursor' 'pending next page'
    Refuse @((Page @() $failed 'none' $false)) { Exact-AllIds } 'requires a loaded page' 'failed first page'
    Refuse @((Page @('a') $continueRows (Cursor 50) $false)) { Exact-AllIds } 'requires a loaded page' 'continuation status without an enabled Next'
    Refuse @((Page @() $continueEmpty (Cursor 50) $true), (Page @('a') $lastRows (Cursor 50) $false)) { Exact-AllIds } 'advanced store cursor' 'unchanged cursor after Next'
    Refuse @((Page @() $continueEmpty (Cursor 50) $true), (Page @('a') $lastRows 'none' $false)) { Exact-AllIds } 'advanced store cursor' 'unadvanced cursor after Next'
    Refuse @((Page @() $noneFirst 'none' $false)) { Exact-AllIds } 'empty aggregate is not success' 'empty seeded aggregate'
    Refuse @((Page @() $continueEmpty (Cursor 50) $true), (Page @() $lastEmpty (Cursor 52) $false)) { Exact-AllIds } 'empty aggregate is not success' 'empty pages throughout'
    Refuse @((Page @('a') $continueRows (Cursor 50) $true), (Page @('a') $lastRows (Cursor 52) $false)) { Exact-AllIds } 'duplicated an exact ID' 'duplicate across pages'
    Refuse @((Page @(1..51 | ForEach-Object { "id$_" }) $lastRows (Cursor 51) $false)) { Exact-AllIds } 'at most 50 records' 'oversized page'
    Refuse @(1..53 | ForEach-Object { Page @("id$_") $continueRows (Cursor $_) $true }) { Exact-AllIds } '52-page bound' 'unbounded continuation'
    $passed.Add('Deterministic paging rejects failed, pending, inconsistent, unadvanced, duplicate, oversized, unbounded and empty-aggregate sequences')

    Run @((Page @() $continueEmpty (Cursor 50) $true), (Page @('a') $lastRows (Cursor 52) $false)) { Select-Exact 'a' }
    if ($sim.inspected -cne 'a' -or $sim.actions -ne 1) { throw 'Selection must follow an empty page to the later exact ID.' }
    Refuse @((Page @() $continueEmpty (Cursor 50) $true), (Page @('a') $lastRows (Cursor 52) $false)) { Select-Exact 'missing' } 'was not discovered' 'missing exact ID after exhaustion'
    Refuse @((Page @('a') $lastRows (Cursor 50) $false)) { $sim.wrongInspection = $true; Select-Exact 'a' } 'fresh exact ID inspection' 'wrong inspected exact ID'
    Refuse @((Page @() $failed 'none' $false)) { Select-Exact 'a' } 'requires a loaded page' 'failed page during selection'
    $passed.Add('Deterministic selection follows empty pages, rejects a missing ID after exhaustion, a wrong inspected ID and a failed page')

    & {
        $script:summary = ''
        function Exact-Text { param([string] $Name) "Exact inventory query scan bounds, omitted rows and continuation: $script:summary" }
        $script:summary = "Matches in this page: 0; advanced through exact ID: $(Cursor 7); continuation: more"
        if ((Exact-Cursor) -cne (Cursor 7)) { throw 'The page cursor parser must return one lowercase advanced ID.' }
        $script:summary = 'Matches in this page: 0; advanced through exact ID: none; continuation: end'
        if ((Exact-Cursor) -cne 'none') { throw 'The page cursor parser must report an unadvanced page.' }
        foreach ($bad in "advanced through exact ID: $((Cursor 0xabc).ToUpperInvariant());", 'no cursor',
            "advanced through exact ID: $(Cursor 7); advanced through exact ID: $(Cursor 8);") {
            $script:summary = $bad
            $failure = $null
            try { Exact-Cursor | Out-Null } catch { $failure = $_ }
            if ($null -eq $failure) { throw "The page cursor parser accepted malformed summary: $bad" }
        }
        $passed.Add('Page cursor parser accepts one lowercase advanced ID or none and rejects absent, repeated or malformed cursors')
    }

    Run @((Page @() $lastEmpty (Cursor 52) $false)) { Wait-ExactReady }
    Refuse @((Page @() $failed 'none' $false)) { Wait-ExactReady } 'pending or failed reads are not empty pages' 'failed read readiness'
    Refuse @((Page @() "Filters changed. Prior results, selection, history and single/batch confirmations retired. Refresh to validate and read a new exact query." 'none' $false)) { Wait-ExactReady } 'pending or failed reads are not empty pages' 'retired filter readiness'
    $passed.Add('Readiness accepts a loaded empty page and rejects failed or retired reads')
}
Write-ProofJson @{
    schema = 1; status = 'Pass'; tests = @($passed); windowsLaunched = $false; desktopInputSent = $false
    approvalStarted = $false; deadlineUtc = $null
} (Join-Path $OutputDirectory 'contracts.json')
Write-Host "Exact-grant no-launch admission contracts passed: $($passed.Count)."
