[CmdletBinding()]
param([string]$CaseFilter='')
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repo=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$entry=Join-Path $repo 'build-scripts/smoke-chalk-duel.ps1'
$module=Join-Path $PSScriptRoot 'ChalkDuelSmokeTools.psm1'
$root=Join-Path $repo ('builds/DV-T011/smoke-runner-tests-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$passed=0;$failed=0
function Check([string]$Name,[scriptblock]$Body){
    if($CaseFilter -and $Name -notmatch $CaseFilter){return}
    try{& $Body;$script:passed++;Write-Output "PASS $Name"}
    catch{$script:failed++;Write-Output "FAIL ${Name}: $($_.Exception.Message)"}
}
function Reject([scriptblock]$Body,[string]$Pattern){
    try{& $Body}catch{if($_.Exception.Message -notmatch $Pattern){throw "Expected /$Pattern/: $_"};return}
    throw "Expected rejection /$Pattern/"
}
function Load-Contracts {if(-not(Test-Path -LiteralPath $module)){throw 'Versioned smoke contract module is missing'};Import-Module $module -Force}
function New-FastTimeoutClock {
    $time=@{Utc=[DateTime]::UtcNow}
    return @{Clock={return [DateTime]$time.Utc}.GetNewClosure();Pause={param($Milliseconds)$time.Utc=$time.Utc.AddSeconds(10)}.GetNewClosure()}
}
foreach($deadlineCase in @('default','explicit-max','huge-future','near-future')){
    Check "Native pinned adb version accepts $deadlineCase transport deadline" {
        Load-Contracts;$contract=Get-Module ChalkDuelSmokeTools
        $lock=Get-Content -LiteralPath (Join-Path $repo 'toolchain-lock.json') -Raw | ConvertFrom-Json
        $tools=Get-DvSmokeTools $lock;$evidence=Join-Path $root "native-deadline-$deadlineCase";New-Item -ItemType Directory -Path $evidence | Out-Null
        $parameters=@{Executable=$tools.Adb;Arguments=@('version');EvidenceDirectory=$evidence}
        if($deadlineCase -eq 'explicit-max'){$parameters.Deadline=[DateTime]::MaxValue}
        if($deadlineCase -eq 'huge-future'){$parameters.Deadline=[DateTime]::MaxValue.AddDays(-1)}
        if($deadlineCase -eq 'near-future'){$parameters.Deadline=[DateTime]::UtcNow.AddSeconds(5)}
        $output=& $contract {param($p)Invoke-DvSmokeProcess @p} $parameters
        if($output -notmatch [regex]::Escape($tools.AdbVersion)){throw 'Pinned native version command did not complete'}
        $command=Get-Content -LiteralPath (Join-Path $evidence 'commands.jsonl') -Raw | ConvertFrom-Json
        if($command.exit -ne 0 -or $command.executable -ne $tools.Adb -or ($command.args -join ' ') -ne 'version'){throw 'Native deadline command evidence differs from the read-only version request'}
    }
}
$timeoutStart=[DateTime]::new(2026,9,13,0,0,0,[DateTimeKind]::Utc)
foreach($boundary in @(@('default',[DateTime]::MaxValue,60000),@('huge-future',[DateTime]::MaxValue.AddDays(-1),60000),@('one-millisecond',$timeoutStart.AddMilliseconds(1),1),@('sub-millisecond',$timeoutStart.AddTicks(1),0),@('below-cap',$timeoutStart.AddMilliseconds(59999),59999),@('above-cap',$timeoutStart.AddMilliseconds(60001),60000),@('expired',$timeoutStart.AddMilliseconds(-1),0),@('deep-past',[DateTime]::MinValue,0))){
    Check "Transport timeout arithmetic clamps $($boundary[0]) before narrowing" {
        Load-Contracts;$contract=Get-Module ChalkDuelSmokeTools
        $actual=& $contract {param($start,$deadline)Get-SmokeCommandTimeout $start $deadline} $timeoutStart $boundary[1]
        if($actual -isnot [int] -or $actual -ne $boundary[2]){throw 'Timeout arithmetic overflowed, rounded up, or exceeded the command cap'}
    }
}
foreach($expiredCase in @('recent','deep-past')){
    Check "Expired $expiredCase native deadline starts no process and writes no evidence" {
        Load-Contracts;$contract=Get-Module ChalkDuelSmokeTools;$executable=(Get-Process -Id $PID).Path
        $sentinel=Join-Path $root "expired-$expiredCase-started.txt";$evidence=Join-Path $root "expired-$expiredCase-evidence"
        $deadline=if($expiredCase -eq 'recent'){[DateTime]::UtcNow.AddSeconds(-1)}else{[DateTime]::MinValue}
        $command="[IO.File]::WriteAllText('$($sentinel.Replace("'","''"))','started')"
        Reject {& $contract {param($exe,$cmd,$e,$d)Invoke-DvSmokeProcess $exe @('-NoProfile','-Command',$cmd) $e -Deadline $d} $executable $command $evidence $deadline} 'deadline elapsed before process start'
        if((Test-Path -LiteralPath $sentinel) -or (Test-Path -LiteralPath $evidence)){throw 'Expired deadline mutated the process sentinel or evidence directory'}
    }
}
Check 'Graceful command transport shares one absolute deadline across native commands' {
    Load-Contracts;$contract=Get-Module ChalkDuelSmokeTools;$executable=(Get-Process -Id $PID).Path
    $deadline=[DateTime]::UtcNow.AddMilliseconds(1800);$started=[Diagnostics.Stopwatch]::StartNew();$first='';$failure=$null
    try{
        $first=& $contract {param($exe,$limit)Invoke-DvSmokeProcess $exe @('-NoProfile','-Command',"Start-Sleep -Milliseconds 1000; 'first'") '' -Deadline $limit} $executable $deadline
        & $contract {param($exe,$limit)Invoke-DvSmokeProcess $exe @('-NoProfile','-Command','Start-Sleep -Milliseconds 1200') '' -Deadline $limit} $executable $deadline | Out-Null
    }catch{$failure=$_}
    if($first.Trim() -ne 'first' -or $null -eq $failure -or $failure.Exception.Message -notmatch 'deadline|timed out' -or $started.ElapsedMilliseconds -gt 2250){throw 'Native graceful commands reset or exceeded their shared deadline'}
}
Check 'Exhausted shared native deadline is not renewed for the next command' {
    Load-Contracts;$contract=Get-Module ChalkDuelSmokeTools;$executable=(Get-Process -Id $PID).Path
    $deadline=[DateTime]::UtcNow.AddMilliseconds(1800)
    $first=& $contract {param($exe,$limit)Invoke-DvSmokeProcess $exe @('-NoProfile','-Command',"Start-Sleep -Milliseconds 1000; 'first'") '' -Deadline $limit} $executable $deadline
    if($first.Trim() -ne 'first'){throw 'First finite-deadline command did not complete'}
    Start-Sleep -Milliseconds ([int][Math]::Max(1,($deadline-[DateTime]::UtcNow).TotalMilliseconds+20))
    $sentinel=Join-Path $root 'exhausted-shared-started.txt';$evidence=Join-Path $root 'exhausted-shared-evidence'
    $command="[IO.File]::WriteAllText('$($sentinel.Replace("'","''"))','started')"
    Reject {& $contract {param($exe,$cmd,$e,$limit)Invoke-DvSmokeProcess $exe @('-NoProfile','-Command',$cmd) $e -Deadline $limit} $executable $command $evidence $deadline} 'deadline elapsed before process start'
    if((Test-Path -LiteralPath $sentinel) -or (Test-Path -LiteralPath $evidence)){throw 'An exhausted shared deadline started a command or wrote evidence'}
}
foreach($case in @(@('LF',"Dvoroviki_API31`nOK`n"),@('CRLF',"Dvoroviki_API31`r`nOK`r`n"),@('actual-console',"Dvoroviki_API31`r`r`nOK`r`r`n"),@('single-line',' Dvoroviki_API31 '))){
    Check "AVD parser returns a full string for $($case[0]) output" {Load-Contracts;$name=Get-DvSmokeAvdName -Output $case[1];if($name -isnot [string] -or $name -cne 'Dvoroviki_API31'){throw 'AVD output was indexed as a char or parsed incorrectly'}}
}
Check 'Both AVD call sites use the parser without a command-parameter split regression' {
    $tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($module,[ref]$tokens,[ref]$errors)
    $bad=@($ast.FindAll({param($node)$node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'Invoke-SmokeAdb' -and $node.CommandElements.Extent.Text -contains '-split'},$true))
    $parsers=@($ast.FindAll({param($node)$node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'Get-DvSmokeAvdName'},$true))
    if($bad.Count -ne 0 -or $parsers.Count -ne 2){throw 'Boot and graceful cleanup must split the received string through the shared parser'}
}
Check 'Primary failure evidence retains exception type and original script stack' {
    Load-Contracts
    try{throw [InvalidOperationException]::new('primary fixture failure')}catch{$record=New-DvSmokeFailureRecord -Failure $_ -Revision ('1'*40)}
    if($record.message -ne 'primary fixture failure' -or $record.exception_type -ne 'System.InvalidOperationException' -or -not $record.script_stack_trace -or $record.source_line -le 0){throw 'Primary failure provenance was lost'}
}
Check 'Emulator entrypoint rejects missing APK before evidence or device access' {
    $output=Join-Path $root 'missing-apk'
    $messages=@(& pwsh -NoProfile -File $entry -Mode Emulator -RepositoryPath $repo -OutputDirectory $output -LockPath (Join-Path $repo 'toolchain-lock.json') -ApkPath (Join-Path $root 'missing.apk') 2>&1)
    if($LASTEXITCODE -eq 0 -or ($messages -join "`n") -notmatch 'Emulator APK must be an existing .apk'){throw "Missing Emulator contract: $messages"}
    if(Test-Path -LiteralPath $output){throw 'Missing APK created evidence or began device work'}
}
Check 'Physical serial rejected before evidence or device access' {
    $output=Join-Path $root 'physical'
    $messages=@(& pwsh -NoProfile -File $entry -Mode Emulator -RepositoryPath $repo -OutputDirectory $output -LockPath (Join-Path $repo 'toolchain-lock.json') -ApkPath (Join-Path $root 'missing.apk') -Serial 'R58PhysicalPhone' 2>&1)
    if($LASTEXITCODE -eq 0 -or ($messages -join "`n") -notmatch 'emulator-'){throw "Physical serial was not rejected at parameter boundary: $messages"}
    if(Test-Path -LiteralPath $output){throw 'Rejected physical serial created output'}
}
function New-SmokeFixture([string]$Name,[switch]$DeadDeviceTools) {
    $fixture=Join-Path $root $Name;New-Item -ItemType Directory -Path $fixture | Out-Null
    $tar=Join-Path $root "$Name.tar"
    & git -C $repo archive --format=tar --output=$tar HEAD
    if($LASTEXITCODE -ne 0){throw 'Fixture archive failed'}
    & tar -xf $tar -C $fixture
    if($LASTEXITCODE -ne 0){throw 'Fixture extraction failed'}
    Copy-Item -LiteralPath $entry -Destination (Join-Path $fixture 'build-scripts/smoke-chalk-duel.ps1')
    foreach($file in Get-ChildItem -LiteralPath $PSScriptRoot -File){Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $fixture ('build-scripts/chalk-duel/'+$file.Name)) -Force}
    if($DeadDeviceTools){
        $fixtureLock=Join-Path $fixture 'toolchain-lock.json'
        $configuration=Get-Content -LiteralPath $fixtureLock -Raw | ConvertFrom-Json
        $configuration.android_emulator_toolchain.adb.path=Join-Path $fixture 'ADB-MUST-NOT-RUN.exe'
        $configuration.android_emulator_toolchain.emulator.path=Join-Path $fixture 'EMULATOR-MUST-NOT-RUN.exe'
        $configuration | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $fixtureLock
    }
    & git -C $fixture init --quiet
    if($LASTEXITCODE -ne 0 -or -not(Test-Path -LiteralPath (Join-Path $fixture '.git'))){throw 'Fixture must own its Git repository'}
    $actual=(& git -C $fixture rev-parse --show-toplevel).Trim()
    if($LASTEXITCODE -ne 0 -or [IO.Path]::GetFullPath($actual) -ne [IO.Path]::GetFullPath($fixture)){throw 'Fixture Git top level mismatch'}
    foreach($gitArgs in @(@('config','core.autocrlf','false'),@('config','user.name','Smoke Fixture'),@('config','user.email','smoke@example.invalid'),@('add','--all'),@('commit','--quiet','-m','fixture'))){& git -C $fixture @gitArgs;if($LASTEXITCODE -ne 0){throw "Fixture Git failed: $gitArgs"}}
    return $fixture
}
Check 'SourceOnly verifies both sources without model generation Unity or ADB' {
    $fixture=New-SmokeFixture 'source-fixture' -DeadDeviceTools
    $output=Join-Path $fixture 'builds/DV-T011/source-only'
    $messages=@(& pwsh -NoProfile -File (Join-Path $fixture 'build-scripts/smoke-chalk-duel.ps1') -Mode SourceOnly -RepositoryPath $fixture -OutputDirectory $output -LockPath (Join-Path $fixture 'toolchain-lock.json') 2>&1)
    if($LASTEXITCODE -ne 0){throw ($messages -join "`n")}
    foreach($name in @('checkout.source-attestation.json','archive.source-attestation.json','source.tar')){if(-not(Test-Path -LiteralPath (Join-Path $output $name))){throw "SourceOnly missing $name"}}
    foreach($name in @('client/Library','builds/DV-T011-CORE/model-build','client/Assets/Dvoroviki/Arenas/ChalkDuel/Model/ChalkDuel.dll')){if(Test-Path -LiteralPath (Join-Path $fixture $name)){throw "SourceOnly generated $name"}}
    if(Get-ChildItem -LiteralPath $output -Recurse -File | Where-Object {$_.Name -match '\.apk$|\.unity\.log$|commands\.jsonl$|emulator\.stdout'}){throw 'SourceOnly invoked a build/device path'}
}
foreach($case in @('changed-lock','existing-evidence','outside-evidence','reparse-evidence','dirty-helper')){
    Check "Entrypoint safety rejects $case without device or build work" {
        $fixture=New-SmokeFixture $case
        $lock=Join-Path $fixture 'toolchain-lock.json';$output=Join-Path $fixture 'builds/DV-T011/fresh'
        $pattern='';$sentinel=Join-Path $root "$case-sentinel.txt"
        switch($case){
            'changed-lock'{$copyRoot=Join-Path $root 'foreign-lock';New-Item -ItemType Directory -Path $copyRoot | Out-Null;Copy-Item -LiteralPath $lock -Destination $copyRoot;$lock=Join-Path $copyRoot 'toolchain-lock.json';Add-Content -LiteralPath $lock -Value ' ';$pattern='Supplied immutable'}
            'existing-evidence'{New-Item -ItemType Directory -Path $output | Out-Null;Set-Content -LiteralPath (Join-Path $output 'sentinel') -Value 'keep';$pattern='new directory'}
            'outside-evidence'{$output=Join-Path $root 'outside-fixture';$pattern='new directory'}
            'reparse-evidence'{$target=Join-Path $root 'junction-target';New-Item -ItemType Directory -Path $target | Out-Null;$link=Join-Path $fixture 'builds/DV-T011/link';New-Item -ItemType Directory -Path (Split-Path -Parent $link) | Out-Null;New-Item -ItemType Junction -Path $link -Target $target | Out-Null;$output=Join-Path $link 'fresh';$pattern='ancestors cannot be reparse'}
            'dirty-helper'{Add-Content -LiteralPath (Join-Path $fixture 'build-scripts/chalk-duel/ChalkDuelSmokeTools.psm1') -Value "[IO.File]::WriteAllText('$($sentinel.Replace("'","''"))','executed')";$pattern='must be clean'}
        }
        $messages=@(& pwsh -NoProfile -File (Join-Path $fixture 'build-scripts/smoke-chalk-duel.ps1') -Mode SourceOnly -RepositoryPath $fixture -OutputDirectory $output -LockPath $lock 2>&1)
        if($LASTEXITCODE -eq 0 -or ($messages -join "`n") -notmatch $pattern){throw "Wrong entrypoint rejection: $messages"}
        if(Test-Path -LiteralPath $sentinel){throw 'Dirty helper executed'}
        if($case -eq 'existing-evidence'){if((Get-Content -LiteralPath (Join-Path $output 'sentinel') -Raw).Trim() -ne 'keep'){throw 'Existing evidence overwritten'}}
        elseif(Test-Path -LiteralPath $output){throw 'Rejected invocation created output'}
        if(Test-Path -LiteralPath (Join-Path $fixture 'client/Library')){throw 'Rejected invocation started Unity'}
    }
}
$validBadging="package: name='com.dvoroviki.prototype.chalkduel' versionCode='123' versionName='smoke'`nminSdkVersion:'31'`ntargetSdkVersion:'36'`nnative-code: 'x86_64'`n"
$validManifest='A: http://schemas.android.com/apk/res/android:glEsVersion(0x01010281)=0x00030000'
Check 'APK manifest accepts only the required local package API ABI and GLES' {Load-Contracts;$r=Assert-DvSmokeApk -Badging $validBadging -ManifestTree $validManifest;if($r.Package -ne 'com.dvoroviki.prototype.chalkduel' -or $r.VersionCode -ne '123'){throw 'Manifest fields not parsed'}}
foreach($mutation in @('bootstrap','internet','abi','min-api','target-api','gles')){
    Check "APK safety rejects $mutation" {
        Load-Contracts;$badging=$validBadging;$manifest=$validManifest
        switch($mutation){
            'bootstrap'{$badging=$badging.Replace('com.dvoroviki.prototype.chalkduel','com.dvoroviki.prototype')}
            'internet'{$badging+="uses-permission-sdk-23: name='android.permission.INTERNET'`n"}
            'abi'{$badging=$badging.Replace("'x86_64'","'x86_64' 'arm64-v8a'")}
            'min-api'{$badging=$badging.Replace("minSdkVersion:'31'","minSdkVersion:'30'")}
            'target-api'{$badging=$badging.Replace("targetSdkVersion:'36'","targetSdkVersion:'35'")}
            'gles'{$manifest=$manifest.Replace('0x00030000','0x00020000')}
        }
        Reject {Assert-DvSmokeApk -Badging $badging -ManifestTree $manifest} 'APK contract'
    }
}
Check 'Wrong AVD and unpinned tool settings are rejected' {
    Load-Contracts;$lock=Get-Content -LiteralPath (Join-Path $repo 'toolchain-lock.json') -Raw | ConvertFrom-Json
    $lock.android_emulator_toolchain.avd.name='Foreign_AVD'
    Reject {Get-DvSmokeTools -Lock $lock} 'Dvoroviki_API31'
    $lock.android_emulator_toolchain.avd.name='Dvoroviki_API31';$lock.android_emulator_toolchain.adb.path='adb'
    Reject {Get-DvSmokeTools -Lock $lock} 'absolute pinned'
}
$surface='<hierarchy rotation="0"><node class="android.view.View" resource-id="com.dvoroviki.prototype.chalkduel:id/unitySurfaceView" package="com.dvoroviki.prototype.chalkduel" bounds="[0,0][720,1280]" /></hierarchy>'
$layout="DV_CHALK layout actual_screen=720x1280`nDV_CHALK input context=game`nDV_CHALK bounds name=Cell_0_1 rect=200,300,300,400 units=px origin=top-left adb=identity active=True interactable=True context=game actionable=True"
Check 'Surface fallback uses observed bounds rather than machine coordinates' {Load-Contracts;$point=Get-DvSmokeTap -Hierarchy $surface -Logs $layout -Name 'Cell_0_1' -Width 720 -Height 1280;if($point.X -ne 250 -or $point.Y -ne 350){throw 'Observed bounds center wrong'}}
foreach($mutation in @('missing-surface','missing-log','inactive','covered','outside','stale-context','different-screen')){
    Check "Input safety rejects $mutation" {
        Load-Contracts;$xml=$surface;$logs=$layout
        switch($mutation){
            'missing-surface'{$xml='<hierarchy><node class="android.widget.FrameLayout" /></hierarchy>'}
            'missing-log'{$logs=''}
            'inactive'{$logs=$logs.Replace('active=True','active=False')}
            'covered'{$logs=$logs.Replace('actionable=True','actionable=False')}
            'outside'{$logs=$logs.Replace('200,300,300,400','700,300,800,400')}
            'stale-context'{$logs+="`nDV_CHALK input context=blocked-save"}
            'different-screen'{$logs=$logs.Replace('720x1280','1080x2280')}
        }
        Reject {Get-DvSmokeTap -Hierarchy $xml -Logs $logs -Name 'Cell_0_1' -Width 720 -Height 1280} 'Input contract'
    }
}
Check 'Hierarchy node bounds take precedence over runtime fallback' {Load-Contracts;$xml='<hierarchy><node resource-id="com.dvoroviki.prototype.chalkduel:id/Confirm" package="com.dvoroviki.prototype.chalkduel" enabled="true" clickable="true" bounds="[20,80][120,180]" /></hierarchy>';$point=Get-DvSmokeTap -Hierarchy $xml -Logs '' -Name Confirm -Width 720 -Height 1280;if($point.X -ne 70 -or $point.Y -ne 130 -or $point.Source -ne 'hierarchy'){throw 'Hierarchy bounds ignored'}}
Check 'Device identity rejects physical serial foreign AVD and wrong ABI' {Load-Contracts;foreach($tuple in @(@('R58Phone','Dvoroviki_API31','x86_64','31'),@('emulator-5554','Foreign','x86_64','31'),@('emulator-5554','Dvoroviki_API31','arm64-v8a','31'),@('emulator-5554','Dvoroviki_API31','x86_64','36'))){Reject {Assert-DvSmokeDevice -Serial $tuple[0] -Avd $tuple[1] -Abi $tuple[2] -Api $tuple[3]} 'Device contract'}}
Check 'Cleanup cannot mutate a booted but unauthorized device or a foreign process' {
    Load-Contracts
    foreach($flags in @(@($false,$true,$true),@($true,$false,$true),@($false,$false,$false))){
        $policy=Get-DvSmokeCleanupPolicy -DeviceAuthorized $flags[0] -OwnedProcessAlive $flags[1] -NetworkChanged $flags[2] -PackageTouched $true
        if($policy.TouchPackage -or $policy.RestoreNetwork){throw 'Cleanup authorized mutation without both ownership and verified identity'}
        if(-not $flags[1] -and $policy.StopOwnedEmulator){throw 'Cleanup can stop a foreign process'}
    }
    $policy=Get-DvSmokeCleanupPolicy -DeviceAuthorized $true -OwnedProcessAlive $true -NetworkChanged $true -PackageTouched $true
    if(-not $policy.TouchPackage -or -not $policy.RestoreNetwork -or -not $policy.StopOwnedEmulator){throw 'Owned verified cleanup was lost'}
}
Check 'Baseline failure on an authorized device does not dispatch package mutations' {
    Load-Contracts
    $commands=[Collections.Generic.List[string]]::new();$primary=''
    $adb={param([string[]]$Arguments)$commands.Add($Arguments -join ' ');return ''}.GetNewClosure()
    try{throw 'baseline failed before package work'}catch{$primary=$_.Exception.Message}
    finally{Invoke-DvSmokePackageCleanup -DeviceAuthorized $true -OwnedProcessAlive $true -PackageTouched $false -Adb $adb}
    if($commands.Count -ne 0 -or $primary -ne 'baseline failed before package work'){throw 'Baseline failure dispatched package commands or lost primary error'}
}
Check 'Partial package work dispatches cleanup only for the new package' {
    Load-Contracts
    $state=@{Installed=$true};$commands=[Collections.Generic.List[string]]::new()
    $adb={param([string[]]$Arguments)$command=$Arguments -join ' ';$commands.Add($command);if($Arguments[0] -eq 'uninstall'){$state.Installed=$false};if($command -eq 'shell pm list packages com.dvoroviki.prototype.chalkduel' -and $state.Installed){return 'package:com.dvoroviki.prototype.chalkduel'};return ''}.GetNewClosure()
    Invoke-DvSmokePackageCleanup -DeviceAuthorized $true -OwnedProcessAlive $true -PackageTouched $true -Adb $adb
    $expected='shell am force-stop com.dvoroviki.prototype.chalkduel|shell pm list packages com.dvoroviki.prototype.chalkduel|uninstall com.dvoroviki.prototype.chalkduel|shell pm list packages com.dvoroviki.prototype.chalkduel'
    if(($commands -join '|') -ne $expected -or $state.Installed){throw 'Partial package cleanup commands differ from the bounded new-package contract'}
}
function Get-CleanupFixturePreflightTree($Fixture){
    $rows=[Collections.Generic.List[object]]::new();$queue=[Collections.Generic.Queue[object]]::new()
    $rootRow=Get-CimInstance Win32_Process -Filter "ProcessId=$($Fixture.Handle.Id)" -OperationTimeoutSec 2 | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
    if($null -eq $rootRow){throw 'Fixture root exited before preflight'}
    $rows.Add($rootRow);$queue.Enqueue($rootRow);$deadline=[DateTime]::UtcNow.AddSeconds(5)
    while($queue.Count -gt 0){
        if($rows.Count -gt 64 -or [DateTime]::UtcNow -ge $deadline){throw 'Fixture preflight observation exceeded its bound'}
        $parent=$queue.Dequeue()
        $parentBorn=([DateTime]$parent.CreationDate).ToUniversalTime()
        if($parent.ProcessId -eq $Fixture.Handle.Id){$parentBorn=$Fixture.Handle.StartTime.ToUniversalTime()}
        elseif($null -ne $Fixture.Child -and $parent.ProcessId -eq $Fixture.Child.Id){$parentBorn=$Fixture.Child.StartTime.ToUniversalTime()}
        foreach($child in @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($parent.ProcessId)" -OperationTimeoutSec 2 | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate)){
            $rows.Add($child)
            # Preserve stale claimed-child evidence, but never inspect its subtree.
            if($child.CreationDate -and ([DateTime]$child.CreationDate).ToUniversalTime() -ge $parentBorn){$queue.Enqueue($child)}
        }
    }
    return @($rows)
}
function New-CleanupProcessFixture([string]$Name,[switch]$WithChild,[switch]$RootFollowsChild,[scriptblock]$InspectTree={param($Candidate,$Attempt)Get-CleanupFixturePreflightTree $Candidate}){
    $base=Join-Path $root $Name;New-Item -ItemType Directory -Path $base | Out-Null
    for($attempt=1;$attempt -le 3;$attempt++){
        $candidate=New-CleanupProcessFixtureAttempt (Join-Path $base "attempt-$attempt") -WithChild:$WithChild -RootFollowsChild:$RootFollowsChild
        $accepted=$false
        try{
            $rows=@(& $InspectTree $candidate $attempt);$collisions=[Collections.Generic.List[object]]::new()
            foreach($row in $rows){
                $parent=@($rows | Where-Object ProcessId -eq $row.ParentProcessId)
                if($parent.Count -ne 1){continue}
                $parentBorn=([DateTime]$parent[0].CreationDate).ToUniversalTime()
                if($parent[0].ProcessId -eq $candidate.Handle.Id){$parentBorn=$candidate.Handle.StartTime.ToUniversalTime()}
                elseif($null -ne $candidate.Child -and $parent[0].ProcessId -eq $candidate.Child.Id){$parentBorn=$candidate.Child.StartTime.ToUniversalTime()}
                if($row.CreationDate -and ([DateTime]$row.CreationDate).ToUniversalTime() -lt $parentBorn){
                    $collisions.Add([ordered]@{descendant=$row;parent=[ordered]@{ProcessId=$parent[0].ProcessId;CreationDate=$parentBorn;ExecutablePath=$parent[0].ExecutablePath;CommandLine=$parent[0].CommandLine}})
                }
            }
            $isClean=$collisions.Count -eq 0
            [ordered]@{state=$(if($isClean){'ACCEPTED'}else{'REJECTED_PID_REUSE_COLLISION'});attempt=$attempt;observed_utc=[DateTime]::UtcNow.ToString('O');owned_root_pid=$candidate.Handle.Id;owned_root_started_utc=$candidate.Handle.StartTime.ToUniversalTime().ToString('O');owned_child_pid=$(if($null -ne $candidate.Child){$candidate.Child.Id}else{$null});collisions=@($collisions);snapshot=$rows} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $candidate.Directory 'fixture-preflight.json')
            if($isClean){$accepted=$true;return $candidate}
        }finally{if(-not $accepted){Close-CleanupProcessFixture $candidate}}
    }
    throw "Cleanup fixture preflight exhausted after 3 attempts: $base"
}
function New-CleanupProcessFixtureAttempt([string]$Directory,[switch]$WithChild,[switch]$RootFollowsChild){
    $fixture=$Directory;New-Item -ItemType Directory -Path $fixture | Out-Null
    $scriptPath=Join-Path $fixture 'owned-sleeper.ps1';$childFile=Join-Path $fixture 'child.pid'
    @'
param([string]$Avd,[int]$Port,[string]$ChildFile,[switch]$Child,[switch]$RootFollowsChild)
if($ChildFile -and -not $Child){
    $executable=(Get-Process -Id $PID).Path
    $childArgs="-NoProfile -NonInteractive -File `"$PSCommandPath`" -avd $Avd -port $Port -Child"
    $start=[Diagnostics.ProcessStartInfo]::new($executable,$childArgs)
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true;$start.RedirectStandardInput=$true
    $process=[Diagnostics.Process]::Start($start)
    $process.StandardInput.Close()
    $native=$process.Handle
    [ordered]@{pid=$process.Id;parent_pid=$PID;started_utc=$process.StartTime.ToUniversalTime().ToString('O');executable=$executable;arguments=$childArgs} | ConvertTo-Json | Set-Content -LiteralPath ($ChildFile+'.pending')
    Move-Item -LiteralPath ($ChildFile+'.pending') -Destination $ChildFile
    if($RootFollowsChild){$process.WaitForExit();Start-Sleep -Milliseconds 800;exit 0}
}
Start-Sleep -Seconds 60
'@ | Set-Content -LiteralPath $scriptPath
    $executable=(Get-Process -Id $PID).Path
    $arguments="-NoProfile -NonInteractive -File `"$scriptPath`" -avd Dvoroviki_API31 -port 5554"
    if($WithChild){$arguments+=" -ChildFile `"$childFile`""}
    if($RootFollowsChild){$arguments+=' -RootFollowsChild'}
    $start=[Diagnostics.ProcessStartInfo]::new($executable,$arguments)
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true;$start.RedirectStandardInput=$true
    $process=[Diagnostics.Process]::Start($start)
    $process.StandardInput.Close()
    $native=$process.Handle
    $child=$null
    if($WithChild){
        try{
            for($poll=0;$poll -lt 50;$poll++){
                if(Test-Path -LiteralPath $childFile){
                    $identity=Get-Content -LiteralPath $childFile -Raw | ConvertFrom-Json
                    $opened=[Diagnostics.Process]::GetProcessById([int]$identity.pid);$pinned=$opened.Handle
                    $actual=Get-CimInstance Win32_Process -Filter "ProcessId=$($opened.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
                    $command=[regex]::Match([string]$actual.CommandLine,'^\s*(?:"(?<exe>[^"]+)"|(?<exe>\S+))\s+(?<args>.*)$')
                    if($opened.HasExited -or $identity.parent_pid -ne $process.Id -or $actual.ParentProcessId -ne $process.Id -or $actual.ExecutablePath -ne $executable -or -not $command.Success -or $command.Groups['args'].Value -cne $identity.arguments -or [Math]::Abs(($opened.StartTime.ToUniversalTime()-([DateTime]$identity.started_utc).ToUniversalTime()).TotalMilliseconds) -gt 2){$opened.Dispose();throw 'Unproven fixture child marker identity'}
                    $child=$opened;break
                }
                Start-Sleep -Milliseconds 100
            }
            if($null -eq $child){throw 'Owned fixture child did not start'}
        }catch{if(-not $process.HasExited){$process.Kill();$process.WaitForExit(5000) | Out-Null};$process.Dispose();throw}
    }
    $ownership=[pscustomobject]@{ProcessId=$process.Id;ParentProcessId=$PID;ExecutablePath=$executable;Arguments=$arguments;StartedUtc=$process.StartTime.ToUniversalTime();Avd='Dvoroviki_API31';Port=5554;AllowedDescendantExecutables=@($executable)}
    return [pscustomobject]@{Handle=$process;Child=$child;Ownership=$ownership;Directory=$fixture}
}
function Close-CleanupProcessFixture($Fixture){foreach($process in @($Fixture.Child,$Fixture.Handle)){if($null -ne $process){if(-not $process.HasExited){$process.Kill();$process.WaitForExit(5000) | Out-Null};$process.Dispose()}}}
foreach($fixtureCase in @('collision-then-clean','persistent-collision','clean-first')){
    Check "Fixture preflight $fixtureCase is bounded and never closes foreign identities" {
        $executable=(Get-Process -Id $PID).Path
        $start=[Diagnostics.ProcessStartInfo]::new($executable,'-NoProfile -NonInteractive -Command "Start-Sleep -Seconds 60"')
        $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardInput=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
        $foreign=[Diagnostics.Process]::Start($start);$foreign.StandardInput.Close();$foreignNative=$foreign.Handle
        $state=@{Mode=$fixtureCase;Attempts=[Collections.Generic.List[object]]::new()};$fixture=$null
        try{
            $foreignRecord=Get-CimInstance Win32_Process -Filter "ProcessId=$($foreign.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
            $inspect={param($Candidate,[int]$Attempt)
                $rootCopy=[Diagnostics.Process]::GetProcessById($Candidate.Handle.Id);$rootNative=$rootCopy.Handle
                $childCopy=[Diagnostics.Process]::GetProcessById($Candidate.Child.Id);$childNative=$childCopy.Handle
                $state.Attempts.Add([pscustomobject]@{Attempt=$Attempt;Directory=$Candidate.Directory;Root=$rootCopy;Child=$childCopy})
                $records=@(foreach($id in @($Candidate.Handle.Id,$Candidate.Child.Id)){Get-CimInstance Win32_Process -Filter "ProcessId=$id" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate})
                if($state.Mode -eq 'persistent-collision' -or ($state.Mode -eq 'collision-then-clean' -and $Attempt -eq 1)){
                    $collision=$foreignRecord | Select-Object *;$collision.ParentProcessId=$Candidate.Handle.Id;$records+=,$collision
                }
                return $records
            }.GetNewClosure()
            $failure=$null
            try{$fixture=New-CleanupProcessFixture "preflight-$fixtureCase" -WithChild -InspectTree $inspect}catch{$failure=$_}
            $expectedAttempts=if($fixtureCase -eq 'persistent-collision'){3}elseif($fixtureCase -eq 'collision-then-clean'){2}else{1}
            if($state.Attempts.Count -ne $expectedAttempts){throw 'Fixture preflight retry count did not match the bounded contract'}
            if($fixtureCase -eq 'persistent-collision'){
                if($null -eq $failure -or $failure.Exception.Message -notmatch 'preflight.*3 attempts'){throw 'Persistent identity collision did not report bounded failure'}
            }elseif($null -ne $failure -or $null -eq $fixture -or $fixture.Handle.HasExited -or $fixture.Child.HasExited){throw 'A clean candidate was not returned intact'}
            if($foreign.HasExited -or [Math]::Abs(($foreign.StartTime.ToUniversalTime()-([DateTime]$foreignRecord.CreationDate).ToUniversalTime()).TotalMilliseconds) -gt 2){throw 'Fixture retry mutated the independent foreign sentinel'}
            if(@($state.Attempts.Directory | Select-Object -Unique).Count -ne $expectedAttempts){throw 'Attempts reused a directory or markers'}
            foreach($attempt in $state.Attempts){
                $accepted=$null -ne $fixture -and $attempt.Root.Id -eq $fixture.Handle.Id
                if(-not $accepted -and (-not $attempt.Root.HasExited -or -not $attempt.Child.HasExited)){throw 'Rejected attempt leaked an owned original handle'}
                $diagnostic=Get-Content -LiteralPath (Join-Path $attempt.Directory 'fixture-preflight.json') -Raw | ConvertFrom-Json
                if($accepted){if($diagnostic.state -ne 'ACCEPTED'){throw 'Clean attempt was not recorded'}}
                else{
                    if($diagnostic.state -ne 'REJECTED_PID_REUSE_COLLISION' -or $diagnostic.collisions[0].descendant.ProcessId -ne $foreign.Id -or -not $diagnostic.collisions[0].descendant.CreationDate -or -not $diagnostic.collisions[0].parent.CreationDate){throw 'Collision diagnostic lost exact creation identities'}
                }
                if(-not(Test-Path -LiteralPath (Join-Path $attempt.Directory 'child.pid'))){throw 'Attempt lacks its own child marker'}
            }
        }finally{
            if($null -ne $fixture){Close-CleanupProcessFixture $fixture}
            foreach($attempt in $state.Attempts){$attempt.Root.Dispose();$attempt.Child.Dispose()}
            if(-not $foreign.HasExited){$foreign.Kill();$foreign.WaitForExit(5000) | Out-Null};$foreign.Dispose()
        }
    }
}
foreach($quietCase in @('transient-cmd','transient-null','late-transient-cmd','persistent-cmd','persistent-null','stable-known')){
    Check "Pre-mutation quiescence $quietCase preserves strict plan and zero waiting mutations" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "quiescence-$quietCase" -WithChild
        $state=@{Reads=0;BlockedReads=0;Opened=$false;Case=$quietCase;Stops=0};$stops=[Collections.Generic.List[int]]::new()
        $evidence=Join-Path $root "quiescence-evidence-$quietCase";New-Item -ItemType Directory -Path $evidence | Out-Null
        try{
            $snapshot={
                $state.Reads++
                Get-CimInstance Win32_Process | Where-Object {$_.ProcessId -in @($fixture.Handle.Id,$fixture.Child.Id) -or $_.ParentProcessId -in @($fixture.Handle.Id,$fixture.Child.Id)} | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
                $blocked=$state.Case -ne 'stable-known' -and $state.Stops -eq 0 -and
                    ($state.Case -like 'persistent-*' -or ($state.Case -eq 'late-transient-cmd' -and $state.Opened -and $state.BlockedReads -lt 2) -or ($state.Case -like 'transient-*' -and $state.Reads -lt 4))
                if($blocked){
                    $state.BlockedReads++
                    $path=Join-Path ([Environment]::SystemDirectory) 'cmd.exe';$command='/C ""pinned-adb.exe" -s emulator-5554 shell cmd overlay enable-exclusive --user current --category fixture > fixture-output 2>&1"'
                    if($state.Case -like '*null'){$path=$null;$command=$null}
                    [pscustomobject]@{ProcessId=2000000090;ParentProcessId=$fixture.Child.Id;ExecutablePath=$path;CommandLine=$command;CreationDate=$fixture.Child.StartTime.ToUniversalTime().AddMilliseconds(10)}
                }
            }.GetNewClosure()
            $open={param([int]$ProcessId)$state.Opened=$true;if($ProcessId -eq 2000000090){throw 'Unverified transient must never be opened as a stop target'};[Diagnostics.Process]::GetProcessById($ProcessId)}.GetNewClosure()
            $stop={param($Target,$OriginalHandle)$state.Stops++;$stops.Add([int]$Target.ProcessId);$OriginalHandle.Kill()}.GetNewClosure()
            $failure=$null;$result=$null
            $timing=New-FastTimeoutClock
            try{$result=Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {throw 'controlled ADB unavailable'} -Snapshot $snapshot -StopTarget $stop -OpenProcess $open -DiagnosticDirectory $evidence @timing}catch{$failure=$_}
            if($quietCase -like 'persistent-*'){
                if($null -eq $failure -or $stops.Count -ne 0 -or $fixture.Handle.HasExited -or $fixture.Child.HasExited){throw 'Persistent unverified descendant did not fail before all direct stops'}
                if($failure.Exception.Message -notmatch 'quiescence timed out'){throw 'Persistent blocker failed for a reason other than bounded quiescence timeout'}
            }else{
                if($null -ne $failure){throw $failure}
                if($result.State -ne 'PASS' -or ($stops -join ',') -ne "$($fixture.Child.Id),$($fixture.Handle.Id)"){throw 'Quiescent plan did not preserve exact direct targets'}
            }
            $waitFile=Join-Path $evidence 'cleanup-quiescence.jsonl'
            if($quietCase -eq 'stable-known'){if(Test-Path -LiteralPath $waitFile){throw 'Stable known tree unexpectedly entered blocked quiescence'}}
            else{
                if(-not(Test-Path -LiteralPath $waitFile)){throw 'Pre-mutation wait evidence is absent'}
                $waits=@(Get-Content -LiteralPath $waitFile | ForEach-Object {$_ | ConvertFrom-Json})
                if($waits.Count -lt 1 -or $state.BlockedReads -lt 2){throw 'Transient or persistent blocker was not exercised across snapshots'}
                foreach($wait in $waits){if(-not $wait.observed_utc -or -not $wait.deadline_utc -or -not $wait.ownership -or @($wait.expected).Count -eq 0 -or @($wait.actual).Count -eq 0 -or $wait.direct_stops -ne 0){throw 'Quiescence wait lacks ownership/expected/actual/time/no-mutation evidence'}}
            }
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
foreach($quietViolation in @('foreign-ancestry','known-mismatch','transient-pid-reuse')){
    Check "Pre-mutation quiescence rejects $quietViolation without any direct stop" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "quiescence-$quietViolation" -WithChild
        $state=@{Reads=0;Violation=$quietViolation};$stops=[Collections.Generic.List[int]]::new()
        try{
            $snapshot={
                $state.Reads++
                $records=@(Get-CimInstance Win32_Process | Where-Object {$_.ProcessId -in @($fixture.Handle.Id,$fixture.Child.Id) -or $_.ParentProcessId -in @($fixture.Handle.Id,$fixture.Child.Id)} | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate)
                if($state.Violation -eq 'known-mismatch' -and $state.Reads -ge 3){foreach($record in $records){if($record.ProcessId -eq $fixture.Child.Id){$record.CommandLine+=' -foreign'}}}
                $records
                $creation=$fixture.Child.StartTime.ToUniversalTime().AddMilliseconds(10)
                if($state.Violation -eq 'transient-pid-reuse' -and $state.Reads -ge 3){$creation=$creation.AddSeconds(1)}
                [pscustomobject]@{ProcessId=2000000091;ParentProcessId=$(if($state.Violation -eq 'foreign-ancestry'){1}else{$fixture.Child.Id});ExecutablePath=$null;CommandLine=$null;CreationDate=$creation}
            }.GetNewClosure()
            $stop={param($Target)$stops.Add([int]$Target.ProcessId)}.GetNewClosure()
            $failure=$null
            try{Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {throw 'unavailable ADB'} -Snapshot $snapshot -StopTarget $stop | Out-Null}catch{$failure=$_}
            if($null -eq $failure -or $failure.Exception.Message -notmatch 'foreign or disconnected|known process changed|provisional PID became foreign' -or $stops.Count -ne 0 -or $fixture.Handle.HasExited -or $fixture.Child.HasExited){throw 'Quiescence weakened foreign ancestry or known identity guards'}
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
foreach($teardownCase in @('natural-exit','transient-exit','pid-reuse','live-mismatch','transient-timeout','stop-timeout')){
    Check "Original handle teardown $teardownCase preserves exact lifetime and diagnostic evidence" {
        Load-Contracts
        $follows=$teardownCase -in @('natural-exit','transient-exit','pid-reuse')
        $fixture=New-CleanupProcessFixture "original-handle-$teardownCase" -WithChild -RootFollowsChild:$follows
        $state=@{Stopped=$false;Case=$teardownCase};$stops=[Collections.Generic.List[int]]::new()
        try{
            $rootRecord=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Handle.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
            $snapshot={
                $records=@(Get-CimInstance Win32_Process | Where-Object {$_.ProcessId -in @($fixture.Handle.Id,$fixture.Child.Id) -or $_.ParentProcessId -in @($fixture.Handle.Id,$fixture.Child.Id)} | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate)
                if($state.Stopped){
                    if($state.Case -eq 'pid-reuse'){
                        $records=@($records | Where-Object ProcessId -ne $fixture.Handle.Id)
                        $replacement=$rootRecord | Select-Object *;$replacement.CreationDate=$replacement.CreationDate.AddMinutes(1);$replacement.CommandLine='foreign replacement';$records+=,$replacement
                    }else{
                        foreach($record in $records){if($record.ProcessId -eq $fixture.Handle.Id){
                            if($state.Case -in @('transient-exit','transient-timeout')){$record.CommandLine=$null}
                            elseif($state.Case -eq 'live-mismatch'){$record.CommandLine+=' -foreign'}
                        }}
                    }
                }
                $records
            }.GetNewClosure()
            $stop={param($Target)
                $stops.Add([int]$Target.ProcessId);$state.Stopped=$true
                if($state.Case -ne 'stop-timeout'){Stop-Process -Id $Target.ProcessId -Force -ErrorAction Stop}
                if($state.Case -in @('natural-exit','pid-reuse')){$fixture.Handle.WaitForExit(5000) | Out-Null}
            }.GetNewClosure()
            $failure=$null;$result=$null
            $timing=@{};if($teardownCase -in @('transient-timeout','stop-timeout')){$timing=New-FastTimeoutClock}
            try{$result=Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {throw 'controlled unavailable ADB'} -Snapshot $snapshot -StopTarget $stop -DiagnosticDirectory $root @timing}catch{$failure=$_}
            if($follows){
                if($null -ne $failure){throw $failure}
                if($result.State -ne 'PASS' -or -not $fixture.Handle.HasExited -or -not $fixture.Child.HasExited){throw 'Original process lifetime was not retired after natural shutdown'}
                if(@($result.OriginalProcessLifetimes | Where-Object {-not $_.has_exited -or -not $_.retired -or $_.native_handle -eq 0}).Count -ne 0 -or @($result.OriginalProcessLifetimes).Count -lt 2){throw 'Kernel lifetime exit proof was not retained'}
                if($teardownCase -eq 'pid-reuse' -and @($result.ForeignReplacements).Count -ne 1){throw 'Replacement PID was not recorded separately as foreign'}
            }else{
                if($null -eq $failure){throw 'Persistent live mismatch or timeout was accepted'}
                $json=$failure.Exception.Data['DvCleanupDiagnostic']
                if(-not $json){throw 'Cleanup failure did not serialize original versus observed identity'}
                $diagnostic=$json | ConvertFrom-Json
                if((Get-Content -LiteralPath (Join-Path $root 'cleanup-identity-diagnostics.jsonl') -Tail 1) -cne $json){throw 'Exception diagnostic was not persisted before failure'}
                if(-not $diagnostic.error_type -or -not $diagnostic.observed_utc -or @($diagnostic.expected).Count -eq 0 -or @($diagnostic.actual).Count -eq 0 -or @($diagnostic.handles).Count -lt 2){throw 'Cleanup diagnostic lacks expected/actual/handles/time/type'}
                foreach($handle in $diagnostic.handles){if($handle.PSObject.Properties.Name -notcontains 'has_exited' -or -not $handle.started_utc -or $handle.native_handle -eq 0){throw 'Original kernel handle evidence is incomplete'}}
                if($teardownCase -eq 'live-mismatch' -and ($diagnostic.expected[0].ProcessId -ne $fixture.Handle.Id -or $diagnostic.expected[0].CommandLine -match '-foreign' -or $diagnostic.actual[0].CommandLine -notmatch '-foreign')){throw 'Live mismatch diagnostic does not contain the exact changed field'}
                if($teardownCase -eq 'transient-timeout' -and ($diagnostic.expected[0].ProcessId -ne $fixture.Handle.Id -or -not $diagnostic.expected[0].CommandLine -or $diagnostic.actual[0].CommandLine)){throw 'Incomplete metadata diagnostic lost the original versus missing command line'}
                if($teardownCase -ne 'stop-timeout' -and $fixture.Handle.HasExited){throw 'Persistent mismatched root was mutated'}
            }
            if(($stops -join ',') -ne [string]$fixture.Child.Id){throw 'Retired, replaced or ambiguous root/helper received a direct stop'}
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
Check 'Emulator cleanup dispatcher uses graceful success without fallback' {
    Load-Contracts;$fixture=New-CleanupProcessFixture 'graceful';$stops=[Collections.Generic.List[int]]::new()
    try{
        $graceful={$fixture.Handle.Kill();$fixture.Handle.WaitForExit(5000) | Out-Null}.GetNewClosure()
        $stop={param($Target)$stops.Add([int]$Target.ProcessId)}.GetNewClosure()
        $result=Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop $graceful -StopTarget $stop
        if($result.Mode -ne 'adb' -or $stops.Count -ne 0){throw 'Successful graceful shutdown invoked fallback'}
    }finally{Close-CleanupProcessFixture $fixture}
}
Check 'Unavailable ADB falls back through owned handle and verified descendant ancestry' {
    Load-Contracts;$fixture=New-CleanupProcessFixture 'fallback' -WithChild;$foreign=New-CleanupProcessFixture 'foreign';$stops=[Collections.Generic.List[int]]::new()
    try{
        $stop={param($Target)$stops.Add([int]$Target.ProcessId);Stop-Process -Id $Target.ProcessId -Force -ErrorAction Stop}.GetNewClosure()
        # Use the complete real tree, including ConsoleHost helpers; none may be
        # hidden by the fixture provider or passed to the direct stop callback.
        $result=Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {throw 'ADB unavailable'} -StopTarget $stop
        if($result.Mode -ne 'identity-checked-process-fallback' -or ($stops -join ',') -ne "$($fixture.Child.Id),$($fixture.Handle.Id)" -or $foreign.Handle.HasExited){throw 'Fallback did not stop exactly owned child then parent, or touched foreign process'}
    }catch{
        Get-CimInstance Win32_Process | Where-Object {$_.ProcessId -in @($fixture.Handle.Id,$fixture.Child.Id) -or $_.ParentProcessId -in @($fixture.Handle.Id,$fixture.Child.Id)} | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root 'fallback-failure-processes.json')
        throw
    }finally{Close-CleanupProcessFixture $fixture;Close-CleanupProcessFixture $foreign}
}
function New-ConsoleFixtureRecord($Fixture){
    $console=Join-Path ([Environment]::SystemDirectory) 'conhost.exe'
    return [pscustomobject]@{ProcessId=2000000000;ParentProcessId=$Fixture.Handle.Id;ExecutablePath=$console;CommandLine=('\??\'+$console+' 0x4');CreationDate=$Fixture.Ownership.StartedUtc.AddMilliseconds(10)}
}
function New-SyntheticHelperHandle($Record,$Lifetime,[switch]$NeverExit){
    # Only the unlaunchable fake SDK/helper PID boundary is simulated. Direct targets
    # and the dispatcher's normal native handle acquisition use real OS processes.
    $handle=[pscustomobject]@{Id=[int]$Record.ProcessId;Handle=[IntPtr]1;StartTime=[DateTime]$Record.CreationDate;Lifetime=$Lifetime;NeverExit=[bool]$NeverExit}
    $handle | Add-Member -MemberType ScriptProperty -Name HasExited -Value {return -not $this.NeverExit -and $this.Lifetime.HasExited}
    $handle | Add-Member -MemberType ScriptMethod -Name WaitForExit -Value {param([int]$Milliseconds)if($this.NeverExit){Start-Sleep -Milliseconds $Milliseconds;return $false};return $this.Lifetime.WaitForExit($Milliseconds)}
    $handle | Add-Member -MemberType ScriptMethod -Name Dispose -Value {}
    return $handle
}
function New-VirtualExitHandle($Record,$Time,[double]$ExitAt){
    $handle=[pscustomobject]@{Id=[int]$Record.ProcessId;Handle=[IntPtr]1;StartTime=[DateTime]$Record.CreationDate;Time=$Time;ExitAt=$ExitAt}
    $handle | Add-Member -MemberType ScriptProperty -Name HasExited -Value {return $this.Time.Elapsed -ge $this.ExitAt}
    $handle | Add-Member -MemberType ScriptMethod -Name Dispose -Value {}
    return $handle
}
foreach($retiredCase in @('only-live-root','live-mismatch','foreign-record','retired-pid-replacement')){
    Check "Fallback retires graceful-exited originals $retiredCase before stable waits" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "retired-$retiredCase" -WithChild
        $time=@{Utc=[DateTime]::UtcNow;Elapsed=0.0;AtSixtyReads=0;Case=$retiredCase};$stops=[Collections.Generic.List[int]]::new()
        try{
            $childRecord=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Child.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
            $helper=New-ConsoleFixtureRecord $fixture;$helper.ProcessId=2000000140;$helper.ParentProcessId=$fixture.Child.Id;$helper.CreationDate=$fixture.Child.StartTime.ToUniversalTime().AddMilliseconds(10)
            $helperHandle=New-VirtualExitHandle $helper $time 20.0
            $clock={return [DateTime]$time.Utc}.GetNewClosure()
            $pause={param($Milliseconds)$time.Elapsed+=10;$time.Utc=$time.Utc.AddSeconds(10);if($time.Elapsed -ge 20 -and -not $fixture.Child.HasExited){$fixture.Child.Kill();$fixture.Child.WaitForExit(5000) | Out-Null}}.GetNewClosure()
            $snapshot={
                if($time.Elapsed -ge 60){$time.AtSixtyReads++}
                if(-not $fixture.Handle.HasExited){
                    $record=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Handle.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
                    if($time.Case -eq 'live-mismatch' -and $time.AtSixtyReads -ge 2){$record.CommandLine+=' -foreign'}
                    $record
                }
                if(-not $fixture.Child.HasExited){$childRecord}
                if(-not $helperHandle.HasExited){$helper}
                if($time.AtSixtyReads -ge 2 -and $time.Case -eq 'foreign-record'){
                    [pscustomobject]@{ProcessId=2000000141;ParentProcessId=1;ExecutablePath=(Join-Path ([Environment]::SystemDirectory) 'cmd.exe');CommandLine='/C foreign';CreationDate=$fixture.Ownership.StartedUtc.AddSeconds(1)}
                }
                if($time.Elapsed -ge 60 -and $time.Case -eq 'retired-pid-replacement'){
                    $replacement=$childRecord | Select-Object *;$replacement.ParentProcessId=1;$replacement.CreationDate=$replacement.CreationDate.AddMinutes(1);$replacement
                }
            }.GetNewClosure()
            $open={param([int]$ProcessId)if($ProcessId -eq $helperHandle.Id){return $helperHandle};[Diagnostics.Process]::GetProcessById($ProcessId)}.GetNewClosure()
            $stop={param($Target,$OriginalHandle)$stops.Add([int]$Target.ProcessId);$OriginalHandle.Kill();$OriginalHandle.WaitForExit(5000) | Out-Null}.GetNewClosure()
            $failure=$null;$result=$null
            try{$result=Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {} -Snapshot $snapshot -StopTarget $stop -OpenProcess $open -Clock $clock -Pause $pause}catch{$failure=$_}
            if($retiredCase -eq 'only-live-root'){
                if($null -ne $failure){throw $failure}
                if($result.Mode -ne 'identity-checked-process-fallback' -or $time.Elapsed -ne 60 -or ($stops -join ',') -ne [string]$fixture.Handle.Id){throw 'Fallback blocked on retired children or stopped a non-live target'}
                if(@($result.OriginalProcessLifetimes | Where-Object {-not $_.retired -or -not $_.has_exited}).Count -gt 0){throw 'Exited original identities were not retired'}
            }else{
                if($null -eq $failure -or $stops.Count -ne 0 -or $fixture.Handle.HasExited){throw 'Fallback retirement weakened live or foreign identity guards'}
                if($retiredCase -eq 'retired-pid-replacement'){
                    $diagnostic=$failure.Exception.Data['DvCleanupDiagnostic'] | ConvertFrom-Json
                    if(@($diagnostic.foreign_replacements | Where-Object ProcessId -eq $fixture.Child.Id).Count -ne 1){throw 'Replacement of retired PID was not recorded as foreign'}
                }
            }
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
foreach($timingCase in @('measured-20.27','early-0.27','late-observed-20.27','late-helper-timeout','shared-many-timeout','graceful-timeout-then-fallback','beyond-deadline-complete')){
    Check "Shared sixty second phase $timingCase proves whole-set completion" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "timing-$timingCase"
        $time=@{Utc=[DateTime]::UtcNow;Elapsed=0.0;Graceful=$false;Fallback=$false;RootAt=20.0;Case=$timingCase}
        $stops=[Collections.Generic.List[int]]::new();$handles=@{};$records=@();$evidence=Join-Path $root "timing-evidence-$timingCase";New-Item -ItemType Directory -Path $evidence | Out-Null
        try{
            $helper=New-ConsoleFixtureRecord $fixture;$helper.ProcessId=2000000120
            $exitAt=20.27
            if($timingCase -eq 'early-0.27'){$time.RootAt=0.2;$exitAt=0.27}
            if($timingCase -eq 'late-helper-timeout'){$time.RootAt=1.0;$exitAt=1.0}
            if($timingCase -eq 'shared-many-timeout'){$time.RootAt=30.0;$exitAt=40.0}
            if($timingCase -eq 'graceful-timeout-then-fallback'){$time.RootAt=10000.0;$exitAt=75.27}
            if($timingCase -eq 'beyond-deadline-complete'){$time.RootAt=61.0;$exitAt=61.0}
            $records+=,$helper;$handles[[int]$helper.ProcessId]=New-VirtualExitHandle $helper $time $exitAt
            if($timingCase -eq 'shared-many-timeout'){$extra=$helper | Select-Object *;$extra.ProcessId=2000000121;$records+=,$extra;$handles[[int]$extra.ProcessId]=New-VirtualExitHandle $extra $time 70.0}
            $late=[pscustomobject]@{ProcessId=2000000122;ParentProcessId=$fixture.Handle.Id;ExecutablePath=(Join-Path ([Environment]::SystemDirectory) 'cmd.exe');CommandLine='/C late-observed-not-a-kill-target';CreationDate=$fixture.Ownership.StartedUtc.AddMilliseconds(20)}
            if($timingCase -like 'late-*'){$handles[[int]$late.ProcessId]=New-VirtualExitHandle $late $time $(if($timingCase -eq 'late-helper-timeout'){90.0}else{20.27})}
            $clock={return [DateTime]$time.Utc}.GetNewClosure()
            $pause={param([int]$Milliseconds)
                $next=$time.Elapsed+10.0
                foreach($event in @($time.RootAt,60.0,120.0,180.0)+@($handles.Values | ForEach-Object {$_.ExitAt})){if($event -gt $time.Elapsed -and $event -lt $next){$next=$event}}
                if($time.Case -eq 'beyond-deadline-complete'){$next=61.0}
                $time.Utc=$time.Utc.AddSeconds($next-$time.Elapsed);$time.Elapsed=$next
                if($time.Elapsed -ge $time.RootAt -and -not $fixture.Handle.HasExited){$fixture.Handle.Kill();$fixture.Handle.WaitForExit(5000) | Out-Null}
            }.GetNewClosure()
            $snapshot={
                if(-not $fixture.Handle.HasExited){Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Handle.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate}
                foreach($record in $records){if(-not $handles[[int]$record.ProcessId].HasExited){$record}}
                if($time.Graceful -and $time.Case -like 'late-*' -and -not $handles[[int]$late.ProcessId].HasExited){$late}
            }.GetNewClosure()
            $open={param([int]$ProcessId)if($handles.ContainsKey($ProcessId)){return $handles[$ProcessId]};[Diagnostics.Process]::GetProcessById($ProcessId)}.GetNewClosure()
            $graceful={$time.Graceful=$true;if($time.Case -eq 'shared-many-timeout'){throw 'controlled unavailable ADB'}}.GetNewClosure()
            $stop={param($Target)$stops.Add([int]$Target.ProcessId);$time.Fallback=$true;if($time.Case -eq 'graceful-timeout-then-fallback'){$time.RootAt=$time.Elapsed+15.0}}.GetNewClosure()
            $failure=$null;$result=$null
            try{$result=Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop $graceful -Snapshot $snapshot -StopTarget $stop -OpenProcess $open -DiagnosticDirectory $evidence -Clock $clock -Pause $pause}catch{$failure=$_}
            if($timingCase -in @('late-helper-timeout','shared-many-timeout','beyond-deadline-complete')){
                $expectedTimeout=if($timingCase -eq 'beyond-deadline-complete'){61.0}else{60.0}
                if($null -eq $failure -or $time.Elapsed -ne $expectedTimeout){throw 'Shared deadline was not enforced once for the whole tracked set'}
                if($timingCase -eq 'late-helper-timeout' -and $stops.Count -ne 0){throw 'Root-only graceful completion escalated to late-helper mutation'}
            }else{
                if($null -ne $failure){throw $failure}
                $expected=if($timingCase -eq 'early-0.27'){0.27}elseif($timingCase -eq 'graceful-timeout-then-fallback'){75.27}else{20.27}
                if([Math]::Abs($time.Elapsed-$expected) -gt 0.0001){throw 'Phase did not return immediately when the whole set exited'}
                $mode=if($timingCase -eq 'graceful-timeout-then-fallback'){'identity-checked-process-fallback'}else{'adb'}
                if($result.Mode -ne $mode -or @($result.OriginalProcessLifetimes | Where-Object {-not $_.has_exited}).Count -gt 0){throw 'Graceful/fallback completion did not prove all original handles'}
                if($timingCase -eq 'late-observed-20.27' -and @($result.LateObservedIdentities).Count -ne 1){throw 'Late identity was not tracked read-only'}
            }
            if(@($stops | Where-Object {$_ -ne $fixture.Handle.Id}).Count -gt 0){throw 'A helper or late identity became a direct stop target'}
            $phases=@(Get-Content -LiteralPath (Join-Path $evidence 'cleanup-phases.jsonl') | ForEach-Object {$_ | ConvertFrom-Json})
            foreach($phase in $phases){if(-not $phase.started_utc -or -not $phase.deadline_utc -or ($phase.elapsed_seconds -gt 60.0001 -and ($timingCase -ne 'beyond-deadline-complete' -or $phase.state -ne 'FAIL')) -or ($phase.snapshot_count -lt 1 -and -not($phase.state -eq 'ADB-ERROR' -and $phase.snapshot_count -eq 0))){throw 'Phase timing evidence is absent or multiplied per handle'}}
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
function Add-SdkHelperFixtureContext($Fixture){
    $lock=Get-Content -LiteralPath (Join-Path $repo 'toolchain-lock.json') -Raw | ConvertFrom-Json
    $Fixture.Ownership | Add-Member -NotePropertyMembers @{
        SdkEmulatorDirectory=(Split-Path -Parent $lock.android_emulator_toolchain.emulator.path)
        EmulatorVersion='37.1.11.0';EmulatorBuildId='15917651';PreexistingProcessIds=@();ForeignEmulatorPresent=$false
    }
}
function New-SdkHelperFixtureRecord($Fixture,[string]$Name,[int]$Id){
    $path=Join-Path $Fixture.Ownership.SdkEmulatorDirectory $Name
    $parent=if($null -ne $Fixture.Child){$Fixture.Child}else{$Fixture.Handle}
    return [pscustomobject]@{ProcessId=$Id;ParentProcessId=$parent.Id;ExecutablePath=$path;CommandLine=('"'+$path+'" --fixture-captured-command');CreationDate=$parent.StartTime.ToUniversalTime().AddMilliseconds(10)}
}
foreach($helperName in @('crashpad_handler.exe','netsimd.exe')){
    Check "Exact SDK indirect helper $helperName accepts pinned hash without AVD port or DNS arguments" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "sdk-valid-$helperName" -WithChild
        try{Add-SdkHelperFixtureContext $fixture;$record=New-SdkHelperFixtureRecord $fixture $helperName 2000000010;$parent=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Child.Id)";$hash=(Get-FileHash -LiteralPath $record.ExecutablePath).Hash.ToLowerInvariant();if(-not(Test-DvSmokeSdkHelper -Record $record -Parent $parent -Ownership $fixture.Ownership -ObservedSha256 $hash)){throw 'Exact pinned SDK helper was rejected'}}finally{Close-CleanupProcessFixture $fixture}
    }
}
foreach($mutation in @('path','hash','version','build','parent','preexisting','shared','start','command-executable')){
    Check "SDK indirect helper rejects $mutation identity" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "sdk-invalid-$mutation" -WithChild
        try{
            Add-SdkHelperFixtureContext $fixture;$record=New-SdkHelperFixtureRecord $fixture 'netsimd.exe' 2000000011;$parent=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Child.Id)";$hash=(Get-FileHash -LiteralPath $record.ExecutablePath).Hash.ToLowerInvariant()
            switch($mutation){'path'{$record.ExecutablePath=Join-Path $root 'netsimd.exe'};'hash'{$hash='0'*64};'version'{$fixture.Ownership.EmulatorVersion='37.1.12.0'};'build'{$fixture.Ownership.EmulatorBuildId='0'};'parent'{$record.ParentProcessId+=1};'preexisting'{$fixture.Ownership.PreexistingProcessIds=@($record.ProcessId)};'shared'{$fixture.Ownership.ForeignEmulatorPresent=$true};'start'{$record.CreationDate=$fixture.Ownership.StartedUtc.AddSeconds(-1)};'command-executable'{$record.CommandLine='"X:\foreign\netsimd.exe" --fixture'}}
            if(Test-DvSmokeSdkHelper -Record $record -Parent $parent -Ownership $fixture.Ownership -ObservedSha256 $hash){throw 'SDK helper identity mismatch was accepted'}
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
foreach($mode in @('normal','race','hang')){
    Check "SDK indirect helper tree dispatcher $mode preserves helper ownership" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "sdk-tree-$mode" -WithChild;$stops=[Collections.Generic.List[int]]::new();$state=@{Reads=0;Mode=[string]$mode}
        try{
            Add-SdkHelperFixtureContext $fixture
            $crashpad=New-SdkHelperFixtureRecord $fixture 'crashpad_handler.exe' 2000000012
            $netsimd=New-SdkHelperFixtureRecord $fixture 'netsimd.exe' 2000000013
            $helperHandles=@{}
            foreach($record in @($crashpad,$netsimd)){$helperHandles[[int]$record.ProcessId]=New-SyntheticHelperHandle $record $fixture.Child -NeverExit:($mode -eq 'hang')}
            $open={param([int]$ProcessId)if($helperHandles.ContainsKey($ProcessId)){return $helperHandles[$ProcessId]};return [Diagnostics.Process]::GetProcessById($ProcessId)}.GetNewClosure()
            $snapshot={
                $state.Reads++
                Get-CimInstance Win32_Process | Where-Object {$_.ProcessId -in @($fixture.Handle.Id,$fixture.Child.Id) -or $_.ParentProcessId -in @($fixture.Handle.Id,$fixture.Child.Id)} | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
                if(-not $fixture.Child.HasExited -or $state.Mode -eq 'hang'){
                    $crashpad | Select-Object *
                    $copy=$netsimd | Select-Object *
                    if($state.Mode -eq 'race' -and $state.Reads -ge 3){$copy.CommandLine+=' --raced'}
                    $copy
                }
            }.GetNewClosure()
            $stop={param($Target)$stops.Add([int]$Target.ProcessId);Stop-Process -Id $Target.ProcessId -Force -ErrorAction Stop}.GetNewClosure()
            $timing=@{};if($mode -eq 'hang'){$timing=New-FastTimeoutClock}
            $action={Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {throw 'controlled ADB unavailable'} -Snapshot $snapshot -StopTarget $stop -OpenProcess $open @timing}.GetNewClosure()
            if($mode -eq 'normal'){$result=& $action;if($result.Mode -ne 'identity-checked-process-fallback' -or @($result.ToleratedSdkHelperIds).Count -ne 2){throw 'SDK helpers were not tracked indirectly'}}
            else{Reject $action $(if($mode -eq 'race'){'cleanup identity'}else{'timed out'})}
            if($mode -eq 'race'){if($state.Reads -lt 3 -or $stops.Count -ne 0){throw 'SDK helper race was not reached or allowed process stops'}}
            elseif(($stops -join ',') -ne "$($fixture.Child.Id),$($fixture.Handle.Id)"){throw 'A helper was directly stopped or direct target order changed'}
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
foreach($mutation in @('path','parent','command','start')){
    Check "Console helper rejects $mutation mismatch" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "console-$mutation"
        try{
            $parent=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Handle.Id)"
            $helper=New-ConsoleFixtureRecord $fixture
            switch($mutation){'path'{$helper.ExecutablePath=Join-Path $root 'conhost.exe'};'parent'{$helper.ParentProcessId+=1};'command'{$helper.CommandLine+=' -foreign'};'start'{$helper.CreationDate=$fixture.Ownership.StartedUtc.AddSeconds(-1)}}
            if(Test-DvSmokeConsoleHelper -Record $helper -Parent $parent -Ownership $fixture.Ownership){throw 'Unexpected console helper was tolerated'}
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
Check 'Changed console identity blocks fallback before any direct stop' {
    Load-Contracts;$fixture=New-CleanupProcessFixture 'console-race';$stops=[Collections.Generic.List[int]]::new();$state=@{Reads=0}
    try{
        $consoleTemplate=New-ConsoleFixtureRecord $fixture
        $consoleHandle=New-SyntheticHelperHandle $consoleTemplate $fixture.Handle
        $open={param([int]$ProcessId)if($ProcessId -eq $consoleHandle.Id){return $consoleHandle};return [Diagnostics.Process]::GetProcessById($ProcessId)}.GetNewClosure()
        $snapshot={
            $state.Reads++
            $parent=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Handle.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
            $helper=$consoleTemplate | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
            if($state.Reads -ge 3){$helper.CreationDate=$helper.CreationDate.AddSeconds(1)}
            @($parent,$helper)
        }.GetNewClosure()
        $stop={param($Target)$stops.Add([int]$Target.ProcessId)}.GetNewClosure()
        Reject {Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {throw 'ADB unavailable'} -Snapshot $snapshot -StopTarget $stop -OpenProcess $open} 'cleanup identity'
        if($state.Reads -lt 3 -or $stops.Count -ne 0 -or $fixture.Handle.HasExited){throw 'Console race was not checked before mutation'}
    }finally{Close-CleanupProcessFixture $fixture}
}
Check 'Verified console helper is never killed directly and must disappear before success' {
    Load-Contracts;$fixture=New-CleanupProcessFixture 'console-persistence';$stops=[Collections.Generic.List[int]]::new()
    try{
        $consoleTemplate=New-ConsoleFixtureRecord $fixture
        $consoleHandle=New-SyntheticHelperHandle $consoleTemplate $fixture.Handle -NeverExit
        $open={param([int]$ProcessId)if($ProcessId -eq $consoleHandle.Id){return $consoleHandle};return [Diagnostics.Process]::GetProcessById($ProcessId)}.GetNewClosure()
        $snapshot={
            $parent=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Handle.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
            if($null -ne $parent){$parent}
            $consoleTemplate | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
        }.GetNewClosure()
        $stop={param($Target)$stops.Add([int]$Target.ProcessId);Stop-Process -Id $Target.ProcessId -Force -ErrorAction Stop}.GetNewClosure()
        $started=[DateTime]::UtcNow
        $timing=New-FastTimeoutClock
        Reject {Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {throw 'ADB unavailable'} -Snapshot $snapshot -StopTarget $stop -OpenProcess $open @timing} 'timed out'
        if(($stops -join ',') -ne [string]$fixture.Handle.Id -or ([DateTime]::UtcNow-$started).TotalSeconds -gt 12){throw 'Console was a direct kill target or completion was unbounded'}
    }finally{Close-CleanupProcessFixture $fixture}
}
Check 'ADB failure with raced process identity preserves the process and reports cleanup failure' {
    Load-Contracts;$fixture=New-CleanupProcessFixture 'raced-identity';$stops=[Collections.Generic.List[int]]::new();$state=@{AdbFailed=$false}
    try{
        $snapshot={
            $record=Get-CimInstance Win32_Process -Filter "ProcessId=$($fixture.Handle.Id)" | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate
            if($state.AdbFailed){$record.CreationDate=$record.CreationDate.AddSeconds(1)}
            return $record
        }.GetNewClosure()
        $graceful={$state.AdbFailed=$true;throw 'ADB unavailable before fallback identity recheck'}.GetNewClosure()
        $stop={param($Target)$stops.Add([int]$Target.ProcessId)}.GetNewClosure()
        Reject {Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop $graceful -Snapshot $snapshot -StopTarget $stop} 'cleanup identity'
        if(-not $state.AdbFailed -or $stops.Count -ne 0 -or $fixture.Handle.HasExited){throw 'Fallback ignored the raced identity or did not exercise ADB failure'}
    }finally{Close-CleanupProcessFixture $fixture}
}
foreach($mutation in @('executable','arguments','avd','port','creation','ancestry')){
    Check "Emulator cleanup dispatcher rejects $mutation identity without stopping processes" {
        Load-Contracts;$fixture=New-CleanupProcessFixture "identity-$mutation";$stops=[Collections.Generic.List[int]]::new()
        try{
            switch($mutation){'executable'{$fixture.Ownership.ExecutablePath=Join-Path $root 'foreign.exe'};'arguments'{$fixture.Ownership.Arguments+=' -foreign'};'avd'{$fixture.Ownership.Avd='Foreign_AVD'};'port'{$fixture.Ownership.Port=5556};'creation'{$fixture.Ownership.StartedUtc=$fixture.Ownership.StartedUtc.AddSeconds(-1)};'ancestry'{$fixture.Ownership.ParentProcessId+=1}}
            $stop={param($Target)$stops.Add([int]$Target.ProcessId)}.GetNewClosure()
            Reject {Invoke-DvSmokeEmulatorCleanup -OwnedProcess $fixture.Handle -Ownership $fixture.Ownership -GracefulStop {throw 'ADB unavailable'} -StopTarget $stop} 'cleanup identity'
            if($stops.Count -ne 0 -or $fixture.Handle.HasExited){throw 'Mismatched ownership stopped a process'}
        }finally{Close-CleanupProcessFixture $fixture}
    }
}
foreach($case in @('revision','lock','hash','size','profile','failed','backend','errors')){
    Check "APK binding rejects $case before evidence or tool execution" {
        Load-Contracts
        $fixture=Join-Path $root "apk-binding-$case";New-Item -ItemType Directory -Path $fixture | Out-Null
        $apk=Join-Path $fixture 'candidate.apk';[IO.File]::WriteAllBytes($apk,[byte[]](1,2,3,4))
        $hash=(Get-FileHash -LiteralPath $apk).Hash.ToLowerInvariant();$revision='1'*40;$lockHash='a'*64
        $parameters=[ordered]@{state='completed';build_profile='ChalkDuel';unity_exit_code=0;revision=$revision;lock_sha256=$lockHash;apk_sha256=$hash;apk_size_bytes=4}
        $info=[ordered]@{state='Succeeded';build_profile='ChalkDuel';revision=$revision;lock_sha256=$lockHash;apk_sha256=$hash;total_errors=0;unexpected_warnings=0;scripting_backend='IL2CPP';target_architectures='X86_64'}
        switch($case){'revision'{$parameters.revision='2'*40};'lock'{$info.lock_sha256='b'*64};'hash'{$parameters.apk_sha256='c'*64};'size'{$parameters.apk_size_bytes=7};'profile'{$info.build_profile='Bootstrap'};'failed'{$parameters.unity_exit_code=1};'backend'{$info.scripting_backend='Mono'};'errors'{$info.total_errors=1}}
        $parameters | ConvertTo-Json | Set-Content -LiteralPath ([IO.Path]::ChangeExtension($apk,'.parameters.json'))
        $info | ConvertTo-Json | Set-Content -LiteralPath ([IO.Path]::ChangeExtension($apk,'.unity-info.json'))
        $lock=Get-Content -LiteralPath (Join-Path $repo 'toolchain-lock.json') -Raw | ConvertFrom-Json
        $output=Join-Path $fixture 'evidence'
        Reject {Invoke-DvChalkEmulatorSmoke -Repository $repo -Apk $apk -Evidence $output -Revision $revision -LockHash $lockHash -Lock $lock} 'completed APK bound'
        if(Test-Path -LiteralPath $output){throw 'Rejected APK binding created evidence or started tools'}
    }
}
Write-Output "passed=$passed failed=$failed"
if(($passed+$failed) -eq 0){throw 'No smoke runner tests selected'}
if($failed -ne 0){exit 1}
exit 0
