[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ProjectPath,
    [Parameter(Mandatory=$true)][string]$LockPath,
    [Parameter(Mandatory=$true)][ValidateSet('EditMode','PlayMode')][string]$TestPlatform,
    [Parameter(Mandatory=$true)][string]$TestFilter,
    [Parameter(Mandatory=$true)][string]$ResultsPath,
    [Parameter(Mandatory=$true)][string]$LogPath,
    [Parameter(Mandatory=$true)][ValidateSet('CompilationFailure','TestFailure','Pass')][string]$ExpectedOutcome,
    [Parameter(Mandatory=$true)][string]$ExpectedFixture,
    [string]$RequiredLogPattern = '',
    [ValidateRange(30,600)][int]$TimeoutSeconds = 180,
    [switch]$EnableGraphics
)

# The delegates make this exact ownership transition testable without starting
# Unity or any other process. Every observation has a finite duration.
function Invoke-DvOwnedUnityWait {
    param(
        [Parameter(Mandatory=$true)][scriptblock]$WaitForExit,
        [Parameter(Mandatory=$true)][scriptblock]$KillTree,
        [Parameter(Mandatory=$true)][ValidateRange(1,600000)][int]$TimeoutMilliseconds,
        [ValidateRange(1,30000)][int]$GraceMilliseconds = 5000
    )

    try { $initialTerminal = [bool](& $WaitForExit $TimeoutMilliseconds) }
    catch {
        return [pscustomobject]@{ State = 'UNKNOWN'; Reason = 'INITIAL_WAIT_ERROR'; KillAttempts = 0 }
    }
    if ($initialTerminal) {
        return [pscustomobject]@{ State = 'NORMAL_TERMINAL'; Reason = 'DIRECT_EXIT'; KillAttempts = 0 }
    }

    # This is the only kill attempt, scoped to the Process object started below.
    $killError = $null
    try { & $KillTree }
    catch { $killError = $_.Exception.Message }
    try { $lateTerminal = [bool](& $WaitForExit $GraceMilliseconds) }
    catch {
        return [pscustomobject]@{ State = 'UNKNOWN'; Reason = 'POST_KILL_WAIT_ERROR'; KillAttempts = 1 }
    }
    if ($lateTerminal) {
        return [pscustomobject]@{ State = 'TIMEOUT_TERMINAL'; Reason = $(if ($null -eq $killError) { 'KILL_OBSERVED' } else { 'KILL_ERROR_BUT_EXIT_OBSERVED' }); KillAttempts = 1 }
    }
    return [pscustomobject]@{ State = 'UNKNOWN'; Reason = $(if ($null -eq $killError) { 'GRACE_EXPIRED' } else { 'KILL_ERROR_AND_GRACE_EXPIRED' }); KillAttempts = 1 }
}

# UNKNOWN retains this shell and the original Process reference. It never
# disposes, retries, relaunches, or kills by PID/name while exit is unconfirmed.
function Wait-DvOwnedUnityCustody {
    param(
        [Parameter(Mandatory=$true)][scriptblock]$WaitForExit,
        [scriptblock]$Pace = { Start-Sleep -Milliseconds 1000 },
        [ValidateRange(1,30000)][int]$SliceMilliseconds = 1000
    )
    $observations = 0
    while ($true) {
        try { if ([bool](& $WaitForExit $SliceMilliseconds)) { return $observations + 1 } }
        catch { if ($observations -eq 0 -or ($observations % 60) -eq 0) { Write-Warning 'Owned Unity exit observation failed; custody retained.' } }
        $observations++
        & $Pace
    }
}

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $PSCommandPath
$modulePath = Join-Path $scriptRoot 'chalk-duel\ChalkDuelBuildTools.psm1'
Import-Module -Name $modulePath -Force

$resolvedProject = (Resolve-Path -LiteralPath $ProjectPath).Path
$resolvedLock = (Resolve-Path -LiteralPath $LockPath).Path
$resolvedResults = [IO.Path]::GetFullPath($ResultsPath)
$resolvedLog = [IO.Path]::GetFullPath($LogPath)
if (Test-Path -LiteralPath $resolvedResults) { throw "Fresh Unity results path required: $resolvedResults" }
if (Test-Path -LiteralPath $resolvedLog) { throw "Fresh Unity log path required: $resolvedLog" }
New-Item -ItemType Directory -Path (Split-Path -Parent $resolvedResults),(Split-Path -Parent $resolvedLog) -Force | Out-Null

$lock = Get-Content -LiteralPath $resolvedLock -Raw | ConvertFrom-Json
$unityPath = [string]$lock.unity.editor.path
$expectedProduct = "$($lock.unity.editor.version)_$($lock.unity.editor.changeset)"
if (-not (Test-Path -LiteralPath $unityPath -PathType Leaf)) { throw "Unity executable is missing: $unityPath" }
$actualProduct = (Get-Item -LiteralPath $unityPath).VersionInfo.ProductVersion
if ($actualProduct -ne $expectedProduct) { throw "Unity ProductVersion mismatch: expected $expectedProduct actual $actualProduct" }
$otherUnity = @(Get-Process -Name Unity -ErrorAction SilentlyContinue)
if ($otherUnity.Count -gt 0) { throw "Another Unity process is already running; refusing to terminate or overlap PIDs $($otherUnity.Id -join ',')." }

$arguments = @(
    '-batchmode',
    '-nographics',
    '-projectPath', $resolvedProject,
    '-runTests',
    '-testPlatform', $TestPlatform,
    '-testFilter', $TestFilter,
    '-testResults', $resolvedResults,
    '-logFile', $resolvedLog
)
if ($EnableGraphics) {
    if ($arguments[1] -cne '-nographics') { throw 'Built-in graphics flag position drift.' }
    $arguments = @($arguments[0]) + @($arguments[2..($arguments.Count - 1)])
}
$startInfo = [Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName = $unityPath
$startInfo.UseShellExecute = $false
$startInfo.CreateNoWindow = $true
foreach ($argument in $arguments) { $startInfo.ArgumentList.Add($argument) }

$started = [DateTime]::UtcNow
$process = [Diagnostics.Process]::Start($startInfo)
$terminalConfirmed = $false
try {
    $ownedWait = { param([int]$milliseconds) $process.WaitForExit($milliseconds) }.GetNewClosure()
    $ownedKill = { $process.Kill($true) }.GetNewClosure()
    $observation = Invoke-DvOwnedUnityWait -WaitForExit $ownedWait -KillTree $ownedKill `
        -TimeoutMilliseconds ($TimeoutSeconds * 1000)
    if ($observation.State -eq 'UNKNOWN') {
        Write-Warning "Owned Unity outcome UNKNOWN ($($observation.Reason)); retaining shell, Process, and log until direct terminal observation."
        $null = Wait-DvOwnedUnityCustody -WaitForExit $ownedWait
        $terminalConfirmed = $true
        $exitCode = $process.ExitCode
        throw "Owned Unity exit was eventually observed after UNKNOWN ($($observation.Reason)); result cannot be PASS. Exit $exitCode."
    }
    $terminalConfirmed = $true
    $exitCode = $process.ExitCode
    if ($observation.State -eq 'TIMEOUT_TERMINAL') {
        throw "Unity test timed out after $TimeoutSeconds seconds; same owned process exited ($($observation.Reason)), exit $exitCode."
    }
}
finally {
    if ($terminalConfirmed) { $process.Dispose() }
}

$outcome = Assert-DvUnityOutcome -ExpectedOutcome $ExpectedOutcome -ProcessExitCode $exitCode `
    -StartedAtUtc $started -ResultsPath $resolvedResults -LogPath $resolvedLog `
    -ExpectedFixture $ExpectedFixture -RequiredLogPattern $RequiredLogPattern
$finished = [DateTime]::UtcNow
$summary = [ordered]@{
    schema_version = 1
    state = 'verified'
    expected_outcome = $ExpectedOutcome
    test_platform = $TestPlatform
    test_filter = $TestFilter
    expected_fixture = $ExpectedFixture
    unity_path = $unityPath
    unity_product_version = $actualProduct
    process_exit_code = $exitCode
    started_at_utc = $started.ToString('O')
    finished_at_utc = $finished.ToString('O')
    results_path = $resolvedResults
    log_path = $resolvedLog
    total = $outcome.Total
    passed = $outcome.Passed
    failed = $outcome.Failed
    skipped = $outcome.Skipped
    result = $outcome.Outcome
}
$summaryPath = if (Test-Path -LiteralPath $resolvedResults) {
    [IO.Path]::ChangeExtension($resolvedResults, '.summary.json')
} else {
    [IO.Path]::ChangeExtension($resolvedLog, '.summary.json')
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $summaryPath -Encoding utf8
$summary | ConvertTo-Json -Depth 5
