[CmdletBinding()]
param([string]$CaseFilter = '')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $PSCommandPath
$repoRoot = (Resolve-Path (Join-Path $scriptRoot '..\..')).Path
$prepareSource = Join-Path $repoRoot 'build-scripts\prepare-chalk-duel-model.ps1'
$moduleSource = Join-Path $scriptRoot 'ChalkDuelBuildTools.psm1'
if (-not (Test-Path -LiteralPath $prepareSource -PathType Leaf)) { throw "Missing preparer: $prepareSource" }
if (-not (Test-Path -LiteralPath $moduleSource -PathType Leaf)) { throw "Missing module: $moduleSource" }

$fixtureRoot = Join-Path $repoRoot ("builds\DV-T011\guards-{0}-{1}" -f $PID, [DateTime]::UtcNow.Ticks)
New-Item -ItemType Directory -Path $fixtureRoot -Force | Out-Null
$passed = 0
$failed = 0
$selected = 0
$executed = 0
$nativeFixtureGitRunner = {
    param([string]$WorkingDirectory, [string[]]$Arguments)
    $output = @(& git -C $WorkingDirectory @Arguments 2>&1)
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($output -join "`n") }
}

function Run-Check {
    param([string]$Name, [scriptblock]$Body)
    if ($CaseFilter -and $Name -notmatch $CaseFilter) { return }
    $script:selected++
    try {
        $script:executed++
        & $Body
        $script:passed++
        Write-Output "PASS $Name"
    }
    catch {
        $script:failed++
        Write-Output "FAIL $Name`: $($_.Exception.Message)"
    }
}

function Invoke-FixtureGitChecked {
    param(
        [Parameter(Mandatory=$true)][string]$Root,
        [Parameter(Mandatory=$true)][string[]]$Arguments,
        [Parameter(Mandatory=$true)][scriptblock]$GitRunner
    )
    $result = & $GitRunner $Root $Arguments
    if ($null -eq $result -or $null -eq $result.ExitCode) {
        throw "Git fixture runner returned no exit code for: $($Arguments -join ' ')"
    }
    if ([int]$result.ExitCode -ne 0) {
        throw "Git fixture command failed: git -C $Root $($Arguments -join ' ') (exit $($result.ExitCode)): $($result.Output)"
    }
    return ([string]$result.Output).Trim()
}

function Initialize-FixtureRepository {
    param(
        [Parameter(Mandatory=$true)][string]$Root,
        [scriptblock]$GitRunner = $nativeFixtureGitRunner
    )
    Invoke-FixtureGitChecked -Root $Root -Arguments @('init','--quiet') -GitRunner $GitRunner | Out-Null
    $ownGit = Join-Path $Root '.git'
    if (-not (Test-Path -LiteralPath $ownGit)) {
        throw "Fixture git init did not create its own .git: $ownGit"
    }
    $topLevel = Invoke-FixtureGitChecked -Root $Root -Arguments @('rev-parse','--show-toplevel') -GitRunner $GitRunner
    $canonicalRoot = [IO.Path]::GetFullPath($Root).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $canonicalTopLevel = [IO.Path]::GetFullPath($topLevel).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    if (-not [string]::Equals($canonicalTopLevel, $canonicalRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Fixture Git canonical top level mismatch: expected=$canonicalRoot actual=$canonicalTopLevel"
    }
    Invoke-FixtureGitChecked -Root $Root -Arguments @('config','core.autocrlf','false') -GitRunner $GitRunner | Out-Null
    Invoke-FixtureGitChecked -Root $Root -Arguments @('config','user.email','dv-q008-fixture@example.invalid') -GitRunner $GitRunner | Out-Null
    Invoke-FixtureGitChecked -Root $Root -Arguments @('config','user.name','DV-Q008 Fixture') -GitRunner $GitRunner | Out-Null
    Invoke-FixtureGitChecked -Root $Root -Arguments @('add','--all') -GitRunner $GitRunner | Out-Null
    Invoke-FixtureGitChecked -Root $Root -Arguments @('commit','--quiet','-m','fixture') -GitRunner $GitRunner | Out-Null
}

function New-CheckoutFixture {
    param([string]$Name, [switch]$WithoutGit)
    $root = Join-Path $fixtureRoot $Name
    foreach ($relative in @(
        'domain\ChalkDuel',
        'build-scripts\chalk-duel',
        'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    )) {
        New-Item -ItemType Directory -Path (Join-Path $root $relative) -Force | Out-Null
    }
    foreach ($file in @('Contracts.cs','Game.cs','Replay.cs','TeachingBot.cs','ChalkDuel.csproj')) {
        Copy-Item -LiteralPath (Join-Path $repoRoot "domain\ChalkDuel\$file") -Destination (Join-Path $root "domain\ChalkDuel\$file")
    }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'domain\global.json') -Destination (Join-Path $root 'domain\global.json')
    Copy-Item -LiteralPath (Join-Path $repoRoot 'domain\NuGet.Config') -Destination (Join-Path $root 'domain\NuGet.Config')
    Copy-Item -LiteralPath (Join-Path $repoRoot 'domain\.gitignore') -Destination (Join-Path $root 'domain\.gitignore')
    Copy-Item -LiteralPath (Join-Path $repoRoot '.gitignore') -Destination (Join-Path $root '.gitignore')
    Copy-Item -LiteralPath $prepareSource -Destination (Join-Path $root 'build-scripts\prepare-chalk-duel-model.ps1')
    Copy-Item -LiteralPath $moduleSource -Destination (Join-Path $root 'build-scripts\chalk-duel\ChalkDuelBuildTools.psm1')
    Copy-Item -LiteralPath (Join-Path $repoRoot 'build-scripts\build-smoke.ps1') -Destination (Join-Path $root 'build-scripts\build-smoke.ps1')
    Copy-Item -LiteralPath (Join-Path $repoRoot 'toolchain-lock.json') -Destination (Join-Path $root 'toolchain-lock.json')
    New-Item -ItemType Directory -Path (Join-Path $root 'client\Packages'),(Join-Path $root 'client\ProjectSettings') -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $root 'client\Packages\manifest.json') -Value '{}' -Encoding utf8
    Set-Content -LiteralPath (Join-Path $root 'client\Packages\packages-lock.json') -Value '{}' -Encoding utf8
    Set-Content -LiteralPath (Join-Path $root 'client\ProjectSettings\ProjectVersion.txt') -Value 'fixture' -Encoding utf8
    Set-Content -LiteralPath (Join-Path $root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model\.gitignore') `
        -Value @('ChalkDuel.dll','ChalkDuel.dll.meta','ChalkDuel.pdb','ChalkDuel.pdb.meta','ChalkDuel.model-build.json','ChalkDuel.model-build.json.meta') -Encoding utf8
    if (-not $WithoutGit) {
        Initialize-FixtureRepository -Root $root
    }
    return $root
}

function Invoke-Prepare {
    param(
        [string]$Root,
        [string]$Revision,
        [string]$ModelTree,
        [string]$OutputDirectory,
        [switch]$VerifiedArchive,
        [switch]$Materialize
    )
    $script = Join-Path $Root 'build-scripts\prepare-chalk-duel-model.ps1'
    $arguments = @('-NoProfile','-File',$script)
    if ($VerifiedArchive) { $arguments += '-VerifiedArchive' } else { $arguments += '-Checkout' }
    $arguments += @('-SourceRoot',$Root,'-Revision',$Revision,'-ModelTree',$ModelTree,'-OutputDirectory',$OutputDirectory)
    if (-not $Materialize) { $arguments += '-VerifySourceOnly' }
    $output = @(& pwsh @arguments 2>&1)
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($output -join "`n") }
}

function Invoke-WrapperSourceOnly {
    param([string]$Root, [string]$Revision, [string]$Profile, [string]$Name)
    $outputRoot = Join-Path $fixtureRoot ("wrapper-$Name")
    New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
    $script = Join-Path $Root 'build-scripts\build-smoke.ps1'
    $archive = Join-Path $outputRoot 'source.tar'
    $apk = Join-Path $outputRoot 'source.apk'
    $output = @(& pwsh -NoProfile -File $script -BuildProfile $Profile -SourceArchivePath $archive -RepositoryPath $Root -OutputPath $apk -Revision $Revision -RunId $Name -LockPath (Join-Path $Root 'toolchain-lock.json') -VerifySourceOnly 2>&1)
    return [pscustomobject]@{ ExitCode=$LASTEXITCODE; Output=($output -join "`n"); OutputRoot=$outputRoot }
}

function Assert-FailedWithoutOutput {
    param([object]$Result, [string]$OutputDirectory, [string]$Pattern)
    if ($Result.ExitCode -eq 0) { throw 'Expected preparer failure.' }
    if ($Result.Output -notmatch $Pattern) { throw "Expected /$Pattern/, got: $($Result.Output)" }
    if (Test-Path -LiteralPath (Join-Path $OutputDirectory 'ChalkDuel.dll')) { throw 'Failure wrote DLL.' }
    if (Test-Path -LiteralPath (Join-Path $OutputDirectory 'ChalkDuel.model-build.json')) { throw 'Failure wrote manifest.' }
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

Run-Check 'Failed git init stops before repository mutations' {
    $calls = [Collections.Generic.List[string]]::new()
    $runner = {
        param([string]$WorkingDirectory, [string[]]$Arguments)
        $calls.Add($Arguments -join ' ')
        return [pscustomobject]@{ ExitCode = 37; Output = 'simulated init failure' }
    }.GetNewClosure()
    $root = Join-Path $fixtureRoot 'init-failure'
    New-Item -ItemType Directory -Path $root -Force | Out-Null
    Expect-Throws {
        Initialize-FixtureRepository -Root $root -GitRunner $runner
    } 'Git fixture command failed.*init.*37|Initialize-FixtureRepository'
    if ($calls.Count -ne 1 -or $calls[0] -ne 'init --quiet') {
        throw "Commands continued after failed init: $($calls -join '; ')"
    }
}

Run-Check 'Successful init without an owned git directory stops before config' {
    $calls = [Collections.Generic.List[string]]::new()
    $runner = {
        param([string]$WorkingDirectory, [string[]]$Arguments)
        $calls.Add($Arguments -join ' ')
        return [pscustomobject]@{ ExitCode = 0; Output = '' }
    }.GetNewClosure()
    $root = Join-Path $fixtureRoot 'missing-own-git'
    New-Item -ItemType Directory -Path $root -Force | Out-Null
    Expect-Throws {
        Initialize-FixtureRepository -Root $root -GitRunner $runner
    } 'own .git|Initialize-FixtureRepository'
    if ($calls.Count -ne 1 -or $calls[0] -ne 'init --quiet') {
        throw "Commands continued without an owned .git: $($calls -join '; ')"
    }
}

Run-Check 'Wrong canonical fixture top level stops before config' {
    $calls = [Collections.Generic.List[string]]::new()
    $runner = {
        param([string]$WorkingDirectory, [string[]]$Arguments)
        $calls.Add($Arguments -join ' ')
        if ($Arguments[0] -eq 'init') {
            New-Item -ItemType Directory -Path (Join-Path $WorkingDirectory '.git') -Force | Out-Null
            return [pscustomobject]@{ ExitCode = 0; Output = '' }
        }
        if (($Arguments -join ' ') -eq 'rev-parse --show-toplevel') {
            return [pscustomobject]@{ ExitCode = 0; Output = (Split-Path -Parent $WorkingDirectory) }
        }
        return [pscustomobject]@{ ExitCode = 0; Output = '' }
    }.GetNewClosure()
    $root = Join-Path $fixtureRoot 'wrong-own-root'
    New-Item -ItemType Directory -Path $root -Force | Out-Null
    Expect-Throws {
        Initialize-FixtureRepository -Root $root -GitRunner $runner
    } 'canonical top level|Initialize-FixtureRepository'
    if (($calls -join '|') -ne 'init --quiet|rev-parse --show-toplevel') {
        throw "Commands continued after top-level mismatch: $($calls -join '; ')"
    }
}

Run-Check 'Clean checkout source verification succeeds without generated output' {
    $root = New-CheckoutFixture 'clean'
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $tree = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse',"${revision}:domain/ChalkDuel") -GitRunner $nativeFixtureGitRunner
    $output = Join-Path $root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    $result = Invoke-Prepare $root $revision $tree $output
    if ($result.ExitCode -ne 0) { throw $result.Output }
    if ($result.Output -notmatch '"state"\s*:\s*"verified"') { throw 'Verification JSON missing.' }
    if (Test-Path -LiteralPath (Join-Path $output 'ChalkDuel.dll')) { throw 'VerifySourceOnly wrote DLL.' }
}

Run-Check 'Clean checkout materialization builds the exact generated plugin' {
    $root = New-CheckoutFixture 'materialize'
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $tree = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse',"${revision}:domain/ChalkDuel") -GitRunner $nativeFixtureGitRunner
    $output = Join-Path $root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    & dotnet restore (Join-Path $root 'domain\ChalkDuel\ChalkDuel.csproj') --configfile (Join-Path $root 'domain\NuGet.Config') | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Fixture prebuild restore failed.' }
    & dotnet build (Join-Path $root 'domain\ChalkDuel\ChalkDuel.csproj') -c Release --no-restore | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Fixture prebuild failed.' }
    $result = Invoke-Prepare $root $revision $tree $output -Materialize
    if ($result.ExitCode -ne 0) { throw $result.Output }
    foreach ($name in @('ChalkDuel.dll','ChalkDuel.dll.meta','ChalkDuel.pdb','ChalkDuel.model-build.json')) {
        if (-not (Test-Path -LiteralPath (Join-Path $output $name) -PathType Leaf)) { throw "Missing generated $name" }
    }
    $manifest = Get-Content -LiteralPath (Join-Path $output 'ChalkDuel.model-build.json') -Raw | ConvertFrom-Json
    if ($manifest.revision -ne $revision -or $manifest.model_tree -ne $tree) { throw 'Generated manifest source mismatch.' }
    $actualDllHash = (Get-FileHash -LiteralPath (Join-Path $output 'ChalkDuel.dll') -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($manifest.dll_sha256 -ne $actualDllHash) { throw 'Generated DLL SHA mismatch.' }
    $fixtureStatus = Invoke-FixtureGitChecked -Root $root -Arguments @('status','--porcelain','--untracked-files=all') -GitRunner $nativeFixtureGitRunner
    if (-not [string]::IsNullOrWhiteSpace($fixtureStatus)) { throw "Generated files broke the clean gate: $fixtureStatus" }
}

Run-Check 'Wrong revision is rejected before output' {
    $root = New-CheckoutFixture 'wrong-revision'
    $revision = '1111111111111111111111111111111111111111'
    $tree = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD:domain/ChalkDuel') -GitRunner $nativeFixtureGitRunner
    $output = Join-Path $root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    Assert-FailedWithoutOutput (Invoke-Prepare $root $revision $tree $output) $output 'revision|HEAD'
}

Run-Check 'Wrong model tree is rejected before output' {
    $root = New-CheckoutFixture 'wrong-tree'
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $output = Join-Path $root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    Assert-FailedWithoutOutput (Invoke-Prepare $root $revision ('2' * 40) $output) $output 'model tree'
}

Run-Check 'Dirty canonical source is rejected before output' {
    $root = New-CheckoutFixture 'dirty'
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $tree = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse',"${revision}:domain/ChalkDuel") -GitRunner $nativeFixtureGitRunner
    Add-Content -LiteralPath (Join-Path $root 'domain\ChalkDuel\Game.cs') -Value '// dirty'
    $output = Join-Path $root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    Assert-FailedWithoutOutput (Invoke-Prepare $root $revision $tree $output) $output 'dirty|clean'
}

Run-Check 'Output outside the owned Model directory is rejected' {
    $root = New-CheckoutFixture 'outside-output'
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $tree = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse',"${revision}:domain/ChalkDuel") -GitRunner $nativeFixtureGitRunner
    $output = Join-Path $root 'outside'
    Assert-FailedWithoutOutput (Invoke-Prepare $root $revision $tree $output) $output 'output'
}

Run-Check 'Arbitrary directory without Git evidence is rejected' {
    $root = New-CheckoutFixture 'no-git' -WithoutGit
    $output = Join-Path $root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    $previousCeiling = $env:GIT_CEILING_DIRECTORIES
    try {
        $env:GIT_CEILING_DIRECTORIES = Split-Path -Parent $root
        $result = Invoke-Prepare $root ('1' * 40) ('2' * 40) $output
    }
    finally {
        $env:GIT_CEILING_DIRECTORIES = $previousCeiling
    }
    Assert-FailedWithoutOutput $result $output 'not a git repository'
    if ($result.Output -match 'Import-Module|Output directory must') {
        throw "Non-Git fixture stopped before the Git guard: $($result.Output)"
    }
}

Run-Check 'VerifiedArchive rejects missing evidence before materialization' {
    $root = New-CheckoutFixture 'archive-missing-evidence'
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $tree = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse',"${revision}:domain/ChalkDuel") -GitRunner $nativeFixtureGitRunner
    $output = Join-Path $root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    $script = Join-Path $root 'build-scripts\prepare-chalk-duel-model.ps1'
    $missing = Join-Path $root 'missing-source-evidence.json'
    $result = [pscustomobject]@{
        Output = ((& pwsh -NoProfile -File $script -VerifiedArchive -SourceRoot $root -Revision $revision -ModelTree $tree -SourceEvidencePath $missing -SourceEvidenceSha256 ('0' * 64) -OutputDirectory $output -VerifySourceOnly 2>&1) -join "`n")
        ExitCode = $LASTEXITCODE
    }
    Assert-FailedWithoutOutput $result $output 'Source evidence is missing'
}

Run-Check 'Archive model manifest stays bound to commit A when checkout is B and dirty' {
    $root = New-CheckoutFixture 'archive-a-checkout-b'
    $revisionA = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    Add-Content -LiteralPath (Join-Path $root 'domain\ChalkDuel\Game.cs') -Value '// commit B'
    Invoke-FixtureGitChecked -Root $root -Arguments @('add','domain/ChalkDuel/Game.cs') -GitRunner $nativeFixtureGitRunner | Out-Null
    Invoke-FixtureGitChecked -Root $root -Arguments @('commit','--quiet','-m','B') -GitRunner $nativeFixtureGitRunner | Out-Null
    Add-Content -LiteralPath (Join-Path $root 'domain\ChalkDuel\Game.cs') -Value '// dirty after B'
    $result = Invoke-WrapperSourceOnly $root $revisionA 'ChalkDuel' 'archive-a'
    if ($result.ExitCode -ne 0) { throw $result.Output }
    $attestation = Get-Content -Raw (Join-Path $result.OutputRoot 'source.source-attestation.json') | ConvertFrom-Json
    if ($attestation.revision -ne $revisionA -or $attestation.repository_tree -ne (Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse',"${revisionA}^{tree}") -GitRunner $nativeFixtureGitRunner)) {
        throw 'Archive attestation drifted from commit A.'
    }
}

Run-Check 'Bootstrap archive does not require an absent ChalkDuel tree' {
    $root = New-CheckoutFixture 'bootstrap-without-chalk'
    Remove-Item -LiteralPath (Join-Path $root 'domain\ChalkDuel') -Recurse -Force
    Invoke-FixtureGitChecked -Root $root -Arguments @('add','--all') -GitRunner $nativeFixtureGitRunner | Out-Null
    Invoke-FixtureGitChecked -Root $root -Arguments @('commit','--quiet','-m','remove chalk') -GitRunner $nativeFixtureGitRunner | Out-Null
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $result = Invoke-WrapperSourceOnly $root $revision 'Bootstrap' 'bootstrap-no-chalk'
    if ($result.ExitCode -ne 0) { throw $result.Output }
}

Run-Check 'ChalkDuel fresh-output gate preserves an existing sentinel APK' {
    $root = New-CheckoutFixture 'existing-output'
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $outputRoot = Join-Path $fixtureRoot 'wrapper-existing-output'
    New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
    $apk = Join-Path $outputRoot 'source.apk'
    [byte[]]$sentinel = 17,34,51,68
    [IO.File]::WriteAllBytes($apk, $sentinel)
    $script = Join-Path $root 'build-scripts\build-smoke.ps1'
    $result = @(& pwsh -NoProfile -File $script -BuildProfile ChalkDuel -SourceArchivePath (Join-Path $outputRoot 'source.tar') -RepositoryPath $root -OutputPath $apk -Revision $revision -RunId 'existing-output' -LockPath (Join-Path $root 'toolchain-lock.json') -VerifySourceOnly 2>&1)
    if ($LASTEXITCODE -eq 0 -or ($result -join "`n") -notmatch 'output path must be fresh') { throw 'Existing ChalkDuel output was not rejected.' }
    if (-not [Linq.Enumerable]::SequenceEqual([byte[]]$sentinel, [IO.File]::ReadAllBytes($apk))) { throw 'Fresh-output rejection changed the sentinel APK.' }
}

Run-Check 'Bootstrap checkout rejects a dirty executed helper before sidecars' {
    $root = New-CheckoutFixture 'bootstrap-dirty-helper'
    $revision = Invoke-FixtureGitChecked -Root $root -Arguments @('rev-parse','HEAD') -GitRunner $nativeFixtureGitRunner
    $sentinel = Join-Path $root 'helper-executed.txt'
    Add-Content -LiteralPath (Join-Path $root 'build-scripts\chalk-duel\ChalkDuelBuildTools.psm1') -Value "[IO.File]::WriteAllText('$($sentinel.Replace("'", "''"))', 'executed')"
    $output = Join-Path $fixtureRoot 'bootstrap-dirty-helper.apk'
    $script = Join-Path $root 'build-scripts\build-smoke.ps1'
    $result = @(& pwsh -NoProfile -File $script -ProjectPath (Join-Path $root 'client') -OutputPath $output -Revision $revision -RunId 'bootstrap-dirty-helper' -LockPath (Join-Path $root 'toolchain-lock.json') -VerifySourceOnly 2>&1)
    if ($LASTEXITCODE -eq 0 -or ($result -join "`n") -notmatch 'not clean') { throw 'Dirty Bootstrap helper was accepted.' }
    if (Test-Path -LiteralPath $sentinel) { throw 'Untrusted Bootstrap helper executed before provenance rejection.' }
    if (Test-Path -LiteralPath ([IO.Path]::ChangeExtension($output, '.source-attestation.json'))) { throw 'Dirty Bootstrap helper wrote a source attestation.' }
}

foreach ($profile in @('Bootstrap','ChalkDuel')) {
  foreach ($mode in @('checkout','archive')) {
    Run-Check "$profile $mode wrong supplied lock refuses before output directory creation" {
        $root = New-CheckoutFixture "wrong-lock-$profile-$mode"
        $revision = Invoke-FixtureGitChecked $root @('rev-parse','HEAD') $nativeFixtureGitRunner
        $lockCopy = Join-Path $fixtureRoot "foreign-$profile-$mode-lock.json"
        Copy-Item -LiteralPath (Join-Path $root 'toolchain-lock.json') -Destination $lockCopy
        Add-Content -LiteralPath $lockCopy -Value ' '
        $outputRoot = Join-Path $fixtureRoot "no-output-$profile-$mode"
        $sourceArguments = if ($mode -eq 'checkout') { @('-ProjectPath',(Join-Path $root 'client')) } else { @('-SourceArchivePath',(Join-Path $outputRoot 'source.tar'),'-RepositoryPath',$root) }
        $result = @(& pwsh -NoProfile -File (Join-Path $root 'build-scripts/build-smoke.ps1') -BuildProfile $profile @sourceArguments -OutputPath (Join-Path $outputRoot 'test.apk') -Revision $revision -RunId 'wrong-lock' -LockPath $lockCopy -VerifySourceOnly 2>&1)
        if ($LASTEXITCODE -eq 0 -or ($result -join "`n") -notmatch 'Supplied toolchain lock') { throw "Wrong lock guard: $result" }
        if (Test-Path -LiteralPath $outputRoot) { throw 'Rejected lock created output directory.' }
        if (Test-Path -LiteralPath (Join-Path $root 'builds')) { throw 'Rejected lock began .NET generation.' }
        if (Test-Path -LiteralPath (Join-Path $root 'client/Library')) { throw 'Rejected lock began Unity.' }
    }
  }
}

Run-Check 'Checkout preparer rejects executable helper before its execution sentinel' {
    $root = New-CheckoutFixture 'preparer-helper-sentinel'
    $revision = Invoke-FixtureGitChecked $root @('rev-parse','HEAD') $nativeFixtureGitRunner
    $tree = Invoke-FixtureGitChecked $root @('rev-parse','HEAD:domain/ChalkDuel') $nativeFixtureGitRunner
    $sentinel = Join-Path $root 'helper-executed.txt'
    Add-Content -LiteralPath (Join-Path $root 'build-scripts/chalk-duel/ChalkDuelBuildTools.psm1') -Value "[IO.File]::WriteAllText('$($sentinel.Replace("'", "''"))', 'executed')"
    $output = Join-Path $root 'client/Assets/Dvoroviki/Arenas/ChalkDuel/Model'
    Assert-FailedWithoutOutput (Invoke-Prepare $root $revision $tree $output) $output 'clean before module import'
    if (Test-Path -LiteralPath $sentinel) { throw 'Untrusted preparer helper executed.' }
    if (Test-Path -LiteralPath (Join-Path $root 'builds')) { throw 'Rejected helper began generation.' }
}

Run-Check 'Wrapper copied beneath an unrelated parent git root refuses before helper execution' {
    $root = New-CheckoutFixture 'wrapper-without-owned-git' -WithoutGit
    $revision = Invoke-FixtureGitChecked $repoRoot @('rev-parse','HEAD') $nativeFixtureGitRunner
    $sentinel = Join-Path $root 'helper-executed.txt'
    Add-Content -LiteralPath (Join-Path $root 'build-scripts/chalk-duel/ChalkDuelBuildTools.psm1') -Value "[IO.File]::WriteAllText('$($sentinel.Replace("'", "''"))', 'executed')"
    $outputRoot = Join-Path $fixtureRoot 'no-parent-git-output'
    $result = @(& pwsh -NoProfile -File (Join-Path $root 'build-scripts/build-smoke.ps1') -ProjectPath (Join-Path $root 'client') -OutputPath (Join-Path $outputRoot 'test.apk') -Revision $revision -RunId 'foreign-parent' -LockPath (Join-Path $root 'toolchain-lock.json') -VerifySourceOnly 2>&1)
    if (Test-Path -LiteralPath $sentinel) { throw 'Wrapper imported an ignored helper from a foreign Git root.' }
    if ($LASTEXITCODE -eq 0 -or ($result -join "`n") -notmatch 'executable source root') { throw "Wrong canonical wrapper root guard: $result" }
    if (Test-Path -LiteralPath $outputRoot) { throw 'Foreign wrapper root wrote outputs.' }
}

foreach ($mutation in @('evidence-sha','foreign-root','revision','model-tree','lock','changed','missing','extra','wrapper','preparer','helper')) {
    Run-Check "VerifiedArchive rejects $mutation with no generation or executable sentinel" {
        $root = New-CheckoutFixture "archive-negative-$mutation"
        $revision = Invoke-FixtureGitChecked $root @('rev-parse','HEAD') $nativeFixtureGitRunner
        $tree = Invoke-FixtureGitChecked $root @('rev-parse','HEAD:domain/ChalkDuel') $nativeFixtureGitRunner
        $archive = Invoke-WrapperSourceOnly $root $revision 'ChalkDuel' "negative-$mutation"
        if ($archive.ExitCode -ne 0) { throw "Positive archive fixture failed: $($archive.Output)" }
        $evidencePath = Join-Path $archive.OutputRoot 'source.source-evidence.json'
        $evidence = Get-Content -LiteralPath $evidencePath -Raw | ConvertFrom-Json
        $extraction = [string]$evidence.canonical_extraction_root
        $source = Join-Path $extraction 'domain/ChalkDuel/Game.cs'
        $sentinel = Join-Path $archive.OutputRoot 'untrusted-executed.txt'
        $pattern = 'Source evidence|Extracted input|Extracted source|archive lock'
        switch ($mutation) {
            'foreign-root' { $evidence.canonical_extraction_root = $root }
            'revision' { $evidence.revision = '1' * 40 }
            'model-tree' { $evidence.model_tree = '2' * 40 }
            'lock' { Add-Content -LiteralPath (Join-Path $extraction 'toolchain-lock.json') -Value ' ' }
            'changed' { Add-Content -LiteralPath $source -Value '// altered extracted input' }
            'missing' { Remove-Item -LiteralPath $source }
            'extra' { Set-Content -LiteralPath (Join-Path $extraction 'domain/ChalkDuel/extra.cs') -Value '// extra' }
            'wrapper' { Add-Content -LiteralPath (Join-Path $extraction 'build-scripts/build-smoke.ps1') -Value "[IO.File]::WriteAllText('$($sentinel.Replace("'", "''"))', 'executed')" }
            'preparer' { Add-Content -LiteralPath (Join-Path $extraction 'build-scripts/prepare-chalk-duel-model.ps1') -Value "[IO.File]::WriteAllText('$($sentinel.Replace("'", "''"))', 'executed')" }
            'helper' { Add-Content -LiteralPath (Join-Path $extraction 'build-scripts/chalk-duel/ChalkDuelBuildTools.psm1') -Value "[IO.File]::WriteAllText('$($sentinel.Replace("'", "''"))', 'executed')" }
        }
        $evidence | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $evidencePath -Encoding utf8
        $evidenceHash = (Get-FileHash -LiteralPath $evidencePath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($mutation -eq 'evidence-sha') { $evidenceHash = '0' * 64 }
        $output = Join-Path $extraction 'client/Assets/Dvoroviki/Arenas/ChalkDuel/Model'
        # The caller remains trusted; an extracted script is data until its manifest passes.
        $messages = @(& pwsh -NoProfile -File (Join-Path $root 'build-scripts/prepare-chalk-duel-model.ps1') -VerifiedArchive -SourceRoot $extraction -Revision $revision -ModelTree $tree -OutputDirectory $output -SourceEvidencePath $evidencePath -SourceEvidenceSha256 $evidenceHash -VerifySourceOnly 2>&1)
        Assert-FailedWithoutOutput ([pscustomobject]@{ExitCode=$LASTEXITCODE;Output=($messages -join "`n")}) $output $pattern
        if (Test-Path -LiteralPath $sentinel) { throw 'Unchecked extracted executable ran.' }
        if (Test-Path -LiteralPath (Join-Path $extraction 'builds')) { throw 'Rejected archive began .NET generation.' }
        if (Test-Path -LiteralPath (Join-Path $extraction 'client/Library')) { throw 'Rejected archive began Unity.' }
    }
}

foreach ($mutation in @('wrapper','preparer','helper')) {
    Run-Check "Wrapper extraction rejects tampered $mutation before execution and attestation" {
        $root = New-CheckoutFixture "wrapper-tar-$mutation"
        $revision = Invoke-FixtureGitChecked $root @('rev-parse','HEAD') $nativeFixtureGitRunner
        $outputRoot = Join-Path $fixtureRoot "tar-mutation-$mutation"
        New-Item -ItemType Directory -Path $outputRoot | Out-Null
        $sentinel = Join-Path $outputRoot 'untrusted-executed.txt'
        $realTar = (Get-Command tar -CommandType Application | Select-Object -First 1).Source
        $relative = switch ($mutation) { 'wrapper' { 'build-scripts/build-smoke.ps1' }; 'preparer' { 'build-scripts/prepare-chalk-duel-model.ps1' }; 'helper' { 'build-scripts/chalk-duel/ChalkDuelBuildTools.psm1' } }
        # Fault injection at the actual extraction boundary; all verification code is real.
        function tar {
            & $realTar @args
            if ($LASTEXITCODE -ne 0) { throw 'Fixture extraction failed.' }
            $targetRoot = [string]$args[3]
            Add-Content -LiteralPath (Join-Path $targetRoot $relative) -Value "[IO.File]::WriteAllText('$($sentinel.Replace("'", "''"))', 'executed')"
        }
        try {
            Expect-Throws {
                & (Join-Path $root 'build-scripts/build-smoke.ps1') -BuildProfile ChalkDuel -RepositoryPath $root -SourceArchivePath (Join-Path $outputRoot 'source.tar') -OutputPath (Join-Path $outputRoot 'source.apk') -Revision $revision -RunId 'tamper' -LockPath (Join-Path $root 'toolchain-lock.json') -VerifySourceOnly
            } 'Archive extracted input SHA mismatch'
        }
        finally { Remove-Item -LiteralPath Function:tar }
        if (Test-Path -LiteralPath $sentinel) { throw 'Wrapper ran an unchecked extracted executable.' }
        foreach ($path in @('source.source-attestation.json','source.source-evidence.json','source.unity.log','source.apk','verified-source-tamper/builds','verified-source-tamper/client/Library')) {
            if (Test-Path -LiteralPath (Join-Path $outputRoot $path)) { throw "Rejection wrote $path" }
        }
    }
}

foreach ($ending in @('LF','CRLF')) {
    Run-Check "$ending checkout materialization uses canonical blobs independently of working bytes" {
        $root = New-CheckoutFixture "checkout-endings-$ending"
        Invoke-FixtureGitChecked $root @('config','core.autocrlf','true') $nativeFixtureGitRunner | Out-Null
        Invoke-FixtureGitChecked $root @('add','--renormalize','.') $nativeFixtureGitRunner | Out-Null
        Invoke-FixtureGitChecked $root @('commit','--allow-empty','--quiet','-m','canonical LF') $nativeFixtureGitRunner | Out-Null
        $path = Join-Path $root 'domain/ChalkDuel/Game.cs'
        $lf = [IO.File]::ReadAllText($path).Replace("`r`n", "`n")
        [IO.File]::WriteAllText($path, $(if ($ending -eq 'LF') { $lf } else { $lf.Replace("`n", "`r`n") }), [Text.UTF8Encoding]::new($false))
        Invoke-FixtureGitChecked $root @('add','domain/ChalkDuel/Game.cs') $nativeFixtureGitRunner | Out-Null
        Invoke-FixtureGitChecked $root @('diff','--cached','--exit-code') $nativeFixtureGitRunner | Out-Null
        $revision = Invoke-FixtureGitChecked $root @('rev-parse','HEAD') $nativeFixtureGitRunner
        $tree = Invoke-FixtureGitChecked $root @('rev-parse','HEAD:domain/ChalkDuel') $nativeFixtureGitRunner
        $output = Join-Path $root 'client/Assets/Dvoroviki/Arenas/ChalkDuel/Model'
        $verification = Invoke-Prepare $root $revision $tree $output
        if ($verification.ExitCode -ne 0) { throw $verification.Output }
        if (Test-Path -LiteralPath (Join-Path $root 'builds')) { throw 'Source-only generated .NET inputs.' }
        $result = Invoke-Prepare $root $revision $tree $output -Materialize
        if ($result.ExitCode -ne 0) { throw $result.Output }
        $manifest = Get-Content -LiteralPath (Join-Path $output 'ChalkDuel.model-build.json') -Raw | ConvertFrom-Json
        $entry = $manifest.inputs | Where-Object { $_.path -eq 'domain/ChalkDuel/Game.cs' }
        $materialized = Join-Path $manifest.build_root 'source/domain/ChalkDuel/Game.cs'
        if ((Get-FileHash -LiteralPath $materialized -Algorithm SHA256).Hash.ToLowerInvariant() -ne $entry.sha256) { throw 'Materialized source differs from committed blob.' }
        if ($ending -eq 'CRLF' -and (Get-FileHash -LiteralPath $path).Hash -eq (Get-FileHash -LiteralPath $materialized).Hash) { throw 'Fixture failed to create different checkout bytes.' }
    }
}

Run-Check 'Archive revision A ignores missing working source and changed HEAD B client inputs' {
    $root = New-CheckoutFixture 'archive-missing-working-file'
    $revisionA = Invoke-FixtureGitChecked $root @('rev-parse','HEAD') $nativeFixtureGitRunner
    Add-Content -LiteralPath (Join-Path $root 'client/Packages/manifest.json') -Value ' '
    Invoke-FixtureGitChecked $root @('add','client/Packages/manifest.json') $nativeFixtureGitRunner | Out-Null
    Invoke-FixtureGitChecked $root @('commit','--quiet','-m','B client') $nativeFixtureGitRunner | Out-Null
    Remove-Item -LiteralPath (Join-Path $root 'domain/ChalkDuel/Game.cs')
    $result = Invoke-WrapperSourceOnly $root $revisionA 'ChalkDuel' 'archive-missing'
    if ($result.ExitCode -ne 0) { throw $result.Output }
    $evidence = Get-Content -LiteralPath (Join-Path $result.OutputRoot 'source.source-evidence.json') -Raw | ConvertFrom-Json
    if ($evidence.revision -ne $revisionA -or $evidence.repository_tree -ne (Invoke-FixtureGitChecked $root @('rev-parse',"${revisionA}^{tree}") $nativeFixtureGitRunner)) { throw 'Archive selected checkout B.' }
    if (-not (Test-Path -LiteralPath (Join-Path $evidence.canonical_extraction_root 'domain/ChalkDuel/Game.cs'))) { throw 'Missing working input leaked into archive.' }
}

Run-Check 'Empty CaseFilter refuses success without generating model inputs' {
    $knownRoots = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'builds/DV-T011') -Directory -Filter 'guards-*' | ForEach-Object { $_.FullName })
    $messages = @(& pwsh -NoProfile -File $PSCommandPath -CaseFilter '^__DV_Q010_NO_MATCH__$' 2>&1)
    $code = $LASTEXITCODE
    if ($code -eq 0) { throw 'Empty selected guard suite incorrectly returned success.' }
    if (($messages -join "`n") -notmatch 'selected=0 executed=0' -or ($messages -join "`n") -notmatch '__DV_Q010_NO_MATCH__') { throw 'Empty suite did not report its filter and selected/executed counts.' }
    $createdRoots = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'builds/DV-T011') -Directory -Filter 'guards-*' | Where-Object { $_.FullName -notin $knownRoots })
    foreach ($created in $createdRoots) {
        if (@(Get-ChildItem -LiteralPath $created.FullName -Force).Count -ne 0) { throw 'Empty guard suite created fixture or generation inputs.' }
    }
}

Run-Check 'VerifiedArchive materialization binds the wrapper TAR and source evidence to its generated DLL' {
    $root = New-CheckoutFixture 'arc-mat'
    $revision = Invoke-FixtureGitChecked $root @('rev-parse','HEAD') $nativeFixtureGitRunner
    $tree = Invoke-FixtureGitChecked $root @('rev-parse','HEAD:domain/ChalkDuel') $nativeFixtureGitRunner
    $archive = Invoke-WrapperSourceOnly $root $revision 'ChalkDuel' 'mat'
    if ($archive.ExitCode -ne 0) { throw $archive.Output }
    $evidencePath = Join-Path $archive.OutputRoot 'source.source-evidence.json'
    $evidence = Get-Content -LiteralPath $evidencePath -Raw | ConvertFrom-Json
    $evidenceHash = (Get-FileHash -LiteralPath $evidencePath -Algorithm SHA256).Hash.ToLowerInvariant()
    $extraction = [string]$evidence.canonical_extraction_root
    $output = Join-Path $extraction 'client/Assets/Dvoroviki/Arenas/ChalkDuel/Model'
    $messages = @(& pwsh -NoProfile -File (Join-Path $extraction 'build-scripts/prepare-chalk-duel-model.ps1') -VerifiedArchive -SourceRoot $extraction -Revision $revision -ModelTree $tree -OutputDirectory $output -SourceEvidencePath $evidencePath -SourceEvidenceSha256 $evidenceHash 2>&1)
    if ($LASTEXITCODE -ne 0) { throw ($messages -join "`n") }
    $manifest = Get-Content -LiteralPath (Join-Path $output 'ChalkDuel.model-build.json') -Raw | ConvertFrom-Json
    $dll = Join-Path $output 'ChalkDuel.dll'
    if ($manifest.source_mode -ne 'git_archive' -or $manifest.revision -ne $revision -or $manifest.model_tree -ne $tree -or
        $manifest.repository_tree -ne $evidence.repository_tree -or $manifest.source_evidence_sha256 -ne $evidenceHash -or
        $manifest.archive_sha256 -ne (Get-FileHash -LiteralPath (Join-Path $archive.OutputRoot 'source.tar') -Algorithm SHA256).Hash.ToLowerInvariant() -or
        $manifest.dll_sha256 -ne (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash.ToLowerInvariant() -or
        (Get-Item -LiteralPath $dll).VersionInfo.ProductVersion -ne "1.0.0+$revision" -or
        $manifest.rules_version -ne 'chalk-duel-0.1.0' -or $manifest.bot_policy_version -ne 'teaching-bot-0.1.0') { throw 'Generated archive model lost its source binding.' }
}

foreach ($aliasCase in @('same-repository','foreign-repository','foreign-client-junction')) {
    Run-Check "Checkout alias $aliasCase preserves canonical source binding" {
        $root = New-CheckoutFixture "alias-$aliasCase"
        $foreign = if ($aliasCase -eq 'same-repository') { $null } else { New-CheckoutFixture "alias-target-$aliasCase" }
        $drive = @('R:','S:','T:','U:','V:','W:','X:','Y:','Z:') | Where-Object { -not (Test-Path "$_\") } | Select-Object -First 1
        if (-not $drive) { throw 'No unused drive letter for the isolated alias fixture.' }
        $mappedRoot = if ($aliasCase -eq 'foreign-repository') { $foreign } else { $root }
        $revision = Invoke-FixtureGitChecked $mappedRoot @('rev-parse','HEAD') $nativeFixtureGitRunner
        $outputRoot = Join-Path $fixtureRoot "alias-output-$aliasCase"
        $project = "$drive\client"
        & subst $drive $mappedRoot
        if ($LASTEXITCODE -ne 0) { throw 'Fixture subst failed.' }
        try {
            if ($aliasCase -eq 'foreign-client-junction') {
                $client = Join-Path $root 'client'
                $saved = Join-Path $root 'original-client'
                if (-not $client.StartsWith($fixtureRoot + [IO.Path]::DirectorySeparatorChar)) { throw 'Fixture move escaped its root.' }
                Move-Item -LiteralPath $client -Destination $saved
                New-Item -ItemType Junction -Path $client -Target (Join-Path $foreign 'client') | Out-Null
            }
            $messages = @(& pwsh -NoProfile -File (Join-Path $root 'build-scripts/build-smoke.ps1') -BuildProfile ChalkDuel -ProjectPath $project -RepositoryPath $root -OutputPath (Join-Path $outputRoot 'source.apk') -Revision $revision -RunId "alias-$aliasCase" -LockPath (Join-Path $root 'toolchain-lock.json') -VerifySourceOnly 2>&1)
            $code = $LASTEXITCODE
            if ($aliasCase -eq 'same-repository') {
                if ($code -ne 0) { throw ($messages -join "`n") }
                $attestation = Get-Content -LiteralPath (Join-Path $outputRoot 'source.source-attestation.json') -Raw | ConvertFrom-Json
                if ($attestation.project_path -ne $project -or $attestation.revision -ne $revision -or -not $attestation.verified) { throw 'Alias attestation did not retain the verified Unity path and source.' }
            }
            else {
                if ($code -eq 0 -or ($messages -join "`n") -notmatch 'Project alias resolves to a different Git repository') { throw "Foreign alias was not rejected by repository identity: $messages" }
                if (Test-Path -LiteralPath $outputRoot) { throw 'Foreign alias created outputs.' }
            }
        }
        finally { & subst $drive /D }
    }
}

Write-Output "filter='$CaseFilter' selected=$selected executed=$executed passed=$passed failed=$failed"
if ($executed -eq 0) { throw "No guard checks selected or executed for filter '$CaseFilter'." }
if ($failed -ne 0) { exit 1 }
