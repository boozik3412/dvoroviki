[CmdletBinding()]
param(
    [ValidateSet('SourceOnly','Emulator')][string]$Mode='SourceOnly',
    [Parameter(Mandatory=$true)][string]$RepositoryPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [Parameter(Mandatory=$true)][string]$LockPath,
    [string]$ApkPath,
    [ValidatePattern('^emulator-[0-9]+$')][string]$Serial
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if($Mode -eq 'Emulator' -and ([string]::IsNullOrWhiteSpace($ApkPath) -or [IO.Path]::GetExtension($ApkPath) -ne '.apk' -or -not(Test-Path -LiteralPath $ApkPath -PathType Leaf))){throw 'Emulator APK must be an existing .apk.'}
if($Mode -eq 'SourceOnly' -and ($ApkPath -or $Serial)){throw 'SourceOnly does not accept APK or device arguments.'}
$root=[IO.Path]::GetFullPath((Resolve-Path -LiteralPath $RepositoryPath).Path).TrimEnd([IO.Path]::DirectorySeparatorChar)
if([IO.Path]::GetFileName($LockPath) -ne 'toolchain-lock.json'){throw 'The supplied immutable lock must be named toolchain-lock.json.'}
$lock=(Resolve-Path -LiteralPath $LockPath).Path
if((Get-Item -LiteralPath $lock).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Supplied immutable lock cannot be a reparse point.'}
$git=(Get-Command git -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$actualRoot=(& $git -C $root rev-parse --show-toplevel).Trim()
if($LASTEXITCODE -ne 0 -or [IO.Path]::GetFullPath($actualRoot) -ne $root -or [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)) -ne $root){throw 'Smoke entrypoint and RepositoryPath must share the canonical Git source root.'}
$revision=(& $git -C $root rev-parse HEAD).Trim()
if($LASTEXITCODE -ne 0){throw 'Unable to resolve the source revision.'}
$committedLock=@(& $git -C $root show "${revision}:toolchain-lock.json" 2>&1)
if($LASTEXITCODE -ne 0){throw 'Committed immutable lock is unavailable.'}
$configuration=($committedLock -join "`n") | ConvertFrom-Json
if([IO.Path]::GetFullPath($git) -ne [IO.Path]::GetFullPath([string]$configuration.support_tools.git.path) -or ((& $git --version) -join '').Trim() -ne "git version $($configuration.support_tools.git.version)"){throw 'Smoke bootstrap Git is not pinned by the committed lock.'}
$expectedBlob=(& $git -C $root rev-parse "${revision}:toolchain-lock.json").Trim()
if($LASTEXITCODE -ne 0){throw 'Committed lock blob is unavailable.'}
$actualBlob=(& $git hash-object --no-filters $lock).Trim()
if($LASTEXITCODE -ne 0 -or $actualBlob -ne $expectedBlob){throw 'Supplied immutable toolchain lock does not match source HEAD.'}
$dirty=@(& $git -C $root status --porcelain --untracked-files=all -- build-scripts/smoke-chalk-duel.ps1 build-scripts/chalk-duel toolchain-lock.json 2>&1)
if($LASTEXITCODE -ne 0 -or $dirty.Count -ne 0){throw 'Versioned smoke entrypoint/helpers/lock must be clean before execution.'}
$output=[IO.Path]::GetFullPath($OutputDirectory)
$allowed=[IO.Path]::GetFullPath((Join-Path $root 'builds/DV-T011'))+[IO.Path]::DirectorySeparatorChar
if(-not $output.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $output)){throw 'Smoke evidence must be a new directory under repository builds/DV-T011.'}
$ancestor=Split-Path -Parent $output
while($ancestor -and $ancestor.Length -ge $root.Length){
    if((Test-Path -LiteralPath $ancestor) -and ((Get-Item -LiteralPath $ancestor).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Smoke evidence ancestors cannot be reparse points.'}
    $ancestor=Split-Path -Parent $ancestor
}
if($Mode -eq 'Emulator'){
    Import-Module (Join-Path $PSScriptRoot 'chalk-duel/ChalkDuelSmokeTools.psm1') -Force
    Invoke-DvChalkEmulatorSmoke -Repository $root -Apk (Resolve-Path -LiteralPath $ApkPath).Path -Evidence $output -Revision $revision -LockHash (Get-FileHash -LiteralPath $lock -Algorithm SHA256).Hash.ToLowerInvariant() -Lock $configuration -Serial $Serial | ConvertTo-Json -Depth 5
    return
}
$build = Join-Path $root 'build-scripts\build-smoke.ps1'
$checkoutOutput = Join-Path $output 'checkout.apk'
$archiveOutput = Join-Path $output 'archive.apk'
$archive = Join-Path $output 'source.tar'
New-Item -ItemType Directory -Path $output | Out-Null

& $build -BuildProfile ChalkDuel -ProjectPath (Join-Path $root 'client') -OutputPath $checkoutOutput -Revision $revision -RunId 'source-only-checkout' -LockPath $lock -VerifySourceOnly
if ($LASTEXITCODE -ne 0) { throw 'ChalkDuel checkout source-only verification failed.' }
& $build -BuildProfile ChalkDuel -SourceArchivePath $archive -RepositoryPath $root -OutputPath $archiveOutput -Revision $revision -RunId 'source-only-archive' -LockPath $lock -VerifySourceOnly
if ($LASTEXITCODE -ne 0) { throw 'ChalkDuel archive source-only verification failed.' }

[ordered]@{ state='verified'; mode='SourceOnly'; runner_version='chalk-smoke-1'; revision=$revision; checkout_output=$checkoutOutput; archive_output=$archiveOutput; archive_path=$archive } | ConvertTo-Json -Depth 4
