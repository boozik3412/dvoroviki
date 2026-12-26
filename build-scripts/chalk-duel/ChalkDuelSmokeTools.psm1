Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$script:Package='com.dvoroviki.prototype.chalkduel'
$script:ProtectedPackage='com.dvoroviki.prototype'
$script:RunnerVersion='chalk-smoke-1'

function Get-DvSmokeAvdName {
    param([AllowEmptyString()][string]$Output)
    $lines=@($Output -split "`n")
    return ([string]$lines[0]).Trim()
}

function New-DvSmokeFailureRecord {
    param([Management.Automation.ErrorRecord]$Failure,[string]$Revision)
    return [ordered]@{state='FAIL';runner_version=$script:RunnerVersion;source_revision=$Revision;
        message=$Failure.Exception.Message;exception_type=$Failure.Exception.GetType().FullName;
        script_stack_trace=$Failure.ScriptStackTrace;source_script=$Failure.InvocationInfo.ScriptName;
        source_line=$Failure.InvocationInfo.ScriptLineNumber;source_position=$Failure.InvocationInfo.PositionMessage;
        at_utc=[DateTime]::UtcNow.ToString('O')}
}

function Get-DvSmokeTools {
    param([Parameter(Mandatory=$true)]$Lock)
    $android=$Lock.android_emulator_toolchain
    if($android.avd.name -ne 'Dvoroviki_API31'){throw 'Smoke requires exact AVD Dvoroviki_API31.'}
    if($android.system_image.api -ne 31 -or $android.system_image.abi -ne 'x86_64' -or
        $Lock.android_build_toolchain.minimum_api -ne 31 -or $Lock.android_build_toolchain.internal_target_api -ne 36 -or
        $Lock.android_build_toolchain.target_architecture -ne 'X86_64' -or $Lock.android_build_toolchain.graphics_api -ne 'OpenGLES3'){
        throw 'Smoke lock does not describe the pinned API31/x86_64 emulator contract.'
    }
    $adb=[string]$android.adb.path;$emulator=[string]$android.emulator.path
    $aapt=Join-Path $Lock.android_build_toolchain.sdk.path ('build-tools/'+$Lock.android_build_toolchain.sdk.build_tools_version+'/aapt2.exe')
    foreach($path in @($adb,$emulator,$aapt)){
        if(-not [IO.Path]::IsPathFullyQualified($path)){throw 'Smoke tools require absolute pinned executable paths.'}
    }
    return [pscustomobject]@{Adb=$adb;AdbVersion=[string]$android.adb.version;Emulator=$emulator;EmulatorVersion=[string]$android.emulator.version;EmulatorBuildId=[string]$android.emulator.build_id;Aapt=$aapt;Avd=[string]$android.avd.name}
}

function Assert-DvSmokeApk {
    param([string]$Badging,[string]$ManifestTree)
    $package=[regex]::Match($Badging,"(?m)^package: name='([^']+)' versionCode='([^']+)' versionName='([^']+)'")
    if(-not $package.Success -or $package.Groups[1].Value -ne $script:Package -or
        $Badging -notmatch "(?m)^native-code: 'x86_64'\r?$" -or
        $Badging -notmatch "(?m)^minSdkVersion:'31'\r?$" -or $Badging -notmatch "(?m)^targetSdkVersion:'36'\r?$" -or
        $Badging -match "(?m)^uses-permission[^\r\n]*name='android\.permission\.INTERNET'" -or
        $ManifestTree -match 'android\.permission\.INTERNET' -or
        $ManifestTree -notmatch 'glEsVersion[^\r\n]*=0x0*30000\b'){
        throw 'APK contract requires ChalkDuel package, only x86_64, API31/36, GLES3 and no INTERNET.'
    }
    return [pscustomobject]@{Package=$package.Groups[1].Value;VersionCode=$package.Groups[2].Value;VersionName=$package.Groups[3].Value}
}

function Assert-DvSmokeDevice {
    param([string]$Serial,[string]$Avd,[string]$Abi,[string]$Api)
    if($Serial -notmatch '^emulator-[0-9]+$' -or $Avd.Trim() -ne 'Dvoroviki_API31' -or $Abi.Trim() -ne 'x86_64' -or $Api.Trim() -ne '31'){
        throw 'Device contract forbids physical serials, another AVD, ABI or API.'
    }
}

function Get-DvSmokeCleanupPolicy {
    param([bool]$DeviceAuthorized,[bool]$OwnedProcessAlive,[bool]$NetworkChanged,[bool]$PackageTouched=$false)
    $canMutate=$DeviceAuthorized -and $OwnedProcessAlive
    return [pscustomobject]@{TouchPackage=($canMutate -and $PackageTouched);RestoreNetwork=($canMutate -and $NetworkChanged);StopOwnedEmulator=$OwnedProcessAlive}
}

function Invoke-DvSmokePackageCleanup {
    param([bool]$DeviceAuthorized,[bool]$OwnedProcessAlive,[bool]$PackageTouched,[scriptblock]$Adb)
    $policy=Get-DvSmokeCleanupPolicy -DeviceAuthorized $DeviceAuthorized -OwnedProcessAlive $OwnedProcessAlive -PackageTouched $PackageTouched
    if(-not $policy.TouchPackage){return}
    & $Adb -Arguments @('shell','am','force-stop',$script:Package) | Out-Null
    if((& $Adb -Arguments @('shell','pm','list','packages',$script:Package)) -match [regex]::Escape($script:Package)){
        & $Adb -Arguments @('uninstall',$script:Package) | Out-Null
    }
    if((& $Adb -Arguments @('shell','pm','list','packages',$script:Package)) -match [regex]::Escape($script:Package)){throw 'New package remains installed.'}
}

function Get-SmokeProcessTree([int]$RootId){
    $records=[Collections.Generic.List[object]]::new()
    $deadline=[DateTime]::UtcNow.AddSeconds(5)
    $root=Get-CimInstance Win32_Process -Filter "ProcessId=$RootId" -OperationTimeoutSec 2
    if($null -ne $root){$records.Add($root)}
    $parents=[Collections.Generic.Queue[int]]::new();$parents.Enqueue($RootId)
    $visited=[Collections.Generic.HashSet[int]]::new();$visited.Add($RootId) | Out-Null
    while($parents.Count -gt 0){
        if([DateTime]::UtcNow -ge $deadline){throw 'Emulator cleanup identity snapshot timed out.'}
        if($visited.Count -gt 64){throw 'Emulator cleanup identity tree exceeded its bounded size.'}
        $parentId=$parents.Dequeue()
        foreach($child in @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$parentId" -OperationTimeoutSec 2)){
            if(-not $visited.Add([int]$child.ProcessId)){throw 'Emulator cleanup identity tree contains a cycle.'}
            $records.Add($child);$parents.Enqueue([int]$child.ProcessId)
        }
    }
    return @($records)
}

function Assert-SmokeProcessArguments($Record,$Ownership,[switch]$Root){
    $command=[regex]::Match([string]$Record.CommandLine,'^\s*(?:"(?<exe>[^"]+)"|(?<exe>\S+))\s+(?<arguments>.*)$')
    if(-not $command.Success -or -not $Record.ExecutablePath -or
        [IO.Path]::GetFullPath($command.Groups['exe'].Value) -ne [IO.Path]::GetFullPath([string]$Record.ExecutablePath)){
        throw 'Emulator cleanup identity has an unproven executable/command line.'
    }
    $arguments=$command.Groups['arguments'].Value.TrimEnd()
    if($Ownership.Avd -ne 'Dvoroviki_API31' -or [int]$Ownership.Port -lt 5554 -or [int]$Ownership.Port -gt 5682 -or [int]$Ownership.Port % 2 -ne 0 -or
        $arguments -notmatch ('(?:^|\s)-avd\s+"?'+[regex]::Escape($Ownership.Avd)+'"?(?:\s|$)') -or
        $arguments -notmatch ('(?:^|\s)-port\s+'+[regex]::Escape([string]$Ownership.Port)+'(?:\s|$)')){
        throw 'Emulator cleanup identity has a different AVD or port.'
    }
    if($Root -and ($Record.ExecutablePath -ne $Ownership.ExecutablePath -or $arguments -cne ([string]$Ownership.Arguments).TrimEnd())){
        throw 'Emulator cleanup identity has a different exact executable or arguments.'
    }
    if(-not $Root -and $Record.ExecutablePath -notin $Ownership.AllowedDescendantExecutables){throw 'Emulator cleanup identity has an unverified descendant executable.'}
}

function Assert-SmokeOwnedRoot($OwnedProcess,$Ownership,[object[]]$Snapshot){
    if($null -eq $OwnedProcess -or $OwnedProcess.HasExited -or $OwnedProcess.Id -ne $Ownership.ProcessId -or
        $OwnedProcess.StartTime.ToUniversalTime() -ne ([DateTime]$Ownership.StartedUtc).ToUniversalTime()){
        throw 'Emulator cleanup identity no longer matches the original owned process handle.'
    }
    $roots=@($Snapshot | Where-Object ProcessId -eq $Ownership.ProcessId)
    if($roots.Count -ne 1 -or $roots[0].ParentProcessId -ne $Ownership.ParentProcessId -or
        [Math]::Abs((([DateTime]$roots[0].CreationDate).ToUniversalTime()-([DateTime]$Ownership.StartedUtc).ToUniversalTime()).TotalMilliseconds) -gt 2){
        throw 'Emulator cleanup identity has a reused PID, changed start time or foreign parent.'
    }
    Assert-SmokeProcessArguments $roots[0] $Ownership -Root
    return $roots[0]
}

function Test-DvSmokeConsoleHelper {
    param($Record,$Parent,$Ownership)
    $console=Join-Path ([Environment]::SystemDirectory) 'conhost.exe'
    $command='\??\'+$console+' 0x4'
    return $null -ne $Parent -and $Record.ParentProcessId -eq $Parent.ProcessId -and
        [string]::Equals([string]$Record.ExecutablePath,$console,[StringComparison]::OrdinalIgnoreCase) -and
        [string]::Equals([string]$Record.CommandLine,$command,[StringComparison]::OrdinalIgnoreCase) -and
        ([DateTime]$Record.CreationDate).ToUniversalTime() -ge ([DateTime]$Parent.CreationDate).ToUniversalTime() -and
        ([DateTime]$Record.CreationDate).ToUniversalTime() -ge ([DateTime]$Ownership.StartedUtc).ToUniversalTime()
}

function Test-SmokeSameProcessRecord($Actual,$Expected){
    return $Actual.ProcessId -eq $Expected.ProcessId -and $Actual.ParentProcessId -eq $Expected.ParentProcessId -and
        $Actual.ExecutablePath -ceq $Expected.ExecutablePath -and $Actual.CommandLine -ceq $Expected.CommandLine -and
        $Actual.CreationDate -eq $Expected.CreationDate
}

function Test-DvSmokeSdkHelper {
    param($Record,$Parent,$Ownership,[string]$ObservedSha256)
    foreach($required in @('SdkEmulatorDirectory','EmulatorVersion','EmulatorBuildId','PreexistingProcessIds','ForeignEmulatorPresent')){
        if($Ownership.PSObject.Properties.Name -notcontains $required){return $false}
    }
    $name=[IO.Path]::GetFileName([string]$Record.ExecutablePath)
    $expectedHash=switch($name){
        'crashpad_handler.exe'{'3786f4e1e22924fa4b4fce84f4284b31c61d27f50bfdc4d6836d406b782653a3'}
        'netsimd.exe'{'9ff28601770a65a11e501e7982f32f87f3ba72a1028c6cc17e8596f562e66a40'}
        default{return $false}
    }
    if($Ownership.EmulatorVersion -ne '37.1.11.0' -or $Ownership.EmulatorBuildId -ne '15917651' -or
        $Ownership.ForeignEmulatorPresent -or $Record.ProcessId -in $Ownership.PreexistingProcessIds -or
        $ObservedSha256 -cne $expectedHash -or $null -eq $Parent -or $Parent.ProcessId -eq $Ownership.ProcessId -or
        $Record.ParentProcessId -ne $Parent.ProcessId -or $Parent.ExecutablePath -notin $Ownership.AllowedDescendantExecutables -or
        ([DateTime]$Record.CreationDate).ToUniversalTime() -lt ([DateTime]$Parent.CreationDate).ToUniversalTime() -or
        ([DateTime]$Record.CreationDate).ToUniversalTime() -lt ([DateTime]$Ownership.StartedUtc).ToUniversalTime()){return $false}
    $expectedPath=[IO.Path]::GetFullPath((Join-Path $Ownership.SdkEmulatorDirectory $name))
    $command=[regex]::Match([string]$Record.CommandLine,'^\s*(?:"(?<exe>[^"]+)"|(?<exe>\S+))(?:\s+.*)?$')
    # Arguments are captured and rechecked byte-for-byte, not guessed from DNS or AVD flags.
    return $command.Success -and [IO.Path]::GetFullPath([string]$Record.ExecutablePath) -eq $expectedPath -and
        [IO.Path]::GetFullPath($command.Groups['exe'].Value) -eq $expectedPath
}

function Assert-SmokeSdkHelpersNotShared([object[]]$Plan){
    if(@($Plan | Where-Object {$_.SdkHelperName}).Count -eq 0){return}
    $ownedIds=@($Plan | ForEach-Object {$_.Record.ProcessId})
    $peers=@(Get-CimInstance Win32_Process -Filter "Name='emulator.exe' OR Name LIKE 'qemu-system%'" -OperationTimeoutSec 2 | Where-Object {$_.ProcessId -notin $ownedIds})
    if($peers.Count -gt 0){throw 'Emulator cleanup identity cannot exclude shared SDK helpers while a foreign emulator is active.'}
}

function Read-SmokeCleanupSnapshot($Ownership,[scriptblock]$Override,[object[]]$Known=@()){
    if($null -ne $Override){return @(& $Override)}
    if($Known.Count -gt 0){
        # Never enumerate a retired PID's replacement or its descendants.
        $byId=@{};$deadline=[DateTime]::UtcNow.AddSeconds(5)
        foreach($item in $Known){
            if($null -eq $item.OriginalHandle){continue}
            if($item.OriginalHandle.HasExited){continue}
            if([DateTime]::UtcNow -ge $deadline){throw 'Emulator cleanup identity completion snapshot timed out.'}
            $record=Get-CimInstance Win32_Process -Filter "ProcessId=$($item.Record.ProcessId)" -OperationTimeoutSec 2
            if($null -ne $record){$byId[[int]$record.ProcessId]=$record}
            if(-not $item.OriginalHandle.HasExited){
                foreach($child in @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($item.Record.ProcessId)" -OperationTimeoutSec 2)){$byId[[int]$child.ProcessId]=$child}
            }
        }
        return @($byId.Values)
    }
    return @(Get-SmokeProcessTree $Ownership.ProcessId)
}

function Get-SmokeStopPlan($OwnedProcess,$Ownership,[object[]]$Snapshot,[scriptblock]$HashFile){
    $root=Assert-SmokeOwnedRoot $OwnedProcess $Ownership $Snapshot
    $plan=[Collections.Generic.List[object]]::new();$plan.Add([pscustomobject]@{Record=$root;Depth=0;ConsoleHelper=$false;IndirectHelper=$false;SdkHelperName='';HelperSha256=''})
    $known=[Collections.Generic.HashSet[int]]::new();$known.Add([int]$root.ProcessId) | Out-Null
    for($index=0;$index -lt $plan.Count;$index++){
        if($plan.Count -gt 64){throw 'Emulator cleanup identity plan exceeded its bounded size.'}
        $parent=$plan[$index]
        foreach($child in @($Snapshot | Where-Object ParentProcessId -eq $parent.Record.ProcessId)){
            if(-not $known.Add([int]$child.ProcessId)){throw 'Emulator cleanup identity ancestry is cyclic.'}
            if($parent.IndirectHelper){throw 'Emulator cleanup identity indirect helper has an unexpected child.'}
            $consoleHelper=[IO.Path]::GetFileName([string]$child.ExecutablePath) -ieq 'conhost.exe'
            $sdkHelperName=[IO.Path]::GetFileName([string]$child.ExecutablePath)
            if($sdkHelperName -notin @('crashpad_handler.exe','netsimd.exe')){$sdkHelperName=''}
            $helperHash=''
            if($consoleHelper){
                if(-not(Test-DvSmokeConsoleHelper -Record $child -Parent $parent.Record -Ownership $Ownership)){throw 'Emulator cleanup identity console helper mismatch.'}
            }elseif($sdkHelperName){
                $helperHash=& $HashFile -Path ([string]$child.ExecutablePath)
                if(-not(Test-DvSmokeSdkHelper -Record $child -Parent $parent.Record -Ownership $Ownership -ObservedSha256 $helperHash)){throw 'Emulator cleanup identity SDK helper mismatch.'}
            }else{Assert-SmokeProcessArguments $child $Ownership}
            if(([DateTime]$child.CreationDate).ToUniversalTime() -lt ([DateTime]$parent.Record.CreationDate).ToUniversalTime()){throw 'Emulator cleanup identity child predates its claimed parent.'}
            $plan.Add([pscustomobject]@{Record=$child;Depth=($parent.Depth+1);ConsoleHelper=$consoleHelper;IndirectHelper=($consoleHelper -or [bool]$sdkHelperName);SdkHelperName=$sdkHelperName;HelperSha256=$helperHash})
        }
    }
    return @($plan | Sort-Object Depth -Descending)
}

function Update-SmokeOriginalLifetimes($Plan,[object[]]$Snapshot,[bool]$Teardown,$Diagnostic,[DateTime]$Deadline,[scriptblock]$Clock={[DateTime]::UtcNow},[scriptblock]$Pause={param($Milliseconds)Start-Sleep -Milliseconds $Milliseconds},[switch]$PollOnly){
    foreach($item in $Plan){
        if($null -eq $item.OriginalHandle){continue}
        $present=@($Snapshot | Where-Object ProcessId -eq $item.Record.ProcessId)
        $Diagnostic.Expected=@($item.Record);$Diagnostic.Actual=$present
        if($item.OriginalHandle.HasExited){
            $item.Retired=$true
            if($present.Count -eq 1 -and $present[0].CreationDate -ne $item.Record.CreationDate -and
                @($Diagnostic.Replacements | Where-Object ProcessId -eq $item.Record.ProcessId).Count -eq 0){
                $Diagnostic.Replacements.Add([pscustomobject]@{ProcessId=$item.Record.ProcessId;Classification='foreign-pid-replacement';CreationDate=$present[0].CreationDate;ObservedUtc=(& $Clock).ToString('O')})
            }
            continue
        }
        $incomplete=$present.Count -eq 0 -or ($present.Count -eq 1 -and
            (-not $present[0].ExecutablePath -or -not $present[0].CommandLine -or -not $present[0].CreationDate))
        if($incomplete -and $Teardown){
            # Teardown metadata is not authority to act. Wait only on the pinned original.
            if($PollOnly){continue}
            while(-not $item.OriginalHandle.HasExited -and (& $Clock) -lt $Deadline){& $Pause ([int][Math]::Max(1,[Math]::Min(100,($Deadline-(& $Clock)).TotalMilliseconds)))}
            if($item.OriginalHandle.HasExited){$item.Retired=$true;continue}
            throw 'Emulator cleanup identity incomplete for a live original; bounded exit wait timed out.'
        }
        if($present.Count -ne 1 -or -not(Test-SmokeSameProcessRecord $present[0] $item.Record)){
            if($item.OriginalHandle.HasExited){$item.Retired=$true;continue}
            throw 'Emulator cleanup identity changed for a still-live original target or helper.'
        }
    }
}

function Wait-SmokeVerifiedStopSnapshot($OwnedProcess,$Ownership,[scriptblock]$Snapshot,[scriptblock]$HashFile,
    [object[]]$Initial,[object[]]$ExpectedPlan,$Diagnostic,[string]$DiagnosticDirectory,[DateTime]$Deadline,[scriptblock]$Clock={[DateTime]::UtcNow},[scriptblock]$Pause={param($Milliseconds)Start-Sleep -Milliseconds $Milliseconds}){
    $phaseStarted=$Deadline.AddSeconds(-60);$snapshotCount=0
    $observed=$Initial;$baseline=@($ExpectedPlan | ForEach-Object {$_.Record});$waited=$false;$stable='';$transients=@{}
    $knownNames=@($Ownership.AllowedDescendantExecutables | ForEach-Object {[IO.Path]::GetFileName($_)})+@('conhost.exe','crashpad_handler.exe','netsimd.exe')
    while($true){
        $snapshotCount++
        $Diagnostic.Stage='pre-mutation-quiescence';$Diagnostic.Expected=$(if($baseline.Count){$baseline}else{@($Ownership)});$Diagnostic.Actual=$observed
        Assert-SmokeOwnedRoot $OwnedProcess $Ownership $observed | Out-Null
        foreach($transient in $transients.Values){
            $present=@($observed | Where-Object ProcessId -eq $transient.ProcessId)
            if($present.Count -eq 1 -and $transient.CreationDate -and $present[0].CreationDate -and $present[0].CreationDate -ne $transient.CreationDate){
                $Diagnostic.Expected=@($transient);$Diagnostic.Actual=$present
                throw 'Emulator cleanup identity provisional PID became foreign during quiescence.'
            }
        }
        $blocked=[Collections.Generic.HashSet[int]]::new()
        # Known identities cannot become another live process while we wait.
        foreach($expected in $baseline){
            $present=@($observed | Where-Object ProcessId -eq $expected.ProcessId)
            if($present.Count -gt 1){throw 'Emulator cleanup identity duplicate PID during quiescence.'}
            if($present.Count -eq 0){$blocked.Add([int]$expected.ProcessId) | Out-Null;continue}
            foreach($field in @('ParentProcessId','ExecutablePath','CommandLine','CreationDate')){
                if($null -ne $present[0].$field -and [string]$present[0].$field -ne '' -and $present[0].$field -cne $expected.$field){
                    throw 'Emulator cleanup identity known process changed during quiescence.'
                }
            }
        }
        $reachable=[Collections.Generic.HashSet[int]]::new();$reachable.Add([int]$Ownership.ProcessId) | Out-Null
        $pending=@($observed | Where-Object ProcessId -ne $Ownership.ProcessId)
        for($level=0;$pending.Count -gt 0;$level++){
            if($level -ge 64){throw 'Emulator cleanup identity quiescence ancestry exceeded bound.'}
            $children=@($pending | Where-Object {$_.ParentProcessId -in $reachable})
            if($children.Count -eq 0){throw 'Emulator cleanup identity foreign or disconnected ancestry during quiescence.'}
            foreach($child in $children){
                if(-not $reachable.Add([int]$child.ProcessId)){throw 'Emulator cleanup identity duplicate descendant during quiescence.'}
                $parent=@($observed | Where-Object ProcessId -eq $child.ParentProcessId)
                if($child.CreationDate -and $parent.Count -eq 1 -and $parent[0].CreationDate -and ([DateTime]$child.CreationDate).ToUniversalTime() -lt ([DateTime]$parent[0].CreationDate).ToUniversalTime()){
                    throw 'Emulator cleanup identity quiescence child predates parent.'
                }
                $name=[IO.Path]::GetFileName([string]$child.ExecutablePath)
                if(-not $child.ExecutablePath -or -not $child.CommandLine -or -not $child.CreationDate -or $name -notin $knownNames -or $blocked.Contains([int]$child.ParentProcessId)){
                    $blocked.Add([int]$child.ProcessId) | Out-Null
                }
            }
            $pending=@($pending | Where-Object {$_.ProcessId -notin $reachable})
        }
        # Filtering is only for identifying the immutable known baseline. No filtered
        # plan is ever returned for mutation; every unknown record must disappear.
        $knownSnapshot=@($observed | Where-Object {-not $blocked.Contains([int]$_.ProcessId)})
        $knownPlan=@(Get-SmokeStopPlan $OwnedProcess $Ownership $knownSnapshot $HashFile)
        Assert-SmokeSdkHelpersNotShared $knownPlan
        if($baseline.Count -eq 0){$baseline=@($knownPlan | ForEach-Object {$_.Record})}
        if($blocked.Count -eq 0){
            $fingerprint=$observed | Sort-Object ProcessId | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate | ConvertTo-Json -Depth 4 -Compress
            if((-not $waited -or $stable -ceq $fingerprint) -and (& $Clock) -lt $Deadline){Save-SmokePhase 'quiescence' $phaseStarted $Deadline (& $Clock) $snapshotCount 'PASS' $DiagnosticDirectory;return $observed}
            $stable=$fingerprint
        }else{$stable=''}
        $waited=$true
        foreach($item in @($observed | Where-Object {$blocked.Contains([int]$_.ProcessId)})){
            if(-not $transients.ContainsKey([int]$item.ProcessId)){$transients[[int]$item.ProcessId]=$item}
        }
        $record=[ordered]@{observed_utc=(& $Clock).ToString('O');deadline_utc=$Deadline.ToString('O');ownership=$Ownership;expected=$baseline;actual=@($observed | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate);blocked_pids=@($blocked);elapsed_seconds=((& $Clock)-$phaseStarted).TotalSeconds;snapshot_count=$snapshotCount;state=$(if($blocked.Count){'waiting-unverified-descendant'}else{'waiting-stable-full-plan'});direct_stops=0}
        if($DiagnosticDirectory){$record | ConvertTo-Json -Depth 8 -Compress | Add-Content -LiteralPath (Join-Path $DiagnosticDirectory 'cleanup-quiescence.jsonl')}
        if((& $Clock) -ge $Deadline){Save-SmokePhase 'quiescence' $phaseStarted $Deadline (& $Clock) $snapshotCount 'FAIL' $DiagnosticDirectory;throw 'Emulator cleanup identity pre-mutation quiescence timed out; no direct stops performed.'}
        & $Pause ([int][Math]::Max(1,[Math]::Min(100,($Deadline-(& $Clock)).TotalMilliseconds)))
        if($OwnedProcess.HasExited){throw 'Emulator cleanup identity original root exited before quiescence completed.'}
        # Rescan the full owned tree, including descendants of provisional blockers.
        $observed=@(Read-SmokeCleanupSnapshot $Ownership $Snapshot)
        if($null -eq $Snapshot){
            foreach($transient in $transients.Values){
                if($transient.ProcessId -in @($observed.ProcessId)){continue}
                if((& $Clock) -ge $Deadline){break}
                # A vanished parent is not proof its child exited. Query only the
                # minimal identity of previously observed PIDs, never their new subtree.
                $remaining=Get-CimInstance Win32_Process -Filter "ProcessId=$($transient.ProcessId)" -Property ProcessId,ParentProcessId,CreationDate -OperationTimeoutSec 2
                if($null -ne $remaining){
                    $Diagnostic.Expected=@($transient);$Diagnostic.Actual=@($remaining | Select-Object ProcessId,ParentProcessId,CreationDate)
                    if(-not $transient.CreationDate -or $remaining.CreationDate -ne $transient.CreationDate){throw 'Emulator cleanup identity provisional PID became foreign during quiescence.'}
                    $observed+=,[pscustomobject]@{ProcessId=$remaining.ProcessId;ParentProcessId=$remaining.ParentProcessId;CreationDate=$remaining.CreationDate;ExecutablePath=$null;CommandLine=$null}
                }
            }
        }
    }
}

function Save-SmokePhase($Name,[DateTime]$Started,[DateTime]$Deadline,[DateTime]$Now,[int]$Count,$State,$Directory){
    if($Directory){[ordered]@{phase=$Name;started_utc=$Started.ToString('O');deadline_utc=$Deadline.ToString('O');finished_utc=$Now.ToString('O');elapsed_seconds=($Now-$Started).TotalSeconds;snapshot_count=$Count;state=$State} | ConvertTo-Json -Compress | Add-Content -LiteralPath (Join-Path $Directory 'cleanup-phases.jsonl')}
}

function Add-SmokeLateIdentities($Plan,$Late,[object[]]$Snapshot,$Ownership,[scriptblock]$OpenProcess,[scriptblock]$Clock,$Diagnostic){
    $known=@($Plan)+@($Late)
    $pending=@($Snapshot | Where-Object {$_.ProcessId -notin @($known | ForEach-Object {$_.Record.ProcessId})})
    while($pending.Count -gt 0){
        if(($known.Count+$pending.Count) -gt 64){throw 'Emulator cleanup identity late observation exceeded bound.'}
        $children=@($pending | Where-Object {$_.ParentProcessId -in @($known | ForEach-Object {$_.Record.ProcessId})})
        if($children.Count -eq 0){throw 'Emulator cleanup identity late process has foreign ancestry.'}
        foreach($record in $children){
            $parent=@($known | Where-Object {$_.Record.ProcessId -eq $record.ParentProcessId})[0]
            $Diagnostic.Expected=@($parent.Record);$Diagnostic.Actual=@($record)
            if(-not $record.CreationDate -or ([DateTime]$record.CreationDate).ToUniversalTime() -lt ([DateTime]$parent.Record.CreationDate).ToUniversalTime()){throw 'Emulator cleanup identity late process has unproven creation time.'}
            $process=$null;$native=0L;$started=([DateTime]$record.CreationDate).ToUniversalTime();$retired=$false
            try{
                $process=& $OpenProcess -ProcessId ([int]$record.ProcessId)
                $native=$process.Handle.ToInt64()
                if($native -eq 0 -or $process.Id -ne $record.ProcessId -or [Math]::Abs(($process.StartTime.ToUniversalTime()-$started).TotalMilliseconds) -gt 2){throw 'Emulator cleanup identity late process handle mismatch.'}
            }catch{
                if($null -ne $process){$process.Dispose();$process=$null}
                $stillPresent=Get-CimInstance Win32_Process -Filter "ProcessId=$($record.ProcessId)" -Property ProcessId,CreationDate -OperationTimeoutSec 2
                if($null -ne $stillPresent){throw}
                $retired=$true
            }
            # These records are observers only, irrespective of executable name.
            $item=[pscustomobject]@{Record=$record;OriginalHandle=$process;NativeHandle=$native;HandleStartedUtc=$started.ToString('O');Retired=$retired;OwnsHandle=($null -ne $process);IndirectHelper=$true;ConsoleHelper=$false;SdkHelperName='';HelperSha256='';ObservedUtc=(& $Clock).ToString('O');LateNonTarget=$true}
            $Late.Add($item);$known+=,$item
        }
        $pending=@($pending | Where-Object {$_.ProcessId -notin @($known | ForEach-Object {$_.Record.ProcessId})})
    }
}

function Wait-SmokeTrackedExit($Plan,$Late,$Ownership,[scriptblock]$Snapshot,[scriptblock]$OpenProcess,$Diagnostic,
    [DateTime]$Deadline,[scriptblock]$Clock,[scriptblock]$Pause,$Directory,[string]$Phase,$Target=$null){
    $count=0;$started=$Deadline.AddSeconds(-60)
    while($true){
        $Diagnostic.Stage=$Phase;$count++
        $all=@($Plan)+@($Late)
        $observed=@(Read-SmokeCleanupSnapshot $Ownership $Snapshot $all)
        Add-SmokeLateIdentities $Plan $Late $observed $Ownership $OpenProcess $Clock $Diagnostic
        foreach($entry in $Late){
            $current=@($observed | Where-Object ProcessId -eq $entry.Record.ProcessId)
            if($current.Count -eq 1){foreach($field in @('ExecutablePath','CommandLine')){if(-not $entry.Record.$field -and $current[0].$field){$entry.Record.$field=$current[0].$field}}}
        }
        $all=@($Plan)+@($Late)
        Update-SmokeOriginalLifetimes $all $observed $true $Diagnostic $Deadline $Clock $Pause -PollOnly
        $remaining=@($all | Where-Object {$null -ne $_.OriginalHandle -and -not $_.OriginalHandle.HasExited})
        $complete=$remaining.Count -eq 0
        if((& $Clock) -gt $Deadline){Save-SmokePhase $Phase $started $Deadline (& $Clock) $count 'FAIL' $Directory;return $false}
        if($complete -or ($null -ne $Target -and $Target.OriginalHandle.HasExited)){
            foreach($entry in $all){if($null -eq $entry.OriginalHandle -or $entry.OriginalHandle.HasExited){$entry.Retired=$true}}
            Save-SmokePhase $Phase $started $Deadline (& $Clock) $count 'PASS' $Directory
            return $true
        }
        $Diagnostic.Expected=@($remaining | ForEach-Object {$_.Record});$Diagnostic.Actual=@($observed | Where-Object {$_.ProcessId -in @($remaining | ForEach-Object {$_.Record.ProcessId})})
        if((& $Clock) -ge $Deadline){Save-SmokePhase $Phase $started $Deadline (& $Clock) $count 'FAIL' $Directory;return $false}
        & $Pause ([int][Math]::Max(1,[Math]::Min(100,($Deadline-(& $Clock)).TotalMilliseconds)))
    }
}

function New-SmokeCleanupResult($Mode,$Plan,$Late,$Stopped,$Diagnostic,$AdbError){
    $all=@($Plan)+@($Late)
    return [pscustomobject]@{State='PASS';Mode=$Mode;StoppedProcessIds=@($Stopped);OriginalProcessLifetimes=@($all | ForEach-Object {[ordered]@{pid=$_.Record.ProcessId;native_handle=$_.NativeHandle;started_utc=$_.HandleStartedUtc;has_exited=$(if($null -ne $_.OriginalHandle){$_.OriginalHandle.HasExited}else{$_.Retired});retired=$_.Retired}});LateObservedIdentities=@($Late | ForEach-Object {[ordered]@{record=$_.Record;observed_utc=$_.ObservedUtc;non_target=$true;retired=$_.Retired}});ForeignReplacements=@($Diagnostic.Replacements);ToleratedConsoleHelperIds=@($Plan | Where-Object ConsoleHelper | ForEach-Object {$_.Record.ProcessId});ToleratedSdkHelperIds=@($Plan | Where-Object {$_.SdkHelperName} | ForEach-Object {$_.Record.ProcessId});SdkHelperEvidence=@($Plan | Where-Object {$_.SdkHelperName} | ForEach-Object {[ordered]@{record=$_.Record;sha256=$_.HelperSha256}});AdbError=$AdbError}
}

function Invoke-DvSmokeEmulatorCleanup {
    param($OwnedProcess,$Ownership,[scriptblock]$GracefulStop,[scriptblock]$Snapshot,
        [scriptblock]$StopTarget={param($Target,$OriginalHandle)$OriginalHandle.Kill()},
        [scriptblock]$HashFile={param([string]$Path)(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()},
        [scriptblock]$OpenProcess={param([int]$ProcessId)[Diagnostics.Process]::GetProcessById($ProcessId)},
        [string]$DiagnosticDirectory='',
        [scriptblock]$Clock={[DateTime]::UtcNow},[scriptblock]$Pause={param($Milliseconds)Start-Sleep -Milliseconds $Milliseconds})
    $plan=@();$late=[Collections.Generic.List[object]]::new();$stopped=[Collections.Generic.List[int]]::new();$adbError='';$diagnostic=@{Expected=@();Actual=@();Replacements=[Collections.Generic.List[object]]::new();Stage='initial-identity'}
    try{
    $initial=@(Read-SmokeCleanupSnapshot $Ownership $Snapshot)
    $diagnostic.Expected=@($Ownership);$diagnostic.Actual=$initial
    Assert-SmokeOwnedRoot $OwnedProcess $Ownership $initial | Out-Null
    $quiescenceDeadline=(& $Clock).AddSeconds(60)
    $snapshotNow=@(Read-SmokeCleanupSnapshot $Ownership $Snapshot)
    $snapshotNow=@(Wait-SmokeVerifiedStopSnapshot $OwnedProcess $Ownership $Snapshot $HashFile $snapshotNow @() $diagnostic $DiagnosticDirectory $quiescenceDeadline $Clock $Pause)
    $diagnostic.Actual=$snapshotNow;$diagnostic.Stage='capture-original-handles'
    $plan=@(Get-SmokeStopPlan $OwnedProcess $Ownership $snapshotNow $HashFile)
    Assert-SmokeSdkHelpersNotShared $plan
    foreach($item in $plan){
        $diagnostic.Expected=@($item.Record);$diagnostic.Actual=@($item.Record)
        $process=if($item.Record.ProcessId -eq $Ownership.ProcessId){$OwnedProcess}else{& $OpenProcess -ProcessId ([int]$item.Record.ProcessId)}
        # Force acquisition of the native kernel handle now, not after a PID can exit.
        $item | Add-Member -NotePropertyMembers @{OriginalHandle=$process;Retired=$false;OwnsHandle=($item.Record.ProcessId -ne $Ownership.ProcessId);NativeHandle=0L;HandleStartedUtc=''}
        $nativeHandle=$process.Handle
        $item.NativeHandle=$nativeHandle.ToInt64();$item.HandleStartedUtc=$process.StartTime.ToUniversalTime().ToString('O')
        if($nativeHandle -eq [IntPtr]::Zero -or $process.HasExited -or $process.Id -ne $item.Record.ProcessId -or
            [Math]::Abs(($process.StartTime.ToUniversalTime()-([DateTime]$item.Record.CreationDate).ToUniversalTime()).TotalMilliseconds) -gt 2){
            throw 'Emulator cleanup identity cannot pin the exact original kernel process handle.'
        }
    }
    $beforeGraceful=@(Read-SmokeCleanupSnapshot $Ownership $Snapshot $plan)
    $beforeGraceful=@(Wait-SmokeVerifiedStopSnapshot $OwnedProcess $Ownership $Snapshot $HashFile $beforeGraceful $plan $diagnostic $DiagnosticDirectory $quiescenceDeadline $Clock $Pause)
    Update-SmokeOriginalLifetimes $plan $beforeGraceful $false $diagnostic $quiescenceDeadline $Clock $Pause
    $gracefulDeadline=(& $Clock).AddSeconds(60);$gracefulThrew=$false
    try{& $GracefulStop -Deadline $gracefulDeadline | Out-Null}catch{$gracefulThrew=$true;$adbError=$_.Exception.Message}
    if(-not $gracefulThrew -or $OwnedProcess.HasExited){
        if(Wait-SmokeTrackedExit $plan $late $Ownership $Snapshot $OpenProcess $diagnostic $gracefulDeadline $Clock $Pause $DiagnosticDirectory 'graceful'){
            return New-SmokeCleanupResult 'adb' $plan $late $stopped $diagnostic $adbError
        }
        if($OwnedProcess.HasExited){throw 'Emulator cleanup identity graceful tracked helper exit timed out.'}
        $adbError='Graceful original root exit timed out.'
    }else{Save-SmokePhase 'graceful' $gracefulDeadline.AddSeconds(-60) $gracefulDeadline (& $Clock) 0 'ADB-ERROR' $DiagnosticDirectory}
    # A failed graceful attempt never donates unverified late processes as kill targets.
    $quiescenceDeadline=(& $Clock).AddSeconds(60)
    $fallbackSnapshot=@(Read-SmokeCleanupSnapshot $Ownership $Snapshot (@($plan)+@($late)))
    Update-SmokeOriginalLifetimes $plan $fallbackSnapshot $true $diagnostic $quiescenceDeadline $Clock $Pause -PollOnly
    $activePlan=@($plan | Where-Object {-not $_.OriginalHandle.HasExited})
    $fallbackSnapshot=@(Wait-SmokeVerifiedStopSnapshot $OwnedProcess $Ownership $Snapshot $HashFile $fallbackSnapshot $activePlan $diagnostic $DiagnosticDirectory $quiescenceDeadline $Clock $Pause)
    $fallbackDeadline=(& $Clock).AddSeconds(60)
    foreach($item in @($activePlan | Where-Object {-not $_.IndirectHelper})){
        if($item.OriginalHandle.HasExited){$item.Retired=$true;continue}
        if((& $Clock) -ge $fallbackDeadline){throw 'Emulator cleanup identity-checked stop dispatch timed out.'}
        $diagnostic.Stage='before-direct-stop'
        $latest=@(Read-SmokeCleanupSnapshot $Ownership $Snapshot $plan)
        Update-SmokeOriginalLifetimes $plan $latest $true $diagnostic $fallbackDeadline $Clock $Pause -PollOnly
        $activePlan=@($plan | Where-Object {-not $_.OriginalHandle.HasExited})
        if($item.OriginalHandle.HasExited){$item.Retired=$true;continue}
        if($stopped.Count -eq 0){$latest=@(Wait-SmokeVerifiedStopSnapshot $OwnedProcess $Ownership $Snapshot $HashFile $latest $activePlan $diagnostic $DiagnosticDirectory $quiescenceDeadline $Clock $Pause)}
        $diagnostic.Stage='before-direct-stop'
        Update-SmokeOriginalLifetimes $plan $latest ($stopped.Count -gt 0) $diagnostic $fallbackDeadline $Clock $Pause
        if($item.OriginalHandle.HasExited){$item.Retired=$true;continue}
        # If the original root exited naturally, do not require a replacement root to be live.
        if($OwnedProcess.HasExited){break}
        foreach($expected in $plan){
            if($expected.OriginalHandle.HasExited){continue}
            $diagnostic.Expected=@($expected.Record);$diagnostic.Actual=@($latest | Where-Object ProcessId -eq $expected.Record.ProcessId)
            if($expected.SdkHelperName -and (& $HashFile -Path ([string]$expected.Record.ExecutablePath)) -cne $expected.HelperSha256){throw 'Emulator cleanup identity SDK helper binary changed before stop.'}
        }
        $current=@($latest | Where-Object ProcessId -eq $item.Record.ProcessId)
        $diagnostic.Expected=@($item.Record);$diagnostic.Actual=$current
        # Re-prove ancestry and all process identities before each bounded mutation.
        $retiredIds=@($plan | Where-Object {$_.OriginalHandle.HasExited} | ForEach-Object {$_.Record.ProcessId})
        $activeSnapshot=@($latest | Where-Object {$_.ProcessId -notin $retiredIds})
        if($OwnedProcess.HasExited){break}
        $diagnostic.Expected=@($plan | ForEach-Object {$_.Record});$diagnostic.Actual=$activeSnapshot
        try{$freshPlan=@(Get-SmokeStopPlan $OwnedProcess $Ownership $activeSnapshot $HashFile)}
        catch{if($stopped.Count -gt 0 -and $OwnedProcess.HasExited -and $_.Exception.Message -ceq 'Emulator cleanup identity no longer matches the original owned process handle.'){break};throw}
        Assert-SmokeSdkHelpersNotShared $plan
        if(@($freshPlan | Where-Object {$_.Record.ProcessId -notin @($plan | ForEach-Object {$_.Record.ProcessId})}).Count -gt 0){throw 'Emulator cleanup identity acquired an unexpected descendant before stop.'}
        if(@($freshPlan | Where-Object {$_.Record.ProcessId -eq $current[0].ProcessId}).Count -ne 1){throw 'Emulator cleanup identity lost verified ancestry.'}
        if($item.OriginalHandle.HasExited){$item.Retired=$true;continue}
        $diagnostic.Expected=@($item.Record);$diagnostic.Actual=$current
        & $StopTarget -Target $current[0] -OriginalHandle $item.OriginalHandle | Out-Null
        $stopped.Add([int]$current[0].ProcessId)
        $diagnostic.Stage='await-direct-original-exit'
        if(-not(Wait-SmokeTrackedExit $plan $late $Ownership $Snapshot $OpenProcess $diagnostic $fallbackDeadline $Clock $Pause $DiagnosticDirectory 'fallback-direct' $item)){
            throw 'Emulator cleanup identity original direct target exit timed out.'
        }
        $item.Retired=$true
    }
    if(Wait-SmokeTrackedExit $plan $late $Ownership $Snapshot $OpenProcess $diagnostic $fallbackDeadline $Clock $Pause $DiagnosticDirectory 'fallback'){
        return New-SmokeCleanupResult 'identity-checked-process-fallback' $plan $late $stopped $diagnostic $adbError
    }
    throw 'Emulator cleanup identity-checked fallback total deadline timed out.'
    }catch{
        $failure=$_
        $handles=@(foreach($item in (@($plan)+@($late))){if($item.PSObject.Properties.Name -contains 'OriginalHandle'){
            $exited=$null;$handleError='';try{$exited=$item.OriginalHandle.HasExited}catch{$handleError=$_.Exception.Message}
            [ordered]@{pid=$item.Record.ProcessId;native_handle=$item.NativeHandle;started_utc=$item.HandleStartedUtc;has_exited=$exited;handle_read_error=$handleError;retired=$item.Retired}
        }})
        $record=[ordered]@{state='FAIL';stage=$diagnostic.Stage;error_type=$failure.Exception.GetType().FullName;message=$failure.Exception.Message;observed_utc=(& $Clock).ToString('O');expected=@($diagnostic.Expected | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate);actual=@($diagnostic.Actual | Select-Object ProcessId,ParentProcessId,ExecutablePath,CommandLine,CreationDate);handles=$handles;foreign_replacements=@($diagnostic.Replacements);late_observed=@($late | ForEach-Object {$_.Record})}
        $json=$record | ConvertTo-Json -Depth 8 -Compress
        $failure.Exception.Data['DvCleanupDiagnostic']=$json
        if($DiagnosticDirectory){$json | Add-Content -LiteralPath (Join-Path $DiagnosticDirectory 'cleanup-identity-diagnostics.jsonl')}
        throw $failure
    }finally{
        foreach($item in (@($plan)+@($late))){if($item.PSObject.Properties.Name -contains 'OwnsHandle' -and $item.OwnsHandle){$item.OriginalHandle.Dispose()}}
    }
}

function Get-DvSmokeTap {
    param([string]$Hierarchy,[string]$Logs,[ValidatePattern('^[A-Za-z0-9_]+$')][string]$Name,[int]$Width,[int]$Height,[switch]$AllowDisabledConfirm)
    $xmlText=[regex]::Match($Hierarchy,'(?s)<hierarchy\b.*?</hierarchy>').Value
    if(-not $xmlText){throw 'Input contract requires a fresh Android hierarchy.'}
    [xml]$xml=$xmlText
    $nodes=@($xml.SelectNodes('//node') | Where-Object { $_.GetAttribute('package') -eq $script:Package -and $_.GetAttribute('resource-id') -eq "$($script:Package):id/$Name" })
    $source='hierarchy';$line='';$context='android-hierarchy'
    if($nodes.Count -gt 1){throw 'Input contract found ambiguous hierarchy controls.'}
    if($nodes.Count -eq 1){
        if($nodes[0].GetAttribute('enabled') -ne 'true' -and -not($AllowDisabledConfirm -and $Name -eq 'Confirm')){throw 'Input contract forbids disabled hierarchy controls.'}
        $match=[regex]::Match($nodes[0].GetAttribute('bounds'),'^\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]$')
    }
    else {
        $surface=@($xml.SelectNodes('//node') | Where-Object { $_.GetAttribute('package') -eq $script:Package -and ($_.GetAttribute('resource-id') -eq "$($script:Package):id/unitySurfaceView" -or $_.GetAttribute('class') -eq 'android.view.SurfaceView') })
        if($surface.Count -eq 0){throw 'Input contract has no hierarchy target or verified Unity surface fallback.'}
        $screens=[regex]::Matches($Logs,'actual_screen=(\d+)x(\d+)')
        if($screens.Count -eq 0 -or [int]$screens[-1].Groups[1].Value -ne $Width -or [int]$screens[-1].Groups[2].Value -ne $Height){throw 'Input contract screen dimensions lack current runtime proof.'}
        $contexts=[regex]::Matches($Logs,'DV_CHALK input context=([a-z-]+)')
        if($contexts.Count -eq 0){throw 'Input contract lacks a current input context.'}
        $context=$contexts[-1].Groups[1].Value
        $snapshot=$Logs.Substring($contexts[-1].Index)
        $lines=@($snapshot -split "`n" | Where-Object {$_ -match ('DV_CHALK bounds name='+[regex]::Escape($Name)+' ')})
        if($lines.Count -ne 1){throw 'Input contract lacks target bounds in the latest input snapshot.'}
        $line=$lines[0]
        if($line -notmatch ('context='+[regex]::Escape($context)+'\b') -or $line -notmatch '\bactive=True\b' -or
            ($line -notmatch '\bactionable=True\b' -and -not($AllowDisabledConfirm -and $Name -eq 'Confirm' -and $context -eq 'game' -and $line -match '\binteractable=False\b'))){throw 'Input contract rejects inactive or covered controls.'}
        $match=[regex]::Match($line,'rect=(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?) units=px origin=top-left adb=identity')
        $source='observed-runtime-bounds'
    }
    if(-not $match.Success){throw 'Input contract has malformed or unsupported coordinates.'}
    $bounds=@(1..4 | ForEach-Object {[double]::Parse($match.Groups[$_].Value,[Globalization.CultureInfo]::InvariantCulture)})
    if($Width -le 0 -or $Height -le 0 -or $bounds[0] -lt 0 -or $bounds[1] -lt 0 -or $bounds[2] -gt $Width -or $bounds[3] -gt $Height -or $bounds[2] -le $bounds[0] -or $bounds[3] -le $bounds[1]){throw 'Input contract bounds are outside the observed screen.'}
    return [pscustomobject]@{X=[int][Math]::Round(($bounds[0]+$bounds[2])/2);Y=[int][Math]::Round(($bounds[1]+$bounds[3])/2);Bounds=$bounds;Source=$source;Context=$context;ObservedLog=$line}
}

function Get-SmokeCommandTimeout([DateTime]$Started,[DateTime]$Deadline){
    $remaining=[double]($Deadline-$Started).TotalMilliseconds
    return [int][Math]::Floor([Math]::Max([double]0,[Math]::Min([double]60000,$remaining)))
}

function Invoke-DvSmokeProcess {
    param([string]$Executable,[string[]]$Arguments,[string]$EvidenceDirectory,[int]$ExpectedExit=0,[DateTime]$Deadline=[DateTime]::MaxValue)
    $started=[DateTime]::UtcNow
    $timeout=Get-SmokeCommandTimeout $started $Deadline
    if($timeout -le 0){throw 'Smoke command deadline elapsed before process start.'}
    $start=[Diagnostics.ProcessStartInfo]::new()
    $start.FileName=$Executable;$start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $start.StandardOutputEncoding=[Text.Encoding]::UTF8;$start.StandardErrorEncoding=[Text.Encoding]::UTF8
    foreach($argument in $Arguments){$start.ArgumentList.Add($argument)}
    $process=[Diagnostics.Process]::Start($start)
    try{
        $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
        if(-not $process.WaitForExit($timeout)){$process.Kill();throw "Smoke command timed out: $Executable"}
        $record=[ordered]@{started_utc=$started.ToString('O');ended_utc=[DateTime]::UtcNow.ToString('O');executable=$Executable;args=$Arguments;exit=$process.ExitCode;stdout=$stdout.GetAwaiter().GetResult();stderr=$stderr.GetAwaiter().GetResult()}
        if($EvidenceDirectory){$record | ConvertTo-Json -Compress -Depth 5 | Add-Content -LiteralPath (Join-Path $EvidenceDirectory 'commands.jsonl')}
        if($process.ExitCode -ne $ExpectedExit){throw "Smoke command exit $($process.ExitCode), expected ${ExpectedExit}: $Executable $Arguments : $($record.stderr)"}
        return [string]$record.stdout
    }finally{$process.Dispose()}
}

function Invoke-SmokeAdb {
    param($Context,[string[]]$Arguments,[int]$ExpectedExit=0,[DateTime]$Deadline=[DateTime]::MaxValue)
    if($Context.Serial -notmatch '^emulator-[0-9]+$'){throw 'Device contract forbids physical serials.'}
    return Invoke-DvSmokeProcess -Executable $Context.Tools.Adb -Arguments (@('-s',$Context.Serial)+$Arguments) -EvidenceDirectory $Context.Evidence -ExpectedExit $ExpectedExit -Deadline $Deadline
}

function Get-SmokePid($Context){return (Invoke-SmokeAdb $Context @('shell','pidof','-s',$script:Package)).Trim()}
function Get-SmokeLogs($Context){return Invoke-SmokeAdb $Context @('logcat','-d','--pid',(Get-SmokePid $Context),'-v','threadtime')}
function Get-SmokeNetwork($Context){
    $state=[ordered]@{}
    foreach($name in @('wifi_on','mobile_data','airplane_mode_on')){$state[$name]=(Invoke-SmokeAdb $Context @('shell','settings','get','global',$name)).Trim()}
    if(@($state.Values | Where-Object {$_ -notin @('0','1')}).Count -gt 0){throw 'Network is in an unsupported transitional state.'}
    return $state
}
function Get-SmokeProtected($Context,[string]$Stage){
    $dump=Invoke-SmokeAdb $Context @('shell','dumpsys','package',$script:ProtectedPackage)
    $dump | Set-Content -LiteralPath (Join-Path $Context.Evidence "protected-$Stage.txt")
    $fields=($dump -split "`n" | Where-Object {$_ -match '^\s*(userId=|versionCode=|versionName=|dataDir=|codePath=)'}) -join "`n"
    if(-not $fields){throw 'Protected Bootstrap package must already be installed for side-by-side smoke.'}
    $stat=Invoke-SmokeAdb $Context @('shell','su','0','stat','-c','%n:%s:%Y',"/data/data/$($script:ProtectedPackage)","/data/data/$($script:ProtectedPackage)/shared_prefs")
    return [pscustomobject]@{StableFields=$fields;DirectoryStat=$stat}
}
function Save-SmokeCapture($Context,[string]$Step){
    Invoke-SmokeAdb $Context @('exec-out','uiautomator','dump','/dev/tty') | Set-Content -LiteralPath (Join-Path $Context.Evidence "$Step.hierarchy.xml")
    Invoke-SmokeAdb $Context @('logcat','-d','-v','threadtime') | Set-Content -LiteralPath (Join-Path $Context.Evidence "$Step.logcat.txt")
    Get-SmokeLogs $Context | Set-Content -LiteralPath (Join-Path $Context.Evidence "$Step.app.logcat.txt")
    $temporary="/data/local/tmp/$($Context.DevicePrefix)-$Step.png"
    Invoke-SmokeAdb $Context @('shell','screencap','-p',$temporary) | Out-Null
    Invoke-SmokeAdb $Context @('pull',$temporary,(Join-Path $Context.Evidence "$Step.png")) | Out-Null
    Invoke-SmokeAdb $Context @('shell','rm',$temporary) | Out-Null
    Invoke-SmokeAdb $Context @('shell','su','0','cat',"/data/data/$($script:Package)/shared_prefs/$($script:Package).v2.playerprefs.xml") | Set-Content -LiteralPath (Join-Path $Context.Evidence "$Step.prefs.xml")
}
function Read-SmokeState($Context,[string]$Step){
    [xml]$prefs=Get-Content -LiteralPath (Join-Path $Context.Evidence "$Step.prefs.xml") -Raw
    $node=$prefs.SelectSingleNode('//string[@name="dvoroviki.chalk_duel.training.v1"]')
    if(-not $node){throw 'Synthetic ChalkDuel save is missing.'}
    return [Uri]::UnescapeDataString($node.InnerText) | ConvertFrom-Json
}
function Assert-SmokeState($Context,[string]$Step,[int]$Count,[string]$Board='',[int]$Round=-1,[string]$Mark='',[string]$Next=''){
    $state=Read-SmokeState $Context $Step
    if(@($state.moves).Count -ne $Count -or $state.snapshot.move_count -ne $Count -or ($Board -and $state.snapshot.board -ne $Board) -or ($Round -ge 0 -and $state.round_index -ne $Round) -or ($Mark -and $state.player_mark -ne $Mark) -or ($Next -and $state.snapshot.next_player -ne $Next)){throw "Unexpected canonical state at $Step."}
    return $state
}
function Invoke-SmokeTap($Context,[string]$Name,[string]$Step,[switch]$AllowDisabledConfirm){
    $hierarchy=Invoke-SmokeAdb $Context @('exec-out','uiautomator','dump','/dev/tty')
    $hierarchy | Set-Content -LiteralPath (Join-Path $Context.Evidence "$Step.before.hierarchy.xml")
    $point=Get-DvSmokeTap -Hierarchy $hierarchy -Logs (Get-SmokeLogs $Context) -Name $Name -Width $Context.Width -Height $Context.Height -AllowDisabledConfirm:$AllowDisabledConfirm
    [ordered]@{step=$Step;target=$Name;coordinate_proof=$point} | ConvertTo-Json -Compress -Depth 6 | Add-Content -LiteralPath (Join-Path $Context.Evidence 'inputs.jsonl')
    Invoke-SmokeAdb $Context @('shell','input','tap',[string]$point.X,[string]$point.Y) | Out-Null
}
function Start-SmokeApp($Context,[string]$Step){
    Invoke-SmokeAdb $Context @('shell','am','start','-W','-n',"$($script:Package)/com.unity3d.player.UnityPlayerGameActivity") | Set-Content -LiteralPath (Join-Path $Context.Evidence "$Step.launch.txt")
    for($attempt=0;$attempt -lt 30;$attempt++){
        Start-Sleep -Milliseconds 500
        $logs=Get-SmokeLogs $Context
        if($logs -match 'DV_CHALK ready ' -and $logs -match 'DV_CHALK bounds name=Confirm '){return}
    }
    throw 'App did not reach ready with runtime bounds.'
}
function Invoke-SmokePair($Context,[string]$Cell,[string]$Step){
    Invoke-SmokeTap $Context $Cell "$Step-select";Start-Sleep -Milliseconds 400
    Invoke-SmokeTap $Context Confirm "$Step-confirm";Start-Sleep -Milliseconds 700
    Save-SmokeCapture $Context $Step
}

function Invoke-DvChalkEmulatorSmoke {
    param([string]$Repository,[string]$Apk,[string]$Evidence,[string]$Revision,[string]$LockHash,$Lock,[string]$Serial='')
    $tools=Get-DvSmokeTools -Lock $Lock
    foreach($path in @($tools.Adb,$tools.Emulator,$tools.Aapt)){if(-not(Test-Path -LiteralPath $path -PathType Leaf)){throw "Pinned smoke tool is missing: $path"}}
    $apkHash=(Get-FileHash -LiteralPath $Apk -Algorithm SHA256).Hash.ToLowerInvariant()
    $parameters=Get-Content -LiteralPath ([IO.Path]::ChangeExtension($Apk,'.parameters.json')) -Raw | ConvertFrom-Json
    $info=Get-Content -LiteralPath ([IO.Path]::ChangeExtension($Apk,'.unity-info.json')) -Raw | ConvertFrom-Json
    if($parameters.state -ne 'completed' -or $parameters.build_profile -ne 'ChalkDuel' -or $parameters.unity_exit_code -ne 0 -or $parameters.revision -ne $Revision -or $parameters.lock_sha256 -ne $LockHash -or $parameters.apk_sha256 -ne $apkHash -or $parameters.apk_size_bytes -ne (Get-Item -LiteralPath $Apk).Length -or
        $info.state -ne 'Succeeded' -or $info.build_profile -ne 'ChalkDuel' -or $info.revision -ne $Revision -or $info.lock_sha256 -ne $LockHash -or $info.apk_sha256 -ne $apkHash -or $info.total_errors -ne 0 -or $info.unexpected_warnings -ne 0 -or $info.scripting_backend -ne 'IL2CPP' -or $info.target_architectures -ne 'X86_64'){throw 'Emulator requires a completed APK bound to current clean source and immutable lock.'}
    New-Item -ItemType Directory -Path $Evidence | Out-Null
    $started=[DateTime]::UtcNow;$owned=$null;$ownership=$null;$emulatorCaptures=@();$deviceReady=$false;$deviceAuthorized=$false;$packageTouched=$false;$networkBefore=$null;$protectedBefore=$null;$networkChanged=$false;$passed=$false;$failure=$null;$summary=$null;$cleanupErrors=[Collections.Generic.List[string]]::new()
    $context=[pscustomobject]@{Tools=$tools;Serial=$Serial;Evidence=$Evidence;Width=0;Height=0;DevicePrefix=('dv-chalk-'+[Guid]::NewGuid().ToString('N'))}
    try{
        $adbVersion=Invoke-DvSmokeProcess $tools.Adb @('version') $Evidence
        if($adbVersion -notmatch [regex]::Escape($tools.AdbVersion)){throw 'Pinned adb version mismatch.'}
        $emulatorVersion=Invoke-DvSmokeProcess $tools.Emulator @('-version') $Evidence
        if($emulatorVersion -notmatch [regex]::Escape($tools.EmulatorVersion) -or $emulatorVersion -notmatch [regex]::Escape($tools.EmulatorBuildId)){throw 'Pinned emulator version/build mismatch.'}
        $badging=Invoke-DvSmokeProcess $tools.Aapt @('dump','badging',$Apk) $Evidence
        $manifest=Invoke-DvSmokeProcess $tools.Aapt @('dump','xmltree','--file','AndroidManifest.xml',$Apk) $Evidence
        $apkContract=Assert-DvSmokeApk -Badging $badging -ManifestTree $manifest
        $badging | Set-Content -LiteralPath (Join-Path $Evidence 'apk-badging.txt');$manifest | Set-Content -LiteralPath (Join-Path $Evidence 'apk-manifest-tree.txt')
        $processes=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -eq 'emulator.exe' -or $_.Name -like 'qemu-system*'} | Select-Object ProcessId,Name,CommandLine)
        $processes | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Evidence 'emulator-processes-before.json')
        if(@($processes | Where-Object {$_.CommandLine -match ('(?:-avd\s+|@)'+[regex]::Escape($tools.Avd)+'(?:\s|$)')}).Count -gt 0){throw 'The required AVD is already owned by another process; it will not be stopped or reused.'}
        $devices=Invoke-DvSmokeProcess $tools.Adb @('devices','-l') $Evidence
        $ports=if($Serial){@([int]($Serial -replace '^emulator-',''))}else{@(5554..5682 | Where-Object {$_ % 2 -eq 0})}
        $port=$null
        foreach($candidate in $ports){
            if($candidate -lt 5554 -or $candidate -gt 5682 -or $candidate % 2 -ne 0 -or $devices -match ('(?m)^emulator-'+$candidate+'\s')){continue}
            $listeners=@()
            try{foreach($value in @($candidate,($candidate+1))){$listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$value);$listener.Start();$listeners+=,$listener};$port=$candidate;break}
            catch{}
            finally{foreach($listener in $listeners){$listener.Stop()}}
        }
        if($null -eq $port){throw 'No unused emulator serial/console port is available.'}
        $context.Serial="emulator-$port"
        $arguments="-avd $($tools.Avd) -port $port -no-window -no-snapshot-save -no-boot-anim"
        $preexistingProcessIds=@(Get-CimInstance Win32_Process | ForEach-Object {[int]$_.ProcessId})
        # Console and exact SDK helpers remain indirect, identity-checked children.
        $emulatorStart=[Diagnostics.ProcessStartInfo]::new($tools.Emulator,$arguments)
        $emulatorStart.UseShellExecute=$false;$emulatorStart.CreateNoWindow=$true
        $emulatorStart.RedirectStandardOutput=$true;$emulatorStart.RedirectStandardError=$true
        $emulatorStart.RedirectStandardInput=$true
        $owned=[Diagnostics.Process]::Start($emulatorStart)
        $owned.StandardInput.Close()
        $emulatorDirectory=Split-Path -Parent $tools.Emulator
        $ownership=[pscustomobject]@{ProcessId=$owned.Id;ParentProcessId=$PID;ExecutablePath=$tools.Emulator;Arguments=$arguments;StartedUtc=$owned.StartTime.ToUniversalTime();Avd=$tools.Avd;Port=$port;AllowedDescendantExecutables=@($tools.Emulator,(Join-Path $emulatorDirectory 'qemu/windows-x86_64/qemu-system-x86_64.exe'),(Join-Path $emulatorDirectory 'qemu/windows-x86_64/qemu-system-x86_64-headless.exe'))}
        $ownership | Add-Member -NotePropertyMembers @{SdkEmulatorDirectory=$emulatorDirectory;EmulatorVersion=$tools.EmulatorVersion;EmulatorBuildId=$tools.EmulatorBuildId;PreexistingProcessIds=$preexistingProcessIds;ForeignEmulatorPresent=($processes.Count -gt 0)}
        foreach($capture in @(@('stdout',$owned.StandardOutput.BaseStream),@('stderr',$owned.StandardError.BaseStream))){
            $file=[IO.File]::Open((Join-Path $Evidence "emulator.$($capture[0]).log"),[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read)
            $emulatorCaptures+=,[pscustomobject]@{File=$file;Task=$capture[1].CopyToAsync($file)}
        }
        [ordered]@{executable=$tools.Emulator;arguments=$arguments;pid=$owned.Id;avd=$tools.Avd;serial=$context.Serial;started_utc=[DateTime]::UtcNow.ToString('O')} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Evidence 'owned-emulator.json')
        for($attempt=0;$attempt -lt 120;$attempt++){
            if($owned.HasExited){throw 'Owned emulator exited before boot.'}
            $devices=Invoke-DvSmokeProcess $tools.Adb @('devices') $Evidence
            if($devices -match ('(?m)^'+[regex]::Escape($context.Serial)+'\s+device\b')){
                if((Invoke-SmokeAdb $context @('shell','getprop','sys.boot_completed')).Trim() -eq '1'){$deviceReady=$true;break}
            }
            Start-Sleep -Seconds 1
        }
        if(-not $deviceReady){throw 'Owned emulator boot timed out.'}
        $avd=Get-DvSmokeAvdName -Output (Invoke-SmokeAdb $context @('emu','avd','name'))
        Assert-DvSmokeDevice -Serial $context.Serial -Avd $avd -Abi (Invoke-SmokeAdb $context @('shell','getprop','ro.product.cpu.abi')) -Api (Invoke-SmokeAdb $context @('shell','getprop','ro.build.version.sdk'))
        $deviceAuthorized=$true
        $size=Invoke-SmokeAdb $context @('shell','wm','size');$sizes=[regex]::Matches($size,'(?:Physical|Override) size: (\d+)x(\d+)')
        if($sizes.Count -eq 0){throw 'Cannot establish actual emulator screen dimensions.'}
        $context.Width=[int]$sizes[-1].Groups[1].Value;$context.Height=[int]$sizes[-1].Groups[2].Value
        $networkBefore=Get-SmokeNetwork $context;$protectedBefore=Get-SmokeProtected $context before
        if((Invoke-SmokeAdb $context @('shell','pm','list','packages',$script:Package)) -match [regex]::Escape($script:Package)){
            $packageTouched=$true
            Invoke-SmokeAdb $context @('shell','am','force-stop',$script:Package) | Out-Null
            Invoke-SmokeAdb $context @('uninstall',$script:Package) | Out-Null
        }
        $packageTouched=$true
        Invoke-SmokeAdb $context @('install',$Apk) | Out-Null
        $installed=(Invoke-SmokeAdb $context @('shell','pm','path',$script:Package)).Trim() -replace '^package:',''
        $installedHash=(Invoke-SmokeAdb $context @('shell','sha256sum',$installed)).Split(' ')[0]
        if($installedHash -ne $apkHash){throw 'Installed APK SHA differs from the verified APK.'}
        $installedPackage=Invoke-SmokeAdb $context @('shell','dumpsys','package',$script:Package)
        $installedPackage | Set-Content -LiteralPath (Join-Path $Evidence 'installed-package.txt')
        if($installedPackage -notmatch ('versionCode='+[regex]::Escape($apkContract.VersionCode)+'\b') -or $installedPackage -notmatch ('versionName='+[regex]::Escape($apkContract.VersionName)+'(?:\r?$|\s)')){throw 'Installed version does not match verified APK.'}
        Start-SmokeApp $context '01-cold';Save-SmokeCapture $context '01-cold'
        $cold=Assert-SmokeState $context '01-cold' 0 '.........' 0 X -Next X
        $coldLogs=Get-SmokeLogs $context
        if($cold.mode -ne 'Tutorial' -or $coldLogs -notmatch ('rules='+[regex]::Escape($info.rules_version)+' bot_policy='+[regex]::Escape($info.bot_policy_version)) -or $coldLogs -notmatch "Scripting Backend 'il2cpp', CPU 'x86_64'"){throw 'Cold runtime model/backend proof is missing.'}
        Invoke-SmokeTap $context Cell_0_0 '02-select-A';Start-Sleep -Milliseconds 400;Save-SmokeCapture $context '02-selected-A'
        Invoke-SmokeTap $context Cell_0_1 '03-select-B';Start-Sleep -Milliseconds 400;Save-SmokeCapture $context '03-selected-B'
        foreach($step in @('02-selected-A','03-selected-B')){Assert-SmokeState $context $step 0 '.........' -Next X | Out-Null}
        $selection=Get-SmokeLogs $context
        if($selection -notmatch 'select row=0 column=0 code=Accepted history=0' -or $selection -notmatch 'select row=0 column=1 code=Accepted history=0'){throw 'Selection A to B was not observed.'}
        Invoke-SmokeTap $context Confirm '04-confirm-B';Start-Sleep -Milliseconds 700;Save-SmokeCapture $context '04-confirm-B'
        $first=Assert-SmokeState $context '04-confirm-B' 2 '.X..O....' 0 X -Next X
        $firstLogs=Get-SmokeLogs $context
        if($first.moves[0].row -ne 0 -or $first.moves[0].column -ne 1 -or $first.moves[0].mark -ne 'X' -or [regex]::Matches($firstLogs,'DV_CHALK confirm code=Accepted').Count -ne 1 -or [regex]::Matches($firstLogs,'DV_CHALK bot code=Accepted').Count -ne 1){throw 'Confirm must commit B followed by exactly one bot.'}
        Invoke-SmokeTap $context Cell_0_1 '05-occupied';Start-Sleep -Milliseconds 400
        Invoke-SmokeTap $context Confirm '05-reconfirm' -AllowDisabledConfirm;Save-SmokeCapture $context '05-rejection'
        Assert-SmokeState $context '05-rejection' 2 '.X..O....' -Next X | Out-Null
        if((Get-SmokeLogs $context) -notmatch 'select row=0 column=1 code=Occupied history=2'){throw 'Occupied rejection missing.'}
        $backgroundStart=[DateTime]::UtcNow
        Invoke-SmokeAdb $context @('shell','input','keyevent','3') | Out-Null;Start-Sleep -Seconds 30
        Start-SmokeApp $context '06-background';Save-SmokeCapture $context '06-background'
        Assert-SmokeState $context '06-background' 2 '.X..O....' 0 X -Next X | Out-Null
        $backgroundSeconds=([DateTime]::UtcNow-$backgroundStart).TotalSeconds
        $oldPid=Get-SmokePid $context;Invoke-SmokeAdb $context @('shell','am','force-stop',$script:Package) | Out-Null
        Start-SmokeApp $context '07-replay';Save-SmokeCapture $context '07-replay';$newPid=Get-SmokePid $context
        Assert-SmokeState $context '07-replay' 2 '.X..O....' 0 X -Next X | Out-Null
        $restoredLogs=Get-SmokeLogs $context
        if($newPid -eq $oldPid -or $restoredLogs -notmatch 'restore status=Ready mode=Tutorial round=0 history=2' -or $restoredLogs -match 'DV_CHALK bot code=Accepted'){throw 'Process restart must restore history via replay without an extra bot.'}
        Invoke-SmokeTap $context Exit '07a-modal';Save-SmokeCapture $context '07a-modal'
        Invoke-SmokeTap $context CancelExit '07b-cancel';Invoke-SmokeTap $context Exit '07c-modal'
        Invoke-SmokeTap $context ConfirmExit '07d-start';Save-SmokeCapture $context '07d-start'
        Invoke-SmokeTap $context ContinueTechnical '07e-continue';Save-SmokeCapture $context '07e-continue'
        Assert-SmokeState $context '07e-continue' 2 '.X..O....' | Out-Null
        Invoke-SmokePair $context Cell_0_0 '08-second-pair';Assert-SmokeState $context '08-second-pair' 4 'XXO.O....' | Out-Null
        Invoke-SmokePair $context Cell_1_0 '09-terminal';$terminal=Assert-SmokeState $context '09-terminal' 6 'XXOXO.O..'
        if($terminal.snapshot.outcome -ne 'OWins'){throw 'Expected reachable terminal is missing.'}
        Invoke-SmokeTap $context Repeat '10-repeat';Start-Sleep -Milliseconds 700;Save-SmokeCapture $context '10-repeat'
        Assert-SmokeState $context '10-repeat' 1 '....X....' 1 O -Next O | Out-Null
        Invoke-SmokeTap $context MainMode '11-main';Save-SmokeCapture $context '11-main'
        $main=Assert-SmokeState $context '11-main' 0 '.........................' 2 X -Next X
        if($main.mode -ne 'Main'){throw 'Main 5x5 mode is missing.'}
        $networkChanged=$true
        Invoke-SmokeAdb $context @('shell','svc','wifi','disable') | Out-Null;Invoke-SmokeAdb $context @('shell','svc','data','disable') | Out-Null
        $offlineConnectivity=''
        for($attempt=0;$attempt -lt 20;$attempt++){Start-Sleep -Milliseconds 500;$offlineConnectivity=Invoke-SmokeAdb $context @('shell','dumpsys','connectivity');if($offlineConnectivity -match 'Active default network: none'){break}}
        $offlineConnectivity | Set-Content -LiteralPath (Join-Path $Evidence 'offline-connectivity.txt')
        if($offlineConnectivity -notmatch 'Active default network: none'){throw 'Device did not become offline.'}
        Invoke-SmokeAdb $context @('shell','am','force-stop',$script:Package) | Out-Null;Start-SmokeApp $context '12-offline'
        Invoke-SmokePair $context Cell_0_0 '12-offline';Assert-SmokeState $context '12-offline' 2 -Next X | Out-Null
        if((Get-SmokeLogs $context) -match '(?i)https?://|receipt|reward|UnityWebRequest'){throw 'Unexpected offline HTTP/receipt/reward logs.'}
        $crash=Invoke-SmokeAdb $context @('logcat','-b','crash','-d','-v','threadtime');$crash | Set-Content -LiteralPath (Join-Path $Evidence 'crash-buffer.txt')
        $allLogs=(Get-ChildItem -LiteralPath $Evidence -Filter '*.app.logcat.txt' | ForEach-Object {Get-Content -LiteralPath $_.FullName -Raw}) -join "`n"
        if($allLogs -match 'FATAL EXCEPTION|Fatal signal|ANR in|NullReferenceException|MissingReferenceException|Script.*is missing' -or $crash -match [regex]::Escape($script:Package)){throw 'App crash/fatal/ANR or missing-script evidence found.'}
        $passed=$true
        $summary=[ordered]@{schema_version=1;runner_version=$script:RunnerVersion;state='PASS';source_revision=$Revision;lock_sha256=$LockHash;apk_path=$Apk;apk_sha256=$apkHash;installed_sha256=$installedHash;package=$script:Package;serial=$context.Serial;avd=$tools.Avd;screen=@($context.Width,$context.Height);selection_before_confirm_history=0;first_player_move=$first.moves[0];first_bot_move=$first.moves[1];terminal=$terminal.snapshot;repeat_player='O';main_size=5;background_wait_seconds=30;background_cycle_seconds=$backgroundSeconds;pid_before=$oldPid;pid_after=$newPid;offline=$true;no_crash_fatal_anr=$true;started_utc=$started.ToString('O');finished_utc=[DateTime]::UtcNow.ToString('O')}
    }catch{$failure=$_;New-DvSmokeFailureRecord -Failure $failure -Revision $Revision | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Evidence 'failure.json')}
    finally{
        $cleanupPolicy=Get-DvSmokeCleanupPolicy -DeviceAuthorized $deviceAuthorized -OwnedProcessAlive ($null -ne $owned -and -not $owned.HasExited) -NetworkChanged $networkChanged -PackageTouched $packageTouched
        if($cleanupPolicy.TouchPackage){
            if($cleanupPolicy.RestoreNetwork -and $null -ne $networkBefore){foreach($service in @(@('wifi','wifi_on'),@('data','mobile_data'))){try{Invoke-SmokeAdb $context @('shell','svc',$service[0],$(if($networkBefore[$service[1]] -eq '1'){'enable'}else{'disable'})) | Out-Null}catch{$cleanupErrors.Add($_.Exception.Message)}}}
            try{Invoke-DvSmokePackageCleanup -DeviceAuthorized $deviceAuthorized -OwnedProcessAlive ($null -ne $owned -and -not $owned.HasExited) -PackageTouched $packageTouched -Adb {param([string[]]$Arguments)Invoke-SmokeAdb $context $Arguments}}catch{$cleanupErrors.Add($_.Exception.Message)}
            try{$networkAfter=Get-SmokeNetwork $context;if($null -ne $networkBefore -and ($networkBefore | ConvertTo-Json -Compress) -ne ($networkAfter | ConvertTo-Json -Compress)){throw 'Original emulator network state was not restored.'};$protectedAfter=Get-SmokeProtected $context after;if($null -ne $protectedBefore -and ($protectedBefore | ConvertTo-Json -Compress) -ne ($protectedAfter | ConvertTo-Json -Compress)){throw 'Protected Bootstrap package metadata changed.'};[ordered]@{network_before=$networkBefore;network_after=$networkAfter;protected_before=$protectedBefore;protected_after=$protectedAfter;new_package_uninstalled=$true} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Evidence 'device-cleanup.json')}catch{$cleanupErrors.Add($_.Exception.Message)}
        }
        if($cleanupPolicy.StopOwnedEmulator){
            try{Invoke-DvSmokeEmulatorCleanup -OwnedProcess $owned -Ownership $ownership -DiagnosticDirectory $Evidence -GracefulStop {param([DateTime]$Deadline)$name=Get-DvSmokeAvdName -Output (Invoke-SmokeAdb $context @('emu','avd','name') -Deadline $Deadline);if($name -ne $tools.Avd){throw 'Owned emulator AVD identity changed.'};Invoke-SmokeAdb $context @('emu','kill') -Deadline $Deadline | Out-Null} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Evidence 'emulator-stop.json')}catch{$cleanupErrors.Add($_.Exception.Message)}
        }
        foreach($capture in $emulatorCaptures){try{if($null -ne $owned -and $owned.HasExited -and -not $capture.Task.Wait(5000)){throw 'Emulator output capture timed out.'}}catch{$cleanupErrors.Add($_.Exception.Message)}finally{$capture.File.Dispose()}}
        [ordered]@{state=$(if($cleanupErrors.Count -eq 0){'PASS'}else{'FAIL'});package_touched=$packageTouched;owned_emulator_pid=$(if($null -ne $owned){$owned.Id}else{$null});owned_emulator_exited=$(if($null -ne $owned){$owned.HasExited}else{$null});primary_smoke_error=$(if($null -ne $failure){$failure.Exception.Message}else{$null});errors=@($cleanupErrors);finished_utc=[DateTime]::UtcNow.ToString('O')} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Evidence 'cleanup.json')
        if($null -ne $owned){$owned.Dispose()}
    }
    if($cleanupErrors.Count -gt 0){$primary=if($null -ne $failure){$failure.Exception.Message}else{'none'};throw "Smoke primary error: $primary. Cleanup failed: $($cleanupErrors -join '; ')"}
    if($null -ne $failure){throw $failure}
    if(-not $passed){throw 'Emulator smoke did not complete.'}
    $summary | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Evidence 'summary.json')
    return [pscustomobject]@{state='PASS';runner_version=$script:RunnerVersion;revision=$Revision;apk_sha256=$apkHash;evidence_directory=$Evidence}
}

Export-ModuleMember -Function Get-DvSmokeTools,Get-DvSmokeAvdName,New-DvSmokeFailureRecord,Assert-DvSmokeApk,Assert-DvSmokeDevice,Get-DvSmokeCleanupPolicy,Test-DvSmokeConsoleHelper,Test-DvSmokeSdkHelper,Invoke-DvSmokePackageCleanup,Invoke-DvSmokeEmulatorCleanup,Get-DvSmokeTap,Invoke-DvChalkEmulatorSmoke
