[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)][string]$ProjectPath,
    [Parameter(Mandatory = $false)][string]$SourceArchivePath,
    [Parameter(Mandatory = $false)][string]$RepositoryPath,
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [Parameter(Mandatory = $true)][ValidatePattern('^[0-9a-f]{40}$')][string]$Revision,
    [Parameter(Mandatory = $true)][ValidatePattern('^[A-Za-z0-9._-]+$')][string]$RunId,
    [Parameter(Mandatory = $true)][string]$LockPath,
    [ValidateSet('Bootstrap', 'ChalkDuel', 'MeasuredActivityDiagnostics')][string]$BuildProfile = 'Bootstrap',
    [ValidateSet('X86_64','ARM64')][string]$TargetArchitecture = 'X86_64',
    [ValidateSet('Legacy','PhysicalPrimary','PhysicalReproduction','Diagnostics')][string]$ArtifactRole = 'Legacy',
    [ValidateSet('None','AfterArm64Settings','BeforeWriteBuildInfo')][string]$InjectedFailure = 'None',
    [string]$ModelReceiptPath,
    [string]$ModelReceiptSha256,
    [string]$ModelVerificationPath,
    [string]$ModelVerificationSha256,
    [string]$ModelManifestSha256,
    [string]$ModelPdbMetaSha256,
    [string]$ModelManifestMetaSha256,
    [switch]$VerifySourceOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$targetArchitectureWasExplicit = $PSBoundParameters.ContainsKey('TargetArchitecture')

# Trust this entrypoint and the host Git executable, never an unchecked module.
# Archive A may intentionally differ from the executing checkout's HEAD B.
$bootstrapGit = (Get-Command git -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$executableGitRoot = (& $bootstrapGit -C $PSScriptRoot rev-parse --show-toplevel).Trim()
$executablePrefix = (& $bootstrapGit -C $PSScriptRoot rev-parse --show-prefix).Trim().TrimEnd('/')
if ($LASTEXITCODE -ne 0 -or $executablePrefix -ne 'build-scripts') {
    throw 'Wrapper executable source root must resolve to the canonical build-scripts/build-smoke.ps1 entrypoint.'
}
$executableRoot = [IO.Path]::GetFullPath($executableGitRoot)
$bootstrapHead = (& $bootstrapGit -C $executableRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot establish executable source provenance.' }
$executableDirty = @(& $bootstrapGit -C $executableRoot status --porcelain --untracked-files=all -- build-scripts/build-smoke.ps1 build-scripts/chalk-duel/ChalkDuelBuildTools.psm1 2>&1)
if ($LASTEXITCODE -ne 0 -or $executableDirty.Count -ne 0) { throw 'Executable wrapper/helper source is not clean before module import.' }
$trustedLockText = @(& $bootstrapGit -C $executableRoot show "${bootstrapHead}:toolchain-lock.json" 2>&1)
if ($LASTEXITCODE -ne 0) { throw 'Committed executable toolchain lock is missing.' }
$trustedGit = (($trustedLockText -join "`n") | ConvertFrom-Json).support_tools.git
if (-not [string]::Equals([IO.Path]::GetFullPath($bootstrapGit), [IO.Path]::GetFullPath([string]$trustedGit.path), [StringComparison]::OrdinalIgnoreCase) -or
    ((& $bootstrapGit --version) -join '').Trim() -ne "git version $($trustedGit.version)") { throw 'Bootstrap Git does not match the committed pinned executable/version.' }
$lockRepository = if ($SourceArchivePath) { $RepositoryPath } else { Split-Path -Parent $ProjectPath }
$expectedLockBlob = (& $bootstrapGit -C $lockRepository rev-parse "${Revision}:toolchain-lock.json").Trim()
if ($LASTEXITCODE -ne 0) { throw 'Requested revision lock is unavailable.' }
$actualLockBlob = (& $bootstrapGit hash-object --no-filters $LockPath).Trim()
if ($LASTEXITCODE -ne 0 -or $actualLockBlob -ne $expectedLockBlob) { throw 'Supplied toolchain lock does not match the requested committed lock.' }

$modulePath = Join-Path $PSScriptRoot 'chalk-duel\ChalkDuelBuildTools.psm1'
Import-Module -Name $modulePath -Force

function Invoke-GitText {
    param([string]$WorkingDirectory, [string[]]$Arguments, [string]$GitPath)
    return Invoke-DvGitText -WorkingDirectory $WorkingDirectory -Arguments $Arguments -GitPath $GitPath
}

function Get-GitArchiveCommitId {
    param([string]$ArchivePath, [string]$GitPath)
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $GitPath
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.ArgumentList.Add('get-tar-commit-id')
    $process = [Diagnostics.Process]::Start($startInfo)
    try {
        $stream = [IO.File]::OpenRead($ArchivePath)
        try { try { $stream.CopyTo($process.StandardInput.BaseStream) } catch [IO.IOException] {} }
        finally { $stream.Dispose(); try { $process.StandardInput.Close() } catch [IO.IOException] {} }
        $stdout = $process.StandardOutput.ReadToEnd().Trim()
        $stderr = $process.StandardError.ReadToEnd().Trim()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "git get-tar-commit-id failed: $stderr" }
        return $stdout
    }
    finally { $process.Dispose() }
}

function Assert-ExactInputs {
    param([string]$Root, [object[]]$Inputs, [string[]]$InputRoots)
    $expected = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($input in $Inputs) {
        $relative = Assert-DvRelativePath -Path ([string]$input.path)
        if ($expected.ContainsKey($relative)) { throw "Archive manifest duplicates input: $relative" }
        $expected.Add($relative, $input)
    }
    $actual = Get-DvFilesUnderRoots -SourceRoot $Root -InputRoots $InputRoots
    if ($actual.Count -ne $expected.Count) { throw 'Archive extracted input set does not match the Git manifest.' }
    foreach ($relative in $actual) {
        if (-not $expected.ContainsKey($relative)) { throw "Archive contains an extra extracted input: $relative" }
        $path = Join-Path $Root ($relative -replace '/', [IO.Path]::DirectorySeparatorChar)
        if ((Get-DvSha256 -Path $path) -ne [string]$expected[$relative].sha256) {
            throw "Archive extracted input SHA mismatch: $relative"
        }
    }
}

function Assert-DvBuildRequest {
    param(
        [string]$Profile,[string]$Architecture,[string]$Role,[string]$CurrentRunId,
        [string]$Failure,[bool]$SourceOnly
    )
    if($Profile-eq'MeasuredActivityDiagnostics'){
        $expected=if($SourceOnly){'diagnostics-source-arm64'}else{'diagnostics-arm64'}
        if($Architecture-ne'ARM64'-or$Role-ne'Diagnostics'-or$Failure-ne'None'-or
            $CurrentRunId-ne$expected){
            throw 'Diagnostics requires exact ARM64/Diagnostics/no-injection/run-id selector.'
        }
        return
    }
    if($Role-eq'Diagnostics'){throw 'Diagnostics role requires MeasuredActivityDiagnostics profile.'}
    if($Architecture-eq'ARM64'-and$Profile-ne'Bootstrap'){
        throw 'ARM64 is restricted to the Bootstrap build profile.'
    }
    if($Architecture-eq'X86_64'){
        if($Role-ne'Legacy'-or$Failure-ne'None'){
            throw 'X86_64 requires Legacy role without injected failures.'
        }
        return
    }
    if($Role-eq'Legacy'){throw 'ARM64 requires a physical artifact role.'}
    if($SourceOnly){
        if($Role-ne'PhysicalPrimary'-or$Failure-ne'None'-or$CurrentRunId-ne'source-check-arm64'){
            throw 'ARM64 SourceCheck requires PhysicalPrimary/source-check-arm64 without failure injection.'
        }
        return
    }
    $expectedRunId=switch($Failure){
        'AfterArm64Settings' {
            if($Role-ne'PhysicalPrimary'){throw 'AfterArm64Settings requires PhysicalPrimary.'}
            'failure-after-settings'
        }
        'BeforeWriteBuildInfo' {
            if($Role-ne'PhysicalPrimary'){throw 'BeforeWriteBuildInfo requires PhysicalPrimary.'}
            'failure-before-info'
        }
        default {if($Role-eq'PhysicalPrimary'){'physical-primary'}else{'physical-reproduction'}}
    }
    if($CurrentRunId-ne$expectedRunId){
        throw "Artifact role/failure requires RunId $expectedRunId, actual $CurrentRunId."
    }
}

function Assert-FreshBootstrapOutputFamily {
    param([string[]]$Members)
    foreach($member in $Members){
        if(-not[string]::IsNullOrWhiteSpace($member)-and(Test-Path -LiteralPath $member)){
            throw "Bootstrap output family must be fresh before any write: $member"
        }
    }
}

function Assert-DvArchitectureLock {
    param($AndroidLock,[string]$Requested,[bool]$WasExplicit)
    $legacy=[string]$AndroidLock.target_architecture
    $hasSupported=$AndroidLock.PSObject.Properties.Name-contains'supported_target_architectures'
    $supported=$(if($hasSupported){@($AndroidLock.supported_target_architectures)}else{@()})
    if($supported.Count-eq0){
        if($legacy-ne'X86_64'-or$Requested-ne'X86_64'-or$WasExplicit){
            throw 'Legacy architecture lock is valid only for omitted/default X86_64.'
        }
        return $false
    }
    if($legacy-ne'X86_64'){throw 'Legacy lock architecture must remain X86_64.'}
    if($supported.Count-ne2-or@($supported|Sort-Object -Unique).Count-ne2-or
        $supported-notcontains'X86_64'-or$supported-notcontains'ARM64'-or
        $supported-notcontains$Requested){
        throw 'Architecture lock must contain exactly one X86_64 and one ARM64.'
    }
    return $true
}

function Assert-DvPinnedFile {
    param([string]$Path,[string]$ExpectedSha,[string]$Label)
    if(-not(Test-Path -LiteralPath $Path -PathType Leaf)){throw "$Label is missing: $Path"}
    if((Get-DvSha256 -Path $Path)-ne$ExpectedSha){throw "$Label SHA-256 mismatch."}
}

function Assert-DvAndroidToolPins {
    param($AndroidLock)
    $aapt2=$AndroidLock.aapt2;$apksigner=$AndroidLock.apksigner
    if($null-eq$aapt2-or$null-eq$apksigner){throw 'Pinned aapt2/apksigner lock is incomplete.'}
    Assert-DvPinnedFile -Path ([string]$aapt2.path) -ExpectedSha ([string]$aapt2.sha256) -Label 'aapt2'
    $aaptVersion=((& ([string]$aapt2.path) version 2>&1)-join"`n").Trim()
    if($LASTEXITCODE-ne0-or$aaptVersion-ne[string]$aapt2.version){throw 'Pinned aapt2 version mismatch.'}
    Assert-DvPinnedFile -Path ([string]$apksigner.wrapper_path) `
        -ExpectedSha ([string]$apksigner.wrapper_sha256) -Label 'apksigner wrapper'
    Assert-DvPinnedFile -Path ([string]$apksigner.jar_path) `
        -ExpectedSha ([string]$apksigner.jar_sha256) -Label 'apksigner jar'
    Assert-DvPinnedFile -Path ([string]$apksigner.java_path) `
        -ExpectedSha ([string]$apksigner.java_sha256) -Label 'apksigner Java'
    if([string]$apksigner.invocation-ne'java -jar'){throw 'Unsupported apksigner invocation contract.'}
    $signerVersion=((& ([string]$apksigner.java_path) -jar ([string]$apksigner.jar_path) version 2>&1)-join"`n").Trim()
    if($LASTEXITCODE-ne0-or$signerVersion-ne[string]$apksigner.version){
        throw 'Pinned apksigner version mismatch.'
    }
}

function Get-DvAapt2Evidence {
    param(
        $AndroidLock,[string]$ApkPath,[string]$BadgingPath,[string]$PermissionsPath,
        [string]$ExpectedBuildId,[int]$ExpectedVersionCode,[string]$Architecture,
        [string]$ExpectedPackage
    )
    if((Test-Path -LiteralPath $BadgingPath)-or(Test-Path -LiteralPath $PermissionsPath)){
        throw 'aapt2 evidence paths must be fresh.'
    }
    $aapt2=[string]$AndroidLock.aapt2.path
    $badging=@(& $aapt2 dump badging $ApkPath 2>&1);$badgingExit=$LASTEXITCODE
    $badging|Set-Content -LiteralPath $BadgingPath -Encoding utf8
    $permissions=@(& $aapt2 dump permissions $ApkPath 2>&1);$permissionsExit=$LASTEXITCODE
    $permissions|Set-Content -LiteralPath $PermissionsPath -Encoding utf8
    if($badgingExit-ne0-or$permissionsExit-ne0){throw 'aapt2 inspection failed.'}
    $text=$badging-join"`n"
    $package=[regex]::Match($text,"package: name='([^']+)' versionCode='([^']+)' versionName='([^']+)'")
    if(-not$package.Success-or$package.Groups[1].Value-ne$ExpectedPackage-or
        [int]$package.Groups[2].Value-ne$ExpectedVersionCode-or
        $package.Groups[3].Value-ne$ExpectedBuildId){
        throw 'aapt2 package/build identity mismatch.'
    }
    $native=@($badging|Where-Object{$_-match'^native-code:'})
    $expectedNative=if($Architecture-eq'ARM64'){"native-code: 'arm64-v8a'"}else{"native-code: 'x86_64'"}
    if($native.Count-ne1-or$native[0].Trim()-ne$expectedNative){throw 'aapt2 native-code mismatch.'}
    if(@($badging|Where-Object{$_.Trim()-eq"minSdkVersion:'31'"}).Count-ne1-or
        @($badging|Where-Object{$_.Trim()-eq"targetSdkVersion:'36'"}).Count-ne1){
        throw 'aapt2 SDK contract mismatch.'
    }
    $internetCount=@($permissions|Where-Object{$_-match'android\.permission\.INTERNET'}).Count
    if($internetCount-ne0){throw 'Bootstrap APK must not request INTERNET.'}
    $motionCount=@($permissions|Where-Object{$_-match'android\.permission\.ACTIVITY_RECOGNITION'}).Count
    if($ExpectedPackage-eq'com.dvoroviki.measurelab'-and$motionCount-ne1){
        throw 'Diagnostics APK must request ACTIVITY_RECOGNITION exactly once.'
    }
    $result=[ordered]@{
        badging_path=$BadgingPath;badging_sha256=Get-DvSha256 -Path $BadgingPath
        permissions_path=$PermissionsPath;permissions_sha256=Get-DvSha256 -Path $PermissionsPath
        package=$package.Groups[1].Value;version_code=[int]$package.Groups[2].Value
        version_name=$package.Groups[3].Value;native_code=$expectedNative
        min_sdk=31;target_sdk=36;internet_permission_count=$internetCount
    }
    if($ExpectedPackage-eq'com.dvoroviki.measurelab'){
        $result['motion_permission_count']=$motionCount
    }
    return $result
}

function Get-DvUnityContractErrors {
    param(
        $UnityInfo,[int]$UnityExitCode,[string]$ExpectedBuildId,[string]$ExpectedRevision,
        [string]$ExpectedRunId,[string]$ExpectedProfile,[string]$ExpectedArchitecture,
        [string]$ExpectedRole,[string]$ExpectedFailure,[int]$ExpectedVersionCode,
        [bool]$ApkExists,[string]$ApkSha256
    )
    $errors=[Collections.Generic.List[string]]::new()
    if($null-eq$UnityInfo){
        $errors.Add('UnityInfo is missing.')
        return @($errors)
    }
    $required=@('state','distributable','failure_stage','primary_error','restoration_state',
        'restoration_error','requested_injected_failure','injection_reached','reached_stage',
        'observed_target_architectures','partial_apk_exists','partial_apk_sha256','apk_sha256',
        'build_id','revision','run_id','build_profile','target_architecture','target_architectures',
        'artifact_role','version_code')
    $missing=@($required|Where-Object{$UnityInfo.PSObject.Properties.Name-notcontains$_})
    if($missing.Count-ne0){
        $errors.Add("Modern UnityInfo fields are missing: $($missing-join', ')")
        return @($errors)
    }
    $invalidBoolean=@('distributable','injection_reached','partial_apk_exists'|Where-Object{
        -not($UnityInfo.PSObject.Properties[$_].Value-is[bool])
    })
    $stringFields=@('state','failure_stage','primary_error','restoration_state','restoration_error',
        'requested_injected_failure','reached_stage','observed_target_architectures','build_id',
        'revision','run_id','build_profile','target_architecture','target_architectures','artifact_role')
    $invalidString=@($stringFields|Where-Object{
        -not($UnityInfo.PSObject.Properties[$_].Value-is[string])
    })
    $invalidNullableString=@('partial_apk_sha256','apk_sha256'|Where-Object{
        $value=$UnityInfo.PSObject.Properties[$_].Value
        $null-ne$value-and-not($value-is[string])
    })
    $versionValue=$UnityInfo.PSObject.Properties['version_code'].Value
    if($invalidBoolean.Count-ne0-or$invalidString.Count-ne0-or
        $invalidNullableString.Count-ne0-or
        -not($versionValue-is[int]-or$versionValue-is[long])){
        $errors.Add('Modern UnityInfo contains invalid JSON field types.')
        return @($errors)
    }
    if($UnityInfo.build_id-ne$ExpectedBuildId-or$UnityInfo.revision-ne$ExpectedRevision-or
        $UnityInfo.run_id-ne$ExpectedRunId-or$UnityInfo.build_profile-ne$ExpectedProfile-or
        $UnityInfo.target_architecture-ne$ExpectedArchitecture-or
        $UnityInfo.artifact_role-ne$ExpectedRole){
        $errors.Add('UnityInfo build identity mismatch.')
    }
    if($ExpectedArchitecture-eq'ARM64'-and[int]$UnityInfo.version_code-ne$ExpectedVersionCode){
        $errors.Add('UnityInfo physical versionCode mismatch.')
    }
    if($UnityExitCode-ne0-and($UnityInfo.state-eq'Succeeded'-or[bool]$UnityInfo.distributable)){
        $errors.Add('Nonzero Unity exit cannot publish success/distributable metadata.')
    }
    if($ExpectedFailure-ne'None'){
        if($UnityExitCode-eq0){
            $errors.Add('Expected injected failure requires a nonzero Unity exit.')
        }
        $expectedPrimary="Injected failure: $ExpectedFailure"
        if($UnityInfo.state-ne'Failed'-or[bool]$UnityInfo.distributable-or
            $UnityInfo.failure_stage-ne$ExpectedFailure-or
            $UnityInfo.requested_injected_failure-ne$ExpectedFailure-or
            -not[bool]$UnityInfo.injection_reached-or
            $UnityInfo.reached_stage-ne$ExpectedFailure-or
            $UnityInfo.observed_target_architectures-ne$ExpectedArchitecture-or
            $UnityInfo.primary_error-cne$expectedPrimary-or
            $UnityInfo.restoration_state-ne'PASS'){
            $errors.Add('Injected failure UnityInfo reached-state contract mismatch.')
        }
        $expectedPartial=$ExpectedFailure-eq'BeforeWriteBuildInfo'
        if([bool]$UnityInfo.partial_apk_exists-ne$expectedPartial-or$ApkExists-ne$expectedPartial){
            $errors.Add('Injected failure partial APK presence mismatch.')
        }elseif($expectedPartial){
            if($UnityInfo.partial_apk_sha256-ne$ApkSha256-or
                $UnityInfo.partial_apk_sha256-notmatch'^[0-9a-f]{64}$'){
                $errors.Add('Injected failure partial APK SHA mismatch.')
            }
        }elseif($null-ne$UnityInfo.partial_apk_sha256){
            $errors.Add('Injected failure partial APK SHA must be null when absent.')
        }
    }elseif($UnityExitCode-eq0){
        if(-not$ApkExists-or$ApkSha256-notmatch'^[0-9a-f]{64}$'){
            $errors.Add('Exit-zero Bootstrap requires a final APK with lowercase SHA-256.')
        }
        if($UnityInfo.state-ne'BuiltPendingValidation'-or[bool]$UnityInfo.distributable-or
            $UnityInfo.failure_stage-ne'None'-or$UnityInfo.restoration_state-ne'PASS'-or
            $UnityInfo.reached_stage-ne'WrapperValidationPending'-or
            $UnityInfo.requested_injected_failure-ne'None'-or
            [bool]$UnityInfo.injection_reached-or
            $UnityInfo.observed_target_architectures-ne$ExpectedArchitecture-or
            $UnityInfo.target_architectures-ne$ExpectedArchitecture-or
            $UnityInfo.primary_error-cne''-or$UnityInfo.restoration_error-cne''-or
            [bool]$UnityInfo.partial_apk_exists-or$null-ne$UnityInfo.partial_apk_sha256-or
            $UnityInfo.apk_sha256-ne$ApkSha256-or$UnityInfo.apk_sha256-notmatch'^[0-9a-f]{64}$'){
            $errors.Add('Pending-success UnityInfo contract mismatch.')
        }
    }
    return @($errors)
}

function Set-DvBootstrapFinalMetadata {
    param($UnityInfo,[Collections.IDictionary]$Summary,[int]$UnityExitCode,[string[]]$ContractErrors)
    $originalState=$(if($null-ne$UnityInfo-and
        $UnityInfo.PSObject.Properties.Name-contains'state'){[string]$UnityInfo.state}else{$null})
    $originalDistributable=$(if($null-ne$UnityInfo-and
        $UnityInfo.PSObject.Properties.Name-contains'distributable'){
        $UnityInfo.PSObject.Properties['distributable'].Value
    }else{$null})
    $Summary['wrapper_original_state']=$originalState
    $Summary['wrapper_original_distributable']=$originalDistributable
    $promote=$UnityExitCode-eq0-and$ContractErrors.Count-eq0-and$null-ne$UnityInfo
    if($null-eq$UnityInfo){
        $Summary.state='failed';$Summary.distributable=$false
        $Summary['wrapper_validation_state']='FAIL'
        return [pscustomobject]@{unity_info=$null;promoted=$false}
    }
    $UnityInfo|Add-Member -NotePropertyName wrapper_original_state `
        -NotePropertyValue $originalState -Force
    $UnityInfo|Add-Member -NotePropertyName wrapper_original_distributable `
        -NotePropertyValue $originalDistributable -Force
    if($promote){
        $UnityInfo|Add-Member -NotePropertyName state -NotePropertyValue 'Succeeded' -Force
        $UnityInfo|Add-Member -NotePropertyName distributable -NotePropertyValue $true -Force
        $UnityInfo|Add-Member -NotePropertyName reached_stage `
            -NotePropertyValue 'SuccessReady' -Force
        $UnityInfo|Add-Member -NotePropertyName wrapper_validation_state `
            -NotePropertyValue 'PASS' -Force
        $Summary.state='completed';$Summary.distributable=$true
        $Summary.reached_stage='SuccessReady';$Summary['wrapper_validation_state']='PASS'
    }else{
        $UnityInfo|Add-Member -NotePropertyName state `
            -NotePropertyValue $(if($UnityExitCode-ne0){'Failed'}else{'BuiltPendingValidation'}) -Force
        $UnityInfo|Add-Member -NotePropertyName distributable -NotePropertyValue $false -Force
        if($UnityInfo.PSObject.Properties.Name-notcontains'reached_stage'){
            $UnityInfo|Add-Member -NotePropertyName reached_stage -NotePropertyValue 'Unknown' -Force
        }
        $UnityInfo|Add-Member -NotePropertyName wrapper_validation_state `
            -NotePropertyValue 'FAIL' -Force
        $Summary.state='failed';$Summary.distributable=$false
        $Summary['wrapper_validation_state']='FAIL'
    }
    return [pscustomobject]@{unity_info=$UnityInfo;promoted=$promote}
}

function Get-DvLegacyUnityInfoState($UnityInfo){
    if($null-eq$UnityInfo-or$UnityInfo.PSObject.Properties.Name-notcontains'state'){
        return $null
    }
    return [string]$UnityInfo.state
}

function Get-DvOptionalProperty($Object,[string]$Name,$DefaultValue){
    if($null-eq$Object-or$Object.PSObject.Properties.Name-notcontains$Name){
        return $DefaultValue
    }
    return $Object.PSObject.Properties[$Name].Value
}

function Get-DvPhysicalVersionCode {
    param([string]$CurrentRevision,[string]$Role)
    if($Role-eq'Diagnostics'){return 1}
    $base=[Convert]::ToUInt32($CurrentRevision.Substring(0,7),16)-band0x0FFFFFFF
    $ordinal=if($Role-eq'PhysicalPrimary'){1}elseif($Role-eq'PhysicalReproduction'){2}else{
        throw 'Physical version code requires a physical artifact role.'
    }
    return [int]($base*2+$ordinal)
}

function Get-DvBuildId {
    param([string]$CurrentRevision,[string]$CurrentRunId,[string]$Profile)
    if($Profile-eq'MeasuredActivityDiagnostics'){
        return "dv-t002-$CurrentRevision-diagnostics-arm64"
    }
    $prefix=if($Profile-eq'ChalkDuel'){'dv-t011'}else{'dv-t001'}
    return "$prefix-$($CurrentRevision.Substring(0,8))-$CurrentRunId"
}

function Get-DvSourceAttestationBuildId {
    param([string]$CurrentRevision,[string]$CurrentRunId,[string]$Profile)
    if($Profile-eq'MeasuredActivityDiagnostics'){
        return Get-DvBuildId -CurrentRevision $CurrentRevision -CurrentRunId $CurrentRunId -Profile $Profile
    }
    return "dv-t001-$($CurrentRevision.Substring(0,8))-$CurrentRunId"
}

function Get-DvLegacyVersionCode {
    param([string]$CurrentRevision,[string]$CurrentRunId)
    [uint64]$hash=2166136261
    foreach($character in ($CurrentRevision+':'+$CurrentRunId).ToCharArray()){
        [uint64]$xor=$hash-bxor[uint64][int][char]$character
        $hash=[uint64](($xor*[uint64]16777619)%[uint64]4294967296)
    }
    return [int](($hash%2000000000)+1)
}

function Assert-DvBootstrapModelPins {
    param(
        [string]$RepositoryRoot,[string]$CurrentRevision,[string]$RepositoryTree,
        [string]$CurrentModelTree,[string]$ReceiptPath,[string]$ReceiptSha256,
        [string]$VerificationPath,[string]$VerificationSha256,[string]$ManifestSha256,
        [string]$PdbMetaSha256,[string]$ManifestMetaSha256
    )
    foreach($sha in @($ReceiptSha256,$VerificationSha256,$ManifestSha256,
        $PdbMetaSha256,$ManifestMetaSha256)){
        if($sha-notmatch'^[0-9a-f]{64}$'){throw 'Explicit model pins require lowercase SHA-256.'}
    }
    $allowedRoot=[IO.Path]::GetFullPath((Join-Path $RepositoryRoot 'builds/DV-ANDROID001-BUILD'))
    $receipt=[IO.Path]::GetFullPath($ReceiptPath)
    $verification=[IO.Path]::GetFullPath($VerificationPath)
    foreach($path in @($receipt,$verification)){
        if(-not$path.StartsWith($allowedRoot+[IO.Path]::DirectorySeparatorChar,
            [StringComparison]::OrdinalIgnoreCase)-or
            -not(Test-Path -LiteralPath $path -PathType Leaf)){
            throw 'Explicit model receipt path must be a file in the owned BUILD evidence family.'
        }
    }
    if((Get-DvSha256 -Path $receipt)-ne$ReceiptSha256){throw 'Explicit model receipt SHA mismatch.'}
    if((Get-DvSha256 -Path $verification)-ne$VerificationSha256){
        throw 'Explicit model verification SHA mismatch.'
    }
    $receiptValue=Get-Content -LiteralPath $receipt -Raw|ConvertFrom-Json
    $verificationValue=Get-Content -LiteralPath $verification -Raw|ConvertFrom-Json
    if($receiptValue.state-ne'materialized'-or$receiptValue.revision-ne$CurrentRevision-or
        $receiptValue.repository_tree-ne$RepositoryTree-or
        $receiptValue.model_tree-ne$CurrentModelTree-or
        $receiptValue.source_mode-ne'git_checkout'-or
        [int]$receiptValue.input_count-ne112-or
        $receiptValue.sdk-ne'10.0.401'-or
        $receiptValue.product_version-ne"1.0.0+$CurrentRevision"-or
        $receiptValue.rules_version-ne'chalk-duel-0.1.0'-or
        $receiptValue.bot_policy_version-ne'teaching-bot-0.1.0'-or
        -not[string]::IsNullOrWhiteSpace([string]$receiptValue.test_mode)-or
        $verificationValue.state-ne'verified'-or
        $verificationValue.revision-ne$CurrentRevision-or
        $verificationValue.repository_tree-ne$RepositoryTree-or
        $verificationValue.model_tree-ne$CurrentModelTree-or
        $verificationValue.source_mode-ne'git_checkout'-or
        [int]$verificationValue.input_count-ne112-or
        [int]$verificationValue.input_count-ne@($verificationValue.inputs).Count-or
        [int]$receiptValue.input_count-ne[int]$verificationValue.input_count-or
        $receiptValue.verify_receipt_sha256-ne$VerificationSha256-or
        $receiptValue.manifest_sha256-ne$ManifestSha256){
        throw 'Explicit model receipt/verification identity mismatch.'
    }
    $receiptVerificationPath=[IO.Path]::GetFullPath([string]$receiptValue.verify_receipt)
    if(-not[string]::Equals($receiptVerificationPath,$verification,
        [StringComparison]::OrdinalIgnoreCase)){
        throw 'Model receipt points to a different verification receipt.'
    }
    $modelRoot=[IO.Path]::GetFullPath(
        (Join-Path $RepositoryRoot 'client/Assets/Dvoroviki/Arenas/ChalkDuel/Model'))
    $producer=@('ChalkDuel.dll','ChalkDuel.dll.meta','ChalkDuel.pdb','ChalkDuel.model-build.json')
    $all=@($producer+@('ChalkDuel.pdb.meta','ChalkDuel.model-build.json.meta'))
    $entries=@(Get-ChildItem -LiteralPath $modelRoot -Force)
    $unexpected=@($entries|Where-Object{$_.PSIsContainer-or(
        $_.Name-ne'.gitignore'-and$all-notcontains$_.Name)})
    if($unexpected.Count-ne0){throw "Unexpected prepared model entry: $($unexpected.Name-join', ')"}
    $actual=@($all|Where-Object{Test-Path -LiteralPath (Join-Path $modelRoot $_) -PathType Leaf})
    if(@(Compare-Object ($all|Sort-Object) ($actual|Sort-Object)).Count-ne0){
        throw 'Prepared model component must contain exact producer4 and Unity2 files.'
    }
    $manifestPath=Join-Path $modelRoot 'ChalkDuel.model-build.json'
    if((Get-DvSha256 -Path $manifestPath)-ne$ManifestSha256){throw 'Explicit model manifest SHA mismatch.'}
    $manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
    if($manifest.revision-ne$CurrentRevision-or$manifest.repository_tree-ne$RepositoryTree-or
        $manifest.model_tree-ne$CurrentModelTree-or$manifest.source_mode-ne'git_checkout'-or
        $manifest.product_version-ne"1.0.0+$CurrentRevision"-or
        $manifest.sdk-ne'10.0.401'-or$manifest.rules_version-ne'chalk-duel-0.1.0'-or
        $manifest.bot_policy_version-ne'teaching-bot-0.1.0'-or
        [int]$manifest.input_count-ne112-or
        [int]$manifest.input_count-ne@($manifest.inputs).Count-or
        ($manifest.inputs|ConvertTo-Json -Depth 12 -Compress)-cne
            ($verificationValue.inputs|ConvertTo-Json -Depth 12 -Compress)){
        throw 'Prepared model manifest identity/input mismatch.'
    }
    $files=[ordered]@{}
    foreach($name in $all){
        $path=Join-Path $modelRoot $name
        $files[$name]=[ordered]@{bytes=(Get-Item $path).Length;sha256=Get-DvSha256 -Path $path}
    }
    if($files['ChalkDuel.pdb.meta'].sha256-ne$PdbMetaSha256-or
        $files['ChalkDuel.model-build.json.meta'].sha256-ne$ManifestMetaSha256){
        throw 'Prepared model Unity import meta SHA mismatch.'
    }
    foreach($name in $producer){
        $recordProperty=$receiptValue.generated_files.PSObject.Properties[$name]
        $record=if($null-ne$recordProperty){$recordProperty.Value}else{$null}
        if($null-eq$record-or[long]$record.bytes-ne[long]$files[$name].bytes-or
            $record.sha256-ne$files[$name].sha256){
            throw "Prepared model producer receipt mismatch: $name"
        }
    }
    $dll=Join-Path $modelRoot 'ChalkDuel.dll';$pdb=Join-Path $modelRoot 'ChalkDuel.pdb'
    if(-not[string]::Equals([IO.Path]::GetFullPath([string]$manifest.dll_path),
        [IO.Path]::GetFullPath($dll),[StringComparison]::OrdinalIgnoreCase)-or
        -not[string]::Equals([IO.Path]::GetFullPath([string]$manifest.pdb_path),
            [IO.Path]::GetFullPath($pdb),[StringComparison]::OrdinalIgnoreCase)-or
        [long]$manifest.dll_size_bytes-ne[long]$files['ChalkDuel.dll'].bytes-or
        $manifest.dll_sha256-ne$files['ChalkDuel.dll'].sha256-or
        $manifest.pdb_sha256-ne$files['ChalkDuel.pdb'].sha256-or
        (Get-Content (Join-Path $modelRoot 'ChalkDuel.dll.meta') -Raw)-notmatch
            'guid:\s*8c2f9db4898a4a6c9fd34c56e923711b'-or
        (Get-Item $dll).VersionInfo.ProductVersion-ne"1.0.0+$CurrentRevision"){
        throw 'Prepared model binary/path/size/hash/meta GUID mismatch.'
    }
    return [ordered]@{
        receipt_path=$receipt;receipt_sha256=$ReceiptSha256
        verification_path=$verification;verification_sha256=$VerificationSha256
        manifest_path=$manifestPath;manifest_sha256=$ManifestSha256
        producer_revision=$CurrentRevision;repository_tree=$RepositoryTree
        model_tree=$CurrentModelTree;input_count=[int]$verificationValue.input_count;files=$files
    }
}

function Copy-DvBootstrapModelComponent {
    param(
        [string]$RepositoryRoot,[string]$DestinationRoot,[string]$CurrentRevision,
        [string]$RepositoryTree,[string]$CurrentModelTree,$TrustedModel
    )
    $names=@('ChalkDuel.dll','ChalkDuel.dll.meta','ChalkDuel.pdb',
        'ChalkDuel.model-build.json','ChalkDuel.pdb.meta','ChalkDuel.model-build.json.meta')
    $sourceRoot=Join-Path $RepositoryRoot 'client/Assets/Dvoroviki/Arenas/ChalkDuel/Model'
    $destination=Join-Path $DestinationRoot 'client/Assets/Dvoroviki/Arenas/ChalkDuel/Model'
    $entries=@(Get-ChildItem -LiteralPath $sourceRoot -Force)
    $unexpected=@($entries|Where-Object{$_.PSIsContainer-or(
        $_.Name-ne'.gitignore'-and$names-notcontains$_.Name)})
    if($unexpected.Count-ne0){throw "Unexpected prepared model entry: $($unexpected.Name-join', ')"}
    $actual=@($names|Where-Object{Test-Path -LiteralPath (Join-Path $sourceRoot $_) -PathType Leaf})
    if(@(Compare-Object ($names|Sort-Object) ($actual|Sort-Object)).Count-ne0){
        throw 'Prepared model component must contain exact producer4 and Unity2 files.'
    }
    $manifestPath=Join-Path $sourceRoot 'ChalkDuel.model-build.json'
    $manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
    if($manifest.revision-ne$CurrentRevision-or$manifest.repository_tree-ne$RepositoryTree-or
        $manifest.model_tree-ne$CurrentModelTree-or$manifest.product_version-ne"1.0.0+$CurrentRevision"){
        throw 'Prepared model manifest does not bind the requested source identity.'
    }
    New-Item -ItemType Directory -Path $destination -Force|Out-Null
    $files=[ordered]@{}
    foreach($name in $names){
        $source=Join-Path $sourceRoot $name;$target=Join-Path $destination $name
        if(Test-Path -LiteralPath $target){throw "Verified archive model target is not fresh: $target"}
        Copy-Item -LiteralPath $source -Destination $target
        $sourceSha=Get-DvSha256 -Path $source;$targetSha=Get-DvSha256 -Path $target
        $trusted=$TrustedModel.files[$name]
        if($null-eq$trusted-or$sourceSha-ne$targetSha-or$sourceSha-ne$trusted.sha256-or
            (Get-Item $target).Length-ne[long]$trusted.bytes){
            throw "Prepared model copy pin mismatch: $name"
        }
        $files[$name]=[ordered]@{bytes=(Get-Item $target).Length;sha256=$targetSha}
    }
    return [ordered]@{
        producer_revision=$CurrentRevision;repository_tree=$RepositoryTree;model_tree=$CurrentModelTree
        manifest_sha256=Get-DvSha256 -Path $manifestPath
        receipt_sha256=$TrustedModel.receipt_sha256
        verification_sha256=$TrustedModel.verification_sha256;files=$files
    }
}

$resolvedLock = (Resolve-Path -LiteralPath $LockPath).Path
$resolvedOutput = [IO.Path]::GetFullPath($OutputPath)
if ([IO.Path]::GetExtension($resolvedOutput) -ne '.apk') { throw 'OutputPath must end with .apk.' }
$outputDirectory = Split-Path -Parent $resolvedOutput
$logPath = [IO.Path]::ChangeExtension($resolvedOutput, '.unity.log')
$parametersPath = [IO.Path]::ChangeExtension($resolvedOutput, '.parameters.json')
$unityInfoPath = [IO.Path]::ChangeExtension($resolvedOutput, '.unity-info.json')
$sourceAttestationPath = [IO.Path]::ChangeExtension($resolvedOutput, '.source-attestation.json')
$plannedEvidencePath = if($BuildProfile-in@('Bootstrap','MeasuredActivityDiagnostics')){
    Join-Path $outputDirectory 'source-evidence.json'
}else{[IO.Path]::ChangeExtension($resolvedOutput, '.source-evidence.json')}
$verifiedSourceRoot = if($SourceArchivePath){Join-Path $outputDirectory "verified-source-$RunId"}else{$null}
Assert-DvBuildRequest -Profile $BuildProfile -Architecture $TargetArchitecture `
    -Role $ArtifactRole -CurrentRunId $RunId -Failure $InjectedFailure `
    -SourceOnly ([bool]$VerifySourceOnly)
if ($BuildProfile -eq 'ChalkDuel') {
    foreach ($path in @($resolvedOutput,$logPath,$parametersPath,$unityInfoPath,$sourceAttestationPath,$plannedEvidencePath)) {
        if (Test-Path -LiteralPath $path) { throw "ChalkDuel output path must be fresh before any write: $path" }
    }
}
else{
    Assert-FreshBootstrapOutputFamily -Members @(
        $resolvedOutput,$logPath,$parametersPath,$unityInfoPath,$sourceAttestationPath,
        $SourceArchivePath,$plannedEvidencePath,$verifiedSourceRoot,
        [IO.Path]::ChangeExtension($resolvedOutput,'.aapt2.badging.txt'),
        [IO.Path]::ChangeExtension($resolvedOutput,'.aapt2.permissions.txt')
    )
}

$gitPath = Get-DvPinnedGit -LockPath $resolvedLock
$externalLockHash = Get-DvSha256 -Path $resolvedLock
$lock = Get-Content -LiteralPath $resolvedLock -Raw | ConvertFrom-Json
$modernArchitectureLock=$false
if($BuildProfile-in@('Bootstrap','MeasuredActivityDiagnostics')){
    $modernArchitectureLock=Assert-DvArchitectureLock `
        -AndroidLock $lock.android_build_toolchain -Requested $TargetArchitecture `
        -WasExplicit $targetArchitectureWasExplicit
    if($modernArchitectureLock){Assert-DvAndroidToolPins -AndroidLock $lock.android_build_toolchain}
}
$trustedModel=$null
if($BuildProfile-eq'Bootstrap'-and$TargetArchitecture-eq'ARM64'){
    foreach($value in @($ModelReceiptPath,$ModelReceiptSha256,$ModelVerificationPath,
        $ModelVerificationSha256,$ModelManifestSha256,$ModelPdbMetaSha256,
        $ModelManifestMetaSha256)){
        if([string]::IsNullOrWhiteSpace([string]$value)){
            throw 'ARM64 Bootstrap requires explicit model receipt, verification, and manifest pins.'
        }
    }
    $pinRepositoryRoot=Get-DvCanonicalPath -Path (
        Invoke-GitText -WorkingDirectory $lockRepository -GitPath $gitPath `
            -Arguments @('rev-parse','--show-toplevel'))
    $pinRepositoryTree=Invoke-GitText -WorkingDirectory $pinRepositoryRoot -GitPath $gitPath `
        -Arguments @('rev-parse',"${Revision}^{tree}")
    $pinModelTree=Invoke-GitText -WorkingDirectory $pinRepositoryRoot -GitPath $gitPath `
        -Arguments @('rev-parse',"${Revision}:domain/ChalkDuel")
    $trustedModel=Assert-DvBootstrapModelPins -RepositoryRoot $pinRepositoryRoot `
        -CurrentRevision $Revision -RepositoryTree $pinRepositoryTree `
        -CurrentModelTree $pinModelTree -ReceiptPath $ModelReceiptPath `
        -ReceiptSha256 $ModelReceiptSha256 -VerificationPath $ModelVerificationPath `
        -VerificationSha256 $ModelVerificationSha256 -ManifestSha256 $ModelManifestSha256 `
        -PdbMetaSha256 $ModelPdbMetaSha256 -ManifestMetaSha256 $ModelManifestMetaSha256
}
$chalkInputRoots = @(
    'domain/ChalkDuel',
    'domain/global.json',
    'domain/NuGet.Config',
    'build-scripts/build-smoke.ps1',
    'build-scripts/prepare-chalk-duel-model.ps1',
    'build-scripts/chalk-duel',
    'client/Assets/Dvoroviki/Arenas/ChalkDuel',
    'client/Packages',
    'client/ProjectSettings',
    'toolchain-lock.json'
)
$sourceVerification = $null
$gitRoot = $null
$modelTree = $null
$sourceEvidencePath = $null
$sourceEvidenceSha256 = $null
$generatedDllSha256 = $null
$modelComponent = $null

if (-not [string]::IsNullOrWhiteSpace($SourceArchivePath)) {
    if (-not [string]::IsNullOrWhiteSpace($ProjectPath)) { throw 'Use ProjectPath for a Git checkout or SourceArchivePath for a Git archive, not both.' }
    if ([string]::IsNullOrWhiteSpace($RepositoryPath)) { throw 'RepositoryPath is required when SourceArchivePath is supplied.' }
    $resolvedRepository = (Resolve-Path -LiteralPath $RepositoryPath).Path
    $gitRoot = Get-DvCanonicalPath -Path (Invoke-GitText -WorkingDirectory $resolvedRepository -GitPath $gitPath -Arguments @('rev-parse','--show-toplevel'))
    if ((Invoke-GitText -WorkingDirectory $gitRoot -GitPath $gitPath -Arguments @('cat-file','-t',$Revision)) -ne 'commit') { throw "Source revision is not an available Git commit: $Revision" }
    $resolvedArchive = [IO.Path]::GetFullPath($SourceArchivePath)
    New-Item -ItemType Directory -Path (Split-Path -Parent $resolvedArchive) -Force | Out-Null
    if (Test-Path -LiteralPath $resolvedArchive) { throw "Source archive output already exists: $resolvedArchive" }
    & $gitPath -C $gitRoot archive --format=tar --output=$resolvedArchive $Revision
    if ($LASTEXITCODE -ne 0) { throw "Unable to generate Git source archive for revision $Revision." }
    $embeddedCommit = Get-GitArchiveCommitId -ArchivePath $resolvedArchive -GitPath $gitPath
    if ($embeddedCommit -ne $Revision) { throw "Source revision mismatch: expected $Revision, archive embeds $embeddedCommit." }
    $archiveHash = Get-DvSha256 -Path $resolvedArchive
    $repositoryTree = Invoke-GitText -WorkingDirectory $gitRoot -GitPath $gitPath -Arguments @('rev-parse',"${Revision}^{tree}")
    if ($BuildProfile -eq 'ChalkDuel') {
        $modelTree = Invoke-GitText -WorkingDirectory $gitRoot -GitPath $gitPath -Arguments @('rev-parse',"${Revision}:domain/ChalkDuel")
        $inputs = Get-DvGitInputManifest -RepositoryRoot $gitRoot -Revision $Revision -InputRoots $chalkInputRoots -GitPath $gitPath
    }
    elseif($BuildProfile-eq'Bootstrap'-and$TargetArchitecture-eq'ARM64'){
        $modelTree=Invoke-GitText -WorkingDirectory $gitRoot -GitPath $gitPath `
            -Arguments @('rev-parse',"${Revision}:domain/ChalkDuel")
        $inputs=@()
    }
    else { $inputs = @() }
    $verifiedSourceRoot = Join-Path $outputDirectory "verified-source-$RunId"
    if (Test-Path -LiteralPath $verifiedSourceRoot) { throw "Verified archive extraction target already exists: $verifiedSourceRoot" }
    New-Item -ItemType Directory -Path $verifiedSourceRoot | Out-Null
    & tar -xf $resolvedArchive -C $verifiedSourceRoot
    if ($LASTEXITCODE -ne 0) { throw 'Unable to extract the verified Git source archive.' }
    $resolvedProject = Join-Path $verifiedSourceRoot 'client'
    if (-not (Test-Path -LiteralPath $resolvedProject -PathType Container)) { throw "Verified source archive does not contain client/: $resolvedArchive" }
    $archiveLockPath = Join-Path $verifiedSourceRoot 'toolchain-lock.json'
    if (-not (Test-Path -LiteralPath $archiveLockPath -PathType Leaf)) { throw 'Verified source archive does not contain toolchain-lock.json.' }
    $archiveLockHash = Get-DvSha256 -Path $archiveLockPath
    if ($archiveLockHash -ne $externalLockHash) { throw "Archive toolchain lock mismatch: archive $archiveLockHash, supplied $externalLockHash." }
    if($BuildProfile-eq'Bootstrap'-and$TargetArchitecture-eq'ARM64'){
        $modelComponent=Copy-DvBootstrapModelComponent -RepositoryRoot $resolvedRepository `
            -DestinationRoot $verifiedSourceRoot -CurrentRevision $Revision `
            -RepositoryTree $repositoryTree -CurrentModelTree $modelTree `
            -TrustedModel $trustedModel
    }
    if ($BuildProfile -eq 'ChalkDuel') {
        Assert-ExactInputs -Root $verifiedSourceRoot -Inputs $inputs -InputRoots $chalkInputRoots
        $sourceEvidencePath = $plannedEvidencePath
        if (Test-Path -LiteralPath $sourceEvidencePath) { throw "Fresh source evidence path required: $sourceEvidencePath" }
        $evidence = [ordered]@{
            schema_version = 2; source_mode = 'git_archive'; revision = $Revision; repository_tree = $repositoryTree; model_tree = $modelTree
            source_archive_path = $resolvedArchive; archive_sha256 = $archiveHash; archive_embedded_commit = $embeddedCommit
            canonical_extraction_root = (Get-DvCanonicalPath -Path $verifiedSourceRoot); archive_lock_sha256 = $archiveLockHash; supplied_lock_sha256 = $externalLockHash
            input_roots = $chalkInputRoots; input_count = $inputs.Count; inputs = $inputs; checked_at_utc = [DateTime]::UtcNow.ToString('O')
        }
        $evidence | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $sourceEvidencePath -Encoding utf8
        $sourceEvidenceSha256 = Get-DvSha256 -Path $sourceEvidencePath
    }
    elseif($BuildProfile-in@('Bootstrap','MeasuredActivityDiagnostics')){
        $sourceEvidencePath=$plannedEvidencePath
        $evidence=[ordered]@{
            schema_version=2;source_mode='git_archive';revision=$Revision
            repository_tree=$repositoryTree;model_tree=$modelTree
            source_archive_path=$resolvedArchive;archive_sha256=$archiveHash
            archive_embedded_commit=$embeddedCommit
            canonical_extraction_root=(Get-DvCanonicalPath -Path $verifiedSourceRoot)
            archive_lock_sha256=$archiveLockHash;supplied_lock_sha256=$externalLockHash
            target_architecture=$TargetArchitecture;artifact_role=$ArtifactRole
            run_id=$RunId;build_id=(Get-DvSourceAttestationBuildId -CurrentRevision $Revision -CurrentRunId $RunId -Profile $BuildProfile)
            model_component=$modelComponent;checked_at_utc=[DateTime]::UtcNow.ToString('O')
        }
        $evidence|ConvertTo-Json -Depth 12|Set-Content -LiteralPath $sourceEvidencePath -Encoding utf8
        $sourceEvidenceSha256=Get-DvSha256 -Path $sourceEvidencePath
    }
    $sourceVerification = [ordered]@{
        schema_version = 2; verified = $true; verification_mode = 'git_archive'; revision = $Revision; project_path = $resolvedProject
        source_archive_path = $resolvedArchive; source_archive_sha256 = $archiveHash; archive_embedded_commit = $embeddedCommit; archive_generated_by_wrapper = $true
        git_tree = $repositoryTree; archive_lock_sha256 = $archiveLockHash; supplied_lock_sha256 = $externalLockHash; archive_lock_matches_supplied = $true; owned_paths_clean = $true
        source_evidence_path = $sourceEvidencePath; source_evidence_sha256 = $sourceEvidenceSha256
        target_architecture=$TargetArchitecture;artifact_role=$ArtifactRole;run_id=$RunId
        build_id=(Get-DvSourceAttestationBuildId -CurrentRevision $Revision -CurrentRunId $RunId -Profile $BuildProfile);model_component=$modelComponent
        checked_at_utc = [DateTime]::UtcNow.ToString('O')
    }
}
else {
    if ([string]::IsNullOrWhiteSpace($ProjectPath)) { throw 'ProjectPath is required when SourceArchivePath is not supplied.' }
    $resolvedProject = (Resolve-Path -LiteralPath $ProjectPath).Path
    $candidateRoot = Split-Path -Parent $resolvedProject
    $gitRoot = Get-DvCanonicalPath -Path (Invoke-GitText -WorkingDirectory $candidateRoot -GitPath $gitPath -Arguments @('rev-parse','--show-toplevel'))
    $projectGitRoot = Get-DvCanonicalPath -Path (Invoke-GitText -WorkingDirectory $resolvedProject -GitPath $gitPath -Arguments @('rev-parse','--show-toplevel'))
    $requestedGitRoot = if ($RepositoryPath) { Get-DvCanonicalPath -Path (Invoke-GitText -WorkingDirectory $RepositoryPath -GitPath $gitPath -Arguments @('rev-parse','--show-toplevel')) } else { $gitRoot }
    if (-not [string]::Equals($projectGitRoot, $gitRoot, [StringComparison]::OrdinalIgnoreCase) -or
        -not [string]::Equals($requestedGitRoot, $gitRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Project alias resolves to a different Git repository.'
    }
    $actualRevision = Invoke-GitText -WorkingDirectory $gitRoot -GitPath $gitPath -Arguments @('rev-parse','HEAD')
    if ($actualRevision -ne $Revision) { throw "Source revision mismatch: expected $Revision, checkout is $actualRevision." }
    $relativeProject = (Invoke-GitText -WorkingDirectory $resolvedProject -GitPath $gitPath -Arguments @('rev-parse','--show-prefix')).TrimEnd('/')
    if ($relativeProject -ne 'client') { throw "Git checkout project must be the tracked client/ directory, actual: $relativeProject" }
    $committedLockBlob = Invoke-GitText -WorkingDirectory $gitRoot -GitPath $gitPath -Arguments @('rev-parse',"${Revision}:toolchain-lock.json")
    $suppliedLockBlob = (& $gitPath hash-object $resolvedLock).Trim()
    if ($LASTEXITCODE -ne 0 -or $suppliedLockBlob -ne $committedLockBlob) { throw 'Supplied toolchain lock does not match the requested committed lock.' }
    $ownedPaths = @('client/Assets','client/Packages','client/ProjectSettings','build-scripts/build-smoke.ps1','build-scripts/chalk-duel/ChalkDuelBuildTools.psm1','toolchain-lock.json')
    if ($BuildProfile -eq 'ChalkDuel') { $ownedPaths += @('domain/ChalkDuel','domain/global.json','domain/NuGet.Config','build-scripts/prepare-chalk-duel-model.ps1','build-scripts/chalk-duel','client/Assets/Dvoroviki/Arenas/ChalkDuel') }
    $dirtyOutput = @(& $gitPath -C $gitRoot status --porcelain --untracked-files=all -- @ownedPaths 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Unable to inspect owned source paths: $($dirtyOutput -join ' ')" }
    if ($dirtyOutput.Count -gt 0) { throw "Owned source paths are not clean for revision $Revision`: $($dirtyOutput -join '; ')" }
    $repositoryTree = Invoke-GitText -WorkingDirectory $gitRoot -GitPath $gitPath -Arguments @('rev-parse',"${Revision}^{tree}")
    if ($BuildProfile -eq 'ChalkDuel') { $modelTree = Invoke-GitText -WorkingDirectory $gitRoot -GitPath $gitPath -Arguments @('rev-parse',"${Revision}:domain/ChalkDuel") }
    $sourceVerification = [ordered]@{
        schema_version = 2; verified = $true; verification_mode = 'git_checkout'; revision = $Revision; project_path = $resolvedProject
        source_archive_path = $null; source_archive_sha256 = $null; archive_embedded_commit = $null; git_tree = $repositoryTree; owned_paths_clean = $true
        source_evidence_path = $null; source_evidence_sha256 = $null
        target_architecture=$TargetArchitecture;artifact_role=$ArtifactRole;run_id=$RunId
        build_id=(Get-DvSourceAttestationBuildId -CurrentRevision $Revision -CurrentRunId $RunId -Profile $BuildProfile);model_component=$null
        checked_at_utc = [DateTime]::UtcNow.ToString('O')
    }
}

if ($BuildProfile -eq 'ChalkDuel') {
    $sourceRoot = if ($sourceVerification.verification_mode -eq 'git_archive') { Split-Path -Parent $resolvedProject } else { $gitRoot }
    $preparerPath = Join-Path $sourceRoot 'build-scripts\prepare-chalk-duel-model.ps1'
    $chalkModelOutputDirectory = Join-Path $sourceRoot 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model'
    if ($sourceVerification.verification_mode -eq 'git_archive') {
        if ($VerifySourceOnly) {
            & $preparerPath -VerifiedArchive -SourceRoot $sourceRoot -Revision $Revision -ModelTree $modelTree -SourceEvidencePath $sourceEvidencePath -SourceEvidenceSha256 $sourceEvidenceSha256 -OutputDirectory $chalkModelOutputDirectory -VerifySourceOnly
        }
        else {
            & $preparerPath -VerifiedArchive -SourceRoot $sourceRoot -Revision $Revision -ModelTree $modelTree -SourceEvidencePath $sourceEvidencePath -SourceEvidenceSha256 $sourceEvidenceSha256 -OutputDirectory $chalkModelOutputDirectory
        }
    }
    elseif ($VerifySourceOnly) {
        & $preparerPath -Checkout -SourceRoot $sourceRoot -Revision $Revision -ModelTree $modelTree -OutputDirectory $chalkModelOutputDirectory -VerifySourceOnly
    }
    else {
        & $preparerPath -Checkout -SourceRoot $sourceRoot -Revision $Revision -ModelTree $modelTree -OutputDirectory $chalkModelOutputDirectory
    }
    if ($LASTEXITCODE -ne 0) { throw 'ChalkDuel model preparer failed.' }
    if (-not $VerifySourceOnly) {
        $modelManifestPath = Join-Path $chalkModelOutputDirectory 'ChalkDuel.model-build.json'
        $modelManifest = Get-Content -LiteralPath $modelManifestPath -Raw | ConvertFrom-Json
        $generatedDllSha256 = Get-DvSha256 -Path (Join-Path $chalkModelOutputDirectory 'ChalkDuel.dll')
        if ($modelManifest.revision -ne $Revision -or $modelManifest.model_tree -ne $modelTree -or $modelManifest.dll_sha256 -ne $generatedDllSha256) {
            throw 'ChalkDuel generated model manifest does not bind the requested revision, tree, and DLL.'
        }
    }
}

New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
$sourceVerification.build_profile = $BuildProfile
$sourceVerification.repository_tree = $repositoryTree
$sourceVerification.model_tree = $modelTree
$sourceVerification.generated_dll_sha256 = $generatedDllSha256
$sourceVerification.rules_version = if ($BuildProfile -eq 'ChalkDuel' -and -not $VerifySourceOnly) { [string]$modelManifest.rules_version } else { $null }
$sourceVerification.bot_policy_version = if ($BuildProfile -eq 'ChalkDuel' -and -not $VerifySourceOnly) { [string]$modelManifest.bot_policy_version } else { $null }
$sourceVerification | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $sourceAttestationPath -Encoding utf8
$sourceAttestationHash = Get-DvSha256 -Path $sourceAttestationPath
if ($VerifySourceOnly) {
    [ordered]@{ state='verified'; build_profile=$BuildProfile; revision=$Revision
        verification_mode=$sourceVerification.verification_mode;project_path=$sourceVerification.project_path
        target_architecture=$TargetArchitecture;artifact_role=$ArtifactRole;run_id=$RunId
        build_id=(Get-DvSourceAttestationBuildId -CurrentRevision $Revision -CurrentRunId $RunId -Profile $BuildProfile)
        source_attestation_path=$sourceAttestationPath;source_attestation_sha256=$sourceAttestationHash
        source_evidence_path=$sourceEvidencePath;source_evidence_sha256=$sourceEvidenceSha256 } | ConvertTo-Json -Depth 6
    return
}

$unityPath = [string]$lock.unity.editor.path
$expectedProductVersion = "$($lock.unity.editor.version)_$($lock.unity.editor.changeset)"
if (-not (Test-Path -LiteralPath $unityPath -PathType Leaf)) { throw "Unity executable is missing: $unityPath" }
$productVersion = (Get-Item -LiteralPath $unityPath).VersionInfo.ProductVersion
if ($productVersion -ne $expectedProductVersion) { throw "Unity version mismatch: expected $expectedProductVersion, actual $productVersion" }
if ([int]$lock.android_build_toolchain.minimum_api -ne 31 -or [int]$lock.android_build_toolchain.compile_api -ne 36 -or [int]$lock.android_build_toolchain.internal_target_api -ne 36) { throw 'Android API values in toolchain-lock.json do not match DV-Q003.' }
$lockHash = Get-DvSha256 -Path $resolvedLock
$buildId = Get-DvBuildId -CurrentRevision $Revision -CurrentRunId $RunId -Profile $BuildProfile
$expectedVersionCode=$(if($TargetArchitecture-eq'ARM64'){
    Get-DvPhysicalVersionCode -CurrentRevision $Revision -Role $ArtifactRole
}else{Get-DvLegacyVersionCode -CurrentRevision $Revision -CurrentRunId $RunId})
$startedAt = [DateTime]::UtcNow.ToString('O')
$dvExecuteMethod = if ($BuildProfile -eq 'ChalkDuel') { 'Dvoroviki.Arenas.ChalkDuel.Editor.ChalkDuelBuild.BuildAndroid' } else { 'Dvoroviki.Editor.SmokeBuild.BuildAndroid' }
$unityArguments = @('-batchmode','-nographics','-quit','-projectPath',$resolvedProject,
    '-executeMethod',$dvExecuteMethod,'-logFile',$logPath,'-dvOutput',$resolvedOutput,
    '-dvRevision',$Revision,'-dvRunId',$RunId,'-dvLockPath',$resolvedLock,
    '-dvLockHash',$lockHash,'-dvBuildInfoPath',$unityInfoPath,
    '-dvSourceAttestationPath',$sourceAttestationPath,
    '-dvSourceAttestationHash',$sourceAttestationHash)
if($BuildProfile-in@('Bootstrap','MeasuredActivityDiagnostics')){
    $unityArguments+=@('-dvBuildProfile',$BuildProfile,'-dvArtifactRole',$ArtifactRole,
        '-dvInjectedFailure',$InjectedFailure)
    if($targetArchitectureWasExplicit){
        $unityArguments+=@('-dvTargetArchitecture',$TargetArchitecture)
    }
}
if ($BuildProfile -eq 'ChalkDuel') {
    $unityArguments += @('-dvBuildProfile','ChalkDuel','-dvModelTree',$modelTree,'-dvGeneratedDllSha',$generatedDllSha256,'-dvRepositoryTree',$repositoryTree,'-dvSourceMode',$sourceVerification.verification_mode)
    if ($sourceVerification.verification_mode -eq 'git_archive') { $unityArguments += @('-dvArchiveSha',$sourceVerification.source_archive_sha256,'-dvSourceEvidenceSha',$sourceEvidenceSha256) }
}
& $unityPath @unityArguments 2>&1 | Out-Null
$unityExitCode = $LASTEXITCODE
$unityInfo=$(if(Test-Path -LiteralPath $unityInfoPath -PathType Leaf){
    Get-Content -LiteralPath $unityInfoPath -Raw|ConvertFrom-Json
}else{$null})
$useModernBootstrapContract=$BuildProfile-in@('Bootstrap','MeasuredActivityDiagnostics')-and
    [bool]$modernArchitectureLock
if(-not$useModernBootstrapContract){
    $legacySummary=[ordered]@{
        schema_version=2;state=if($unityExitCode-eq0){'completed'}else{'failed'}
        build_profile=$BuildProfile;started_at_utc=$startedAt
        finished_at_utc=[DateTime]::UtcNow.ToString('O');project_path=$resolvedProject
        output_path=$resolvedOutput;revision=$Revision;model_tree=$modelTree
        generated_dll_sha256=$generatedDllSha256;run_id=$RunId;build_id=$buildId
        lock_path=$resolvedLock;lock_sha256=$lockHash;unity_path=$unityPath
        unity_product_version=$productVersion;unity_exit_code=$unityExitCode;log_path=$logPath
        parameters_path=$parametersPath;unity_info_path=$unityInfoPath
        legacy_unity_state=Get-DvLegacyUnityInfoState $unityInfo
        source_verification=$sourceVerification;source_attestation_path=$sourceAttestationPath
        source_attestation_sha256=$sourceAttestationHash
        apk_exists=(Test-Path -LiteralPath $resolvedOutput -PathType Leaf)
        apk_size_bytes=$null;apk_sha256=$null
    }
    if($legacySummary.apk_exists){
        $legacySummary.apk_size_bytes=(Get-Item -LiteralPath $resolvedOutput).Length
        $legacySummary.apk_sha256=Get-DvSha256 -Path $resolvedOutput
    }
    $legacySummary|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $parametersPath -Encoding utf8
    $legacySummary|ConvertTo-Json -Depth 10
    if($unityExitCode-ne0){exit $unityExitCode}
    if(-not$legacySummary.apk_exists){
        throw "Unity exited successfully but the APK is missing: $resolvedOutput"
    }
    return
}
$summary = [ordered]@{ schema_version=2;state=if($unityExitCode-eq0){'completed'}else{'failed'}
    distributable=Get-DvOptionalProperty $unityInfo distributable $false
    failure_stage=Get-DvOptionalProperty $unityInfo failure_stage $null
    primary_error=Get-DvOptionalProperty $unityInfo primary_error $null
    restoration_state=Get-DvOptionalProperty $unityInfo restoration_state $null
    partial_apk_exists=Get-DvOptionalProperty $unityInfo partial_apk_exists $false
    partial_apk_sha256=Get-DvOptionalProperty $unityInfo partial_apk_sha256 $null
    requested_injected_failure=Get-DvOptionalProperty $unityInfo requested_injected_failure $null
    injection_reached=Get-DvOptionalProperty $unityInfo injection_reached $false
    reached_stage=Get-DvOptionalProperty $unityInfo reached_stage $null
    observed_target_architectures=Get-DvOptionalProperty $unityInfo observed_target_architectures $null
    build_profile=$BuildProfile;target_architecture=$TargetArchitecture;artifact_role=$ArtifactRole
    injected_failure=$InjectedFailure;expected_version_code=$expectedVersionCode
    started_at_utc=$startedAt;finished_at_utc=[DateTime]::UtcNow.ToString('O')
    project_path=$resolvedProject;output_path=$resolvedOutput;revision=$Revision
    model_tree=$modelTree;generated_dll_sha256=$generatedDllSha256;run_id=$RunId;build_id=$buildId
    lock_path=$resolvedLock;lock_sha256=$lockHash;unity_path=$unityPath
    unity_product_version=$productVersion;unity_exit_code=$unityExitCode;log_path=$logPath
    parameters_path=$parametersPath;unity_info_path=$unityInfoPath
    source_verification=$sourceVerification;source_attestation_path=$sourceAttestationPath
    source_attestation_sha256=$sourceAttestationHash
    apk_exists=(Test-Path -LiteralPath $resolvedOutput -PathType Leaf)
    apk_size_bytes=$null;apk_sha256=$null }
if ($summary.apk_exists) {
    $summary.apk_size_bytes=(Get-Item -LiteralPath $resolvedOutput).Length
    $summary.apk_sha256=Get-DvSha256 -Path $resolvedOutput
}
$contractErrors=[Collections.Generic.List[string]]::new()
foreach($errorMessage in @(Get-DvUnityContractErrors -UnityInfo $unityInfo `
    -UnityExitCode $unityExitCode -ExpectedBuildId $buildId -ExpectedRevision $Revision `
    -ExpectedRunId $RunId -ExpectedProfile $BuildProfile `
    -ExpectedArchitecture $TargetArchitecture -ExpectedRole $ArtifactRole `
    -ExpectedFailure $InjectedFailure -ExpectedVersionCode $expectedVersionCode `
    -ApkExists ([bool]$summary.apk_exists) -ApkSha256 ([string]$summary.apk_sha256))){
    $contractErrors.Add([string]$errorMessage)
}
if($unityExitCode-eq0-and$summary.apk_exists-and$contractErrors.Count-eq0){
    try{
        $summary['aapt2']=Get-DvAapt2Evidence -AndroidLock $lock.android_build_toolchain `
            -ApkPath $resolvedOutput `
            -BadgingPath ([IO.Path]::ChangeExtension($resolvedOutput,'.aapt2.badging.txt')) `
            -PermissionsPath ([IO.Path]::ChangeExtension($resolvedOutput,'.aapt2.permissions.txt')) `
            -ExpectedBuildId $buildId -ExpectedVersionCode $expectedVersionCode `
            -Architecture $TargetArchitecture `
            -ExpectedPackage $(if($BuildProfile-eq'MeasuredActivityDiagnostics'){
                'com.dvoroviki.measurelab'
            }else{'com.dvoroviki.prototype'})
    }catch{
        $contractErrors.Add("Final aapt2 guard failed: $($_.Exception.Message)")
    }
}
$finalized=Set-DvBootstrapFinalMetadata -UnityInfo $unityInfo -Summary $summary `
    -UnityExitCode $unityExitCode -ContractErrors @($contractErrors)
$unityInfo=$finalized.unity_info
if($null-ne$unityInfo){
    $unityInfo|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $unityInfoPath -Encoding utf8
}
$summary['contract_errors']=@($contractErrors)
$summary | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $parametersPath -Encoding utf8
$summary | ConvertTo-Json -Depth 10
if($contractErrors.Count-ne0){throw "Bootstrap identity/evidence contract failed: $($contractErrors-join'; ')"}
if ($unityExitCode -ne 0) { exit $unityExitCode }
if (-not $summary.apk_exists) { throw "Unity exited successfully but the APK is missing: $resolvedOutput" }
