[CmdletBinding(DefaultParameterSetName='Checkout')]
param(
    [Parameter(Mandatory=$true,ParameterSetName='Checkout')][switch]$Checkout,
    [Parameter(Mandatory=$true,ParameterSetName='VerifiedArchive')][switch]$VerifiedArchive,
    [Parameter(Mandatory=$true)][string]$SourceRoot,
    [Parameter(Mandatory=$true)][ValidatePattern('^[0-9a-f]{40}$')][string]$Revision,
    [Parameter(Mandatory=$true)][ValidatePattern('^[0-9a-f]{40}$')][string]$ModelTree,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [Parameter(Mandatory=$true,ParameterSetName='VerifiedArchive')][string]$SourceEvidencePath,
    [Parameter(Mandatory=$true,ParameterSetName='VerifiedArchive')][ValidatePattern('^[0-9a-f]{64}$')][string]$SourceEvidenceSha256,
    [switch]$VerifySourceOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $PSCommandPath
$modulePath = Join-Path $SourceRoot 'build-scripts\chalk-duel\ChalkDuelBuildTools.psm1'
# Only built-in operations may run until the imported executable is attested.
if ($VerifiedArchive) {
    if (-not (Test-Path -LiteralPath $SourceEvidencePath -PathType Leaf)) { throw "Source evidence is missing: $SourceEvidencePath" }
    if ((Get-FileHash -LiteralPath $SourceEvidencePath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $SourceEvidenceSha256) { throw 'Source evidence SHA-256 mismatch.' }
    $bootstrapEvidence = Get-Content -LiteralPath $SourceEvidencePath -Raw | ConvertFrom-Json
    if (-not [string]::Equals([IO.Path]::GetFullPath($SourceRoot).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar), [IO.Path]::GetFullPath([string]$bootstrapEvidence.canonical_extraction_root).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar), [StringComparison]::OrdinalIgnoreCase)) { throw 'Source evidence root does not match SourceRoot.' }
    $helperInput = @($bootstrapEvidence.inputs | Where-Object { $_.path -eq 'build-scripts/chalk-duel/ChalkDuelBuildTools.psm1' })
    if ($helperInput.Count -ne 1 -or -not (Test-Path -LiteralPath $modulePath -PathType Leaf) -or
        (Get-FileHash -LiteralPath $modulePath -Algorithm SHA256).Hash.ToLowerInvariant() -ne [string]$helperInput[0].sha256) { throw 'Extracted input SHA mismatch: executable helper before module import.' }
}
else {
    $bootstrapGit = (Get-Command git -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    $bootstrapRoot = (& $bootstrapGit -C $SourceRoot rev-parse --show-toplevel).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'SourceRoot is not a git repository.' }
    if (-not [string]::Equals([IO.Path]::GetFullPath($bootstrapRoot), [IO.Path]::GetFullPath($SourceRoot), [StringComparison]::OrdinalIgnoreCase)) { throw 'SourceRoot must be the Git repository root.' }
    $bootstrapDirty = @(& $bootstrapGit -C $SourceRoot status --porcelain --untracked-files=all -- build-scripts/prepare-chalk-duel-model.ps1 build-scripts/chalk-duel/ChalkDuelBuildTools.psm1 toolchain-lock.json 2>&1)
    if ($LASTEXITCODE -ne 0 -or $bootstrapDirty.Count -ne 0) { throw 'Executable preparer/helper source must be clean before module import.' }
    $bootstrapLock = Get-Content -LiteralPath (Join-Path $SourceRoot 'toolchain-lock.json') -Raw | ConvertFrom-Json
    if (-not [string]::Equals([IO.Path]::GetFullPath($bootstrapGit), [IO.Path]::GetFullPath([string]$bootstrapLock.support_tools.git.path), [StringComparison]::OrdinalIgnoreCase) -or
        ((& $bootstrapGit --version) -join '').Trim() -ne "git version $($bootstrapLock.support_tools.git.version)") { throw 'Bootstrap Git does not match the committed pinned executable/version.' }
}
Import-Module -Name $modulePath -Force

$inputRoots = @(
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

function Assert-DvExpectedOutput {
    param([string]$Root, [string]$Output)
    $expected = Get-DvCanonicalPath -Path (Join-Path $Root 'client\Assets\Dvoroviki\Arenas\ChalkDuel\Model')
    $actual = Get-DvCanonicalPath -Path $Output
    if (-not [string]::Equals($actual, $expected, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Output directory must be the owned ChalkDuel Model directory: $expected"
    }
    return $actual
}

function Assert-DvManifestMatchesRoot {
    param(
        [string]$Root,
        [object[]]$Inputs,
        [string[]]$Roots
    )
    if ($Inputs.Count -eq 0) { throw 'Source evidence input manifest is empty.' }
    $expected = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($input in $Inputs) {
        $relative = Assert-DvRelativePath -Path ([string]$input.path)
        if ($expected.ContainsKey($relative)) { throw "Source evidence duplicates input: $relative" }
        if ([string]$input.git_blob -notmatch '^[0-9a-f]{40}$' -or [string]$input.sha256 -notmatch '^[0-9a-f]{64}$') {
            throw "Source evidence input is malformed: $relative"
        }
        $expected.Add($relative, $input)
    }
    $actualFiles = Get-DvFilesUnderRoots -SourceRoot $Root -InputRoots $Roots
    if ($actualFiles.Count -ne $expected.Count) { throw 'Extracted input set does not match source evidence.' }
    foreach ($relative in $actualFiles) {
        if (-not $expected.ContainsKey($relative)) { throw "Extracted source contains an extra input: $relative" }
        $path = Join-Path $Root ($relative -replace '/', [IO.Path]::DirectorySeparatorChar)
        if ((Get-DvSha256 -Path $path) -ne [string]$expected[$relative].sha256) {
            throw "Extracted input SHA mismatch: $relative"
        }
    }
}

$resolvedRoot = Get-DvCanonicalPath -Path (Resolve-Path -LiteralPath $SourceRoot).Path
$resolvedOutput = Assert-DvExpectedOutput -Root $resolvedRoot -Output $OutputDirectory
$repositoryTree = $null
$inputs = @()
$sourceMode = $null
$evidence = $null
$checkoutGitPath = $null

if ($Checkout) {
    $gitPath = Get-DvPinnedGit -LockPath (Join-Path $resolvedRoot 'toolchain-lock.json')
    $checkoutGitPath = $gitPath
    $gitRoot = Get-DvCanonicalPath -Path (Invoke-DvGitText -WorkingDirectory $resolvedRoot -GitPath $gitPath -Arguments @('rev-parse','--show-toplevel'))
    if (-not [string]::Equals($gitRoot, $resolvedRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "SourceRoot must be the Git repository root: $gitRoot"
    }
    $actualRevision = Invoke-DvGitText -WorkingDirectory $resolvedRoot -GitPath $gitPath -Arguments @('rev-parse','HEAD')
    if ($actualRevision -ne $Revision) { throw "Source revision mismatch: HEAD=$actualRevision requested=$Revision" }
    $actualModelTree = Invoke-DvGitText -WorkingDirectory $resolvedRoot -GitPath $gitPath -Arguments @('rev-parse',"${Revision}:domain/ChalkDuel")
    if ($actualModelTree -ne $ModelTree) { throw "Source model tree mismatch: actual=$actualModelTree requested=$ModelTree" }
    $dirty = @(& $gitPath -C $resolvedRoot status --porcelain --untracked-files=all -- @($inputRoots) 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Unable to inspect source cleanliness: $($dirty -join ' ')" }
    if ($dirty.Count -gt 0) { throw "Source candidate must be clean before materialization: $($dirty -join '; ')" }
    $repositoryTree = Invoke-DvGitText -WorkingDirectory $resolvedRoot -GitPath $gitPath -Arguments @('rev-parse',"${Revision}^{tree}")
    $inputs = Get-DvGitInputManifest -RepositoryRoot $resolvedRoot -Revision $Revision -InputRoots $inputRoots -GitPath $gitPath
    $sourceMode = 'git_checkout'
}
else {
    if (-not (Test-Path -LiteralPath $SourceEvidencePath -PathType Leaf)) {
        throw "Source evidence is missing: $SourceEvidencePath"
    }
    if ((Get-DvSha256 -Path $SourceEvidencePath) -ne $SourceEvidenceSha256) {
        throw 'Source evidence SHA-256 mismatch.'
    }
    $evidence = Get-Content -LiteralPath $SourceEvidencePath -Raw | ConvertFrom-Json
    if ($null -eq $evidence -or $evidence.schema_version -ne 2 -or $evidence.source_mode -ne 'git_archive') {
        throw 'Source evidence schema or mode is invalid.'
    }
    if ($evidence.revision -ne $Revision -or $evidence.repository_tree -notmatch '^[0-9a-f]{40}$' -or
        $evidence.model_tree -ne $ModelTree -or $evidence.archive_embedded_commit -ne $Revision -or
        $evidence.archive_sha256 -notmatch '^[0-9a-f]{64}$' -or
        $evidence.archive_lock_sha256 -notmatch '^[0-9a-f]{64}$' -or
        $evidence.supplied_lock_sha256 -notmatch '^[0-9a-f]{64}$') {
        throw 'Source evidence revision, tree, archive, or lock binding is invalid.'
    }
    $evidenceRoot = Get-DvCanonicalPath -Path ([string]$evidence.canonical_extraction_root)
    if (-not [string]::Equals($evidenceRoot, $resolvedRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Source evidence root does not match SourceRoot.'
    }
    $archiveLock = Join-Path $resolvedRoot 'toolchain-lock.json'
    if (-not (Test-Path -LiteralPath $archiveLock -PathType Leaf) -or
        (Get-DvSha256 -Path $archiveLock) -ne [string]$evidence.archive_lock_sha256 -or
        [string]$evidence.archive_lock_sha256 -ne [string]$evidence.supplied_lock_sha256) {
        throw 'Verified archive lock does not match source evidence.'
    }
    $roots = @($evidence.input_roots | ForEach-Object { [string]$_ })
    if ((($roots | Sort-Object) -join '|') -ne (($inputRoots | Sort-Object) -join '|')) {
        throw 'Source evidence input roots do not match the canonical build contract.'
    }
    $inputs = @($evidence.inputs)
    if ([int]$evidence.input_count -ne $inputs.Count) { throw 'Source evidence input count is invalid.' }
    Assert-DvManifestMatchesRoot -Root $resolvedRoot -Inputs $inputs -Roots $inputRoots
    $repositoryTree = [string]$evidence.repository_tree
    $sourceMode = 'git_archive'
}

$verification = [ordered]@{
    schema_version = 2
    state = 'verified'
    source_mode = $sourceMode
    revision = $Revision
    repository_tree = $repositoryTree
    model_tree = $ModelTree
    source_root = $resolvedRoot
    output_directory = $resolvedOutput
    input_roots = $inputRoots
    input_count = $inputs.Count
    inputs = $inputs
    source_evidence_path = if ($VerifiedArchive) { (Get-DvCanonicalPath -Path $SourceEvidencePath) } else { $null }
    source_evidence_sha256 = if ($VerifiedArchive) { $SourceEvidenceSha256 } else { $null }
    checked_at_utc = [DateTime]::UtcNow.ToString('O')
}
if ($VerifySourceOnly) {
    $verification | ConvertTo-Json -Depth 10
    return
}

$buildRoot = Join-Path $resolvedRoot ("builds\DV-T011-CORE\model-build\{0}-{1}-{2}" -f $Revision.Substring(0,8), $PID, [DateTime]::UtcNow.Ticks)
$buildSourceRoot = Join-Path $buildRoot 'source'
foreach ($input in $inputs) {
    if ([string]$input.path -notlike 'domain/ChalkDuel/*' -and
        [string]$input.path -ne 'domain/global.json' -and [string]$input.path -ne 'domain/NuGet.Config') { continue }
    $target = Join-Path $buildSourceRoot (([string]$input.path) -replace '/', [IO.Path]::DirectorySeparatorChar)
    if ($Checkout) {
        Copy-DvGitBlobToFile -RepositoryRoot $resolvedRoot -Revision $Revision -RelativePath ([string]$input.path) -GitPath $checkoutGitPath -DestinationPath $target
    }
    else {
        $source = Join-Path $resolvedRoot (([string]$input.path) -replace '/', [IO.Path]::DirectorySeparatorChar)
        New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
        Copy-Item -LiteralPath $source -Destination $target
    }
    if ((Get-DvSha256 -Path $target) -ne [string]$input.sha256) { throw "Copied build input SHA mismatch: $($input.path)" }
}
$domainRoot = Join-Path $buildSourceRoot 'domain'
$projectPath = Join-Path $domainRoot 'ChalkDuel\ChalkDuel.csproj'
$nugetPath = Join-Path $domainRoot 'NuGet.Config'
Push-Location $domainRoot
try {
    $sdk = (& dotnet --version).Trim()
    if ($LASTEXITCODE -ne 0 -or $sdk -ne '10.0.401') { throw "dotnet SDK mismatch: $sdk" }
    & dotnet restore $projectPath --configfile $nugetPath
    if ($LASTEXITCODE -ne 0) { throw 'ChalkDuel restore failed.' }
    & dotnet build $projectPath -c Release --no-restore "/p:SourceRevisionId=$Revision" '/p:ContinuousIntegrationBuild=true' "/p:PathMap=$buildSourceRoot=/_/"
    if ($LASTEXITCODE -ne 0) { throw 'ChalkDuel build failed.' }
}
finally { Pop-Location }

$dll = Join-Path $domainRoot 'ChalkDuel\bin\Release\netstandard2.1\ChalkDuel.dll'
$pdb = Join-Path $domainRoot 'ChalkDuel\bin\Release\netstandard2.1\ChalkDuel.pdb'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf) -or -not (Test-Path -LiteralPath $pdb -PathType Leaf)) { throw 'Built canonical DLL or PDB is missing.' }
$assembly = [Reflection.Assembly]::LoadFile($dll)
$gameType = $assembly.GetType('Dvoroviki.ChalkDuel.Game', $true)
$botType = $assembly.GetType('Dvoroviki.ChalkDuel.TeachingBot', $true)
$rulesVersion = [string]$gameType.GetField('RulesVersion').GetRawConstantValue()
$botVersion = [string]$botType.GetField('PolicyVersion').GetRawConstantValue()
if ($rulesVersion -ne 'chalk-duel-0.1.0' -or $botVersion -ne 'teaching-bot-0.1.0') { throw 'Canonical rules or bot version mismatch.' }
$references = @($assembly.GetReferencedAssemblies() | ForEach-Object { $_.Name } | Sort-Object)
if ($references -match '^UnityEngine') { throw 'Canonical model must not reference UnityEngine.' }
$productVersion = (Get-Item -LiteralPath $dll).VersionInfo.ProductVersion
if ($productVersion -ne "1.0.0+$Revision") { throw "Assembly ProductVersion mismatch: $productVersion" }

New-Item -ItemType Directory -Path $resolvedOutput -Force | Out-Null
$targetDll = Join-Path $resolvedOutput 'ChalkDuel.dll'
$targetPdb = Join-Path $resolvedOutput 'ChalkDuel.pdb'
$targetMeta = Join-Path $resolvedOutput 'ChalkDuel.dll.meta'
$targetManifest = Join-Path $resolvedOutput 'ChalkDuel.model-build.json'
Copy-Item -LiteralPath $dll -Destination $targetDll -Force
Copy-Item -LiteralPath $pdb -Destination $targetPdb -Force
Set-Content -LiteralPath $targetMeta -Encoding utf8 -Value @'
fileFormatVersion: 2
guid: 8c2f9db4898a4a6c9fd34c56e923711b
PluginImporter:
  externalObjects: {}
  serializedVersion: 2
  iconMap: {}
  executionOrder: {}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 1
  validateReferences: 1
  platformData:
  - first:
      Any:
    second:
      enabled: 1
      settings: {}
  - first:
      Editor: Editor
    second:
      enabled: 1
      settings:
        DefaultValueInitialized: true
  userData:
  assetBundleName:
  assetBundleVariant:
'@

$artifact = [ordered]@{
    schema_version = 2
    state = 'materialized'
    archive_sha256 = if ($VerifiedArchive) { [string]$evidence.archive_sha256 } else { $null }
    source_mode = $sourceMode
    revision = $Revision
    repository_tree = $repositoryTree
    model_tree = $ModelTree
    input_roots = $inputRoots
    input_count = $inputs.Count
    inputs = $inputs
    source_evidence_sha256 = if ($VerifiedArchive) { $SourceEvidenceSha256 } else { $null }
    sdk = $sdk
    rules_version = $rulesVersion
    bot_policy_version = $botVersion
    dll_path = $targetDll
    dll_size_bytes = (Get-Item -LiteralPath $targetDll).Length
    dll_sha256 = Get-DvSha256 -Path $targetDll
    pdb_path = $targetPdb
    pdb_sha256 = Get-DvSha256 -Path $targetPdb
    product_version = $productVersion
    assembly_references = $references
    generated_meta_guid = '8c2f9db4898a4a6c9fd34c56e923711b'
    build_root = $buildRoot
    generated_at_utc = [DateTime]::UtcNow.ToString('O')
}
$artifact | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $targetManifest -Encoding utf8
$artifact | ConvertTo-Json -Depth 10
