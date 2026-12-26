[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $PSCommandPath
$repoRoot = (Resolve-Path (Join-Path $scriptRoot '..\..')).Path
$modulePath = Join-Path $scriptRoot 'ChalkDuelBuildTools.psm1'
Import-Module -Name $modulePath -Force

$fixtureRoot = Join-Path $repoRoot ("builds\DV-T011-CORE\script-tests\xml-validator-{0}-{1}" -f $PID, [DateTime]::UtcNow.Ticks)
New-Item -ItemType Directory -Path $fixtureRoot -Force | Out-Null
$passed = 0
$failed = 0

function Run-Check {
    param([string]$Name, [scriptblock]$Body)
    try {
        & $Body
        $script:passed++
        Write-Output "PASS $Name"
    }
    catch {
        $script:failed++
        Write-Output "FAIL $Name`: $($_.Exception.Message)"
    }
}

function Write-TestXml {
    param(
        [string]$Path,
        [string]$Fixture,
        [int]$Total,
        [int]$Passed,
        [int]$Failed,
        [int]$Skipped
    )
    $result = if ($Failed -eq 0) { 'Passed' } else { 'Failed' }
    $cases = [Collections.Generic.List[string]]::new()
    for ($index = 0; $index -lt $Passed; $index++) {
        $cases.Add(('    <test-case name="Passed{0}" fullname="{1}.Passed{0}" result="Passed" />' -f $index, $Fixture))
    }
    for ($index = 0; $index -lt $Failed; $index++) {
        $cases.Add(('    <test-case name="Failed{0}" fullname="{1}.Failed{0}" result="Failed" />' -f $index, $Fixture))
    }
    for ($index = 0; $index -lt $Skipped; $index++) {
        $cases.Add(('    <test-case name="Skipped{0}" fullname="{1}.Skipped{0}" result="Skipped" />' -f $index, $Fixture))
    }
    $caseXml = $cases -join "`n"
    $xml = @"
<?xml version="1.0" encoding="utf-8"?>
<test-run result="$result" total="$Total" passed="$Passed" failed="$Failed" skipped="$Skipped" inconclusive="0">
  <test-suite type="TestFixture" name="Fixture" fullname="$Fixture" result="$result" total="$Total" passed="$Passed" failed="$Failed" skipped="$Skipped" inconclusive="0">
$caseXml
  </test-suite>
</test-run>
"@
    Set-Content -LiteralPath $Path -Value $xml -Encoding utf8
}

function Expect-Throws {
    param([scriptblock]$Body, [string]$Pattern)
    try { & $Body }
    catch {
        if ($_.Exception.Message -notmatch $Pattern) {
            throw "Expected error /$Pattern/, got: $($_.Exception.Message)"
        }
        return
    }
    throw "Expected error /$Pattern/"
}

$fixture = 'Dvoroviki.Arenas.ChalkDuel.Tests.Editor.SampleFixture'

Run-Check 'Pass accepts fresh nonempty exact fixture' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'pass.xml'
    $log = Join-Path $fixtureRoot 'pass.log'
    Write-TestXml $xml $fixture 1 1 0 0
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    $result = Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
        -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    if ($result.Total -ne 1 -or $result.Passed -ne 1) { throw 'Unexpected pass counts.' }
}

Run-Check 'TestFailure requires a fresh failing fixture' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'test-failure.xml'
    $log = Join-Path $fixtureRoot 'test-failure.log'
    Write-TestXml $xml $fixture 1 0 1 0
    Set-Content -LiteralPath $log -Value 'assertion failed' -Encoding utf8
    $result = Assert-DvUnityOutcome -ExpectedOutcome TestFailure -ProcessExitCode 2 -StartedAtUtc $started `
        -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    if ($result.Failed -ne 1 -or $result.FixtureFailed -ne 1) { throw 'Expected one failed test in the expected fixture.' }
}

Run-Check 'TestFailure rejects a passing expected fixture with a foreign failure' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'foreign-test-failure.xml'
    $log = Join-Path $fixtureRoot 'foreign-test-failure.log'
    Set-Content -LiteralPath $xml -Value @"
<?xml version="1.0" encoding="utf-8"?>
<test-run result="Failed(Child)" total="2" passed="1" failed="1" skipped="0" inconclusive="0">
  <test-suite type="TestFixture" name="Expected" fullname="$fixture" result="Passed" total="1" passed="1" failed="0" skipped="0" inconclusive="0">
    <test-case name="Pass" fullname="$fixture.Pass" result="Passed" />
  </test-suite>
  <test-suite type="TestFixture" name="Foreign" fullname="Different.Fixture" result="Failed" total="1" passed="0" failed="1" skipped="0" inconclusive="0">
    <test-case name="Fail" fullname="Different.Fixture.Fail" result="Failed" />
  </test-suite>
</test-run>
"@ -Encoding utf8
    Set-Content -LiteralPath $log -Value 'foreign assertion failed' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome TestFailure -ProcessExitCode 2 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'expected fixture.*failed|fixture failed'
}

Run-Check 'CompilationFailure accepts only the required fresh compiler marker' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'compile-missing.xml'
    $log = Join-Path $fixtureRoot 'compile.log'
    Set-Content -LiteralPath $log -Value 'error CS0246 ChalkDuelTrainingSession was not found' -Encoding utf8
    $result = Assert-DvUnityOutcome -ExpectedOutcome CompilationFailure -ProcessExitCode 1 -StartedAtUtc $started `
        -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern 'CS0246.*ChalkDuelTrainingSession'
    if ($result.Outcome -ne 'CompilationFailure') { throw 'Compilation failure was not classified.' }
}

Run-Check 'CompilationFailure rejects an unrelated compiler error' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'compile-random.xml'
    $log = Join-Path $fixtureRoot 'compile-random.log'
    Set-Content -LiteralPath $log -Value 'error CS1002 semicolon expected' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome CompilationFailure -ProcessExitCode 1 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern 'CS0246.*ChalkDuelTrainingSession'
    } 'required compilation marker'
}

Run-Check 'CompilationFailure rejects a license failure even when text also matches' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'compile-license.xml'
    $log = Join-Path $fixtureRoot 'compile-license.log'
    Set-Content -LiteralPath $log -Value "No valid Unity Editor license found`nerror CS0246 ChalkDuelTrainingSession" -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome CompilationFailure -ProcessExitCode 1 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern 'CS0246.*ChalkDuelTrainingSession'
    } 'license failure'
}

Run-Check 'Pass rejects stale XML' {
    $started = [DateTime]::UtcNow
    $xml = Join-Path $fixtureRoot 'stale.xml'
    $log = Join-Path $fixtureRoot 'stale.log'
    Write-TestXml $xml $fixture 1 1 0 0
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    [IO.File]::SetLastWriteTimeUtc($xml, $started.AddMinutes(-1))
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'not fresh'
}

Run-Check 'Pass rejects an empty test set' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'empty.xml'
    $log = Join-Path $fixtureRoot 'empty.log'
    Write-TestXml $xml $fixture 0 0 0 0
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'nonempty'
}

Run-Check 'Pass rejects declared counters without test cases' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'declared-without-cases.xml'
    $log = Join-Path $fixtureRoot 'declared-without-cases.log'
    Set-Content -LiteralPath $xml -Value @"
<?xml version="1.0" encoding="utf-8"?>
<test-run result="Passed" total="1" passed="1" failed="0" skipped="0" inconclusive="0">
  <test-suite type="TestFixture" name="Fixture" fullname="$fixture" result="Passed" total="1" passed="1" failed="0" skipped="0" inconclusive="0" />
</test-run>
"@ -Encoding utf8
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'expected fixture.*nonempty|test-case'
}

Run-Check 'Pass rejects an empty expected fixture beside a passing foreign fixture' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'empty-expected-fixture.xml'
    $log = Join-Path $fixtureRoot 'empty-expected-fixture.log'
    Set-Content -LiteralPath $xml -Value @"
<?xml version="1.0" encoding="utf-8"?>
<test-run result="Passed" total="1" passed="1" failed="0" skipped="0" inconclusive="0">
  <test-suite type="TestFixture" name="Expected" fullname="$fixture" result="Passed" total="0" passed="0" failed="0" skipped="0" inconclusive="0" />
  <test-suite type="TestFixture" name="Foreign" fullname="Different.Fixture" result="Passed" total="1" passed="1" failed="0" skipped="0" inconclusive="0">
    <test-case name="Pass" fullname="Different.Fixture.Pass" result="Passed" />
  </test-suite>
</test-run>
"@ -Encoding utf8
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'expected fixture.*nonempty|test-case'
}

Run-Check 'Pass rejects root counters inconsistent with test cases' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'inconsistent-root.xml'
    $log = Join-Path $fixtureRoot 'inconsistent-root.log'
    Set-Content -LiteralPath $xml -Value @"
<?xml version="1.0" encoding="utf-8"?>
<test-run result="Passed" total="2" passed="2" failed="0" skipped="0" inconclusive="0">
  <test-suite type="TestFixture" name="Fixture" fullname="$fixture" result="Passed" total="1" passed="1" failed="0" skipped="0" inconclusive="0">
    <test-case name="Pass" fullname="$fixture.Pass" result="Passed" />
  </test-suite>
</test-run>
"@ -Encoding utf8
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'root counters|test-case'
}

Run-Check 'Pass rejects a different fixture' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'wrong-fixture.xml'
    $log = Join-Path $fixtureRoot 'wrong-fixture.log'
    Write-TestXml $xml 'Different.Fixture' 1 1 0 0
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'expected fixture'
}

Run-Check 'Pass rejects failed tests' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'failed.xml'
    $log = Join-Path $fixtureRoot 'failed.log'
    Write-TestXml $xml $fixture 1 0 1 0
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'failed=0'
}

Run-Check 'Pass rejects skipped tests' {
    $started = [DateTime]::UtcNow.AddSeconds(-1)
    $xml = Join-Path $fixtureRoot 'skipped.xml'
    $log = Join-Path $fixtureRoot 'skipped.log'
    Write-TestXml $xml $fixture 1 0 0 1
    Set-Content -LiteralPath $log -Value 'completed' -Encoding utf8
    Expect-Throws {
        Assert-DvUnityOutcome -ExpectedOutcome Pass -ProcessExitCode 0 -StartedAtUtc $started `
            -ResultsPath $xml -LogPath $log -ExpectedFixture $fixture -RequiredLogPattern ''
    } 'skipped=0'
}

Write-Output "passed=$passed failed=$failed"
if ($failed -ne 0) { exit 1 }
