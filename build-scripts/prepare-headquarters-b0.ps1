[CmdletBinding(DefaultParameterSetName = 'Materialize')]
param(
    [Parameter(ParameterSetName = 'Materialize')]
    [Parameter(ParameterSetName = 'Bootstrap')]
    [Parameter(ParameterSetName = 'Verify')]
    [Parameter(ParameterSetName = 'Adversarial')]
    [string]$SourceRoot = (Split-Path -Parent (Split-Path -Parent $PSCommandPath)),

    [Parameter(ParameterSetName = 'Materialize')]
    [Parameter(ParameterSetName = 'Bootstrap')]
    [Parameter(ParameterSetName = 'Verify')]
    [Parameter(ParameterSetName = 'Adversarial')]
    [string]$OutputDirectory,

    [Parameter(ParameterSetName = 'Materialize')]
    [Parameter(ParameterSetName = 'Bootstrap')]
    [string]$LogDirectory,

    [Parameter(Mandatory = $true, ParameterSetName = 'Bootstrap')]
    [switch]$BootstrapManifest,

    [Parameter(Mandatory = $true, ParameterSetName = 'Verify')]
    [switch]$VerifyArtifactsOnly,

    [Parameter(Mandatory = $true, ParameterSetName = 'Adversarial')]
    [ValidateSet('SwappedProgression', 'SelfConsistentForeignManifest', 'TamperedPdb', 'DuplicateGuid', 'MissingProgressionReference')]
    [string]$AdversarialProbe
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:dvRunClock = [Diagnostics.Stopwatch]::StartNew()
$script:dvRunCapped = $false
$script:dvActiveProcessOwner = $null
$script:dvProcessObservations = [Collections.Generic.List[object]]::new()

$acceptedSourceRevision = '1f5b063709cf14a58f0bab9194985fa1d19d611a'
$acceptedRepositoryTree = 'c9ae379cda20de74264e63fd0e09af64dce7a634'
$candidateBaseRevision = 'c08c856ee5e49f8f9d6a4f96ae25b9ce82abbedb'
$toolchainLockBlob = 'e4d2587639f51112d566d2511d1de48e61118565'
$toolchainLockSha256 = 'f35982433eab4a7148737cc7c108a99b5e4f56436f8482d22aeafcd48de12b4d'
$toolchainLockSize = 9977
$headquartersTree = '1ac83257a3b44066aaf59faaaeab6e1b5c2037b7'
$progressionTree = '5432d0abe8041c7f31efc521813dae1e3717ce90'
$b0SourceRevision = '56b64b087e66dcb5c0c649298fe66a814dd0d2b1'
$b0SourceTree = 'b2c9e7d99fc902ba2026027bec86f571b231a50d'
$requiredSdk = '10.0.401'
$restoreContract = 'dotnet restore domain/Headquarters/Headquarters.csproj --configfile domain/NuGet.Config --packages <owned-empty-cache> -noAutoResponse -p:UseSharedCompilation=false -m:1 -nr:false /p:ImportDirectoryBuildProps=false /p:ImportDirectoryBuildTargets=false /p:CustomBeforeMicrosoftCommonProps= /p:CustomAfterMicrosoftCommonProps= /p:CustomBeforeMicrosoftCommonTargets= /p:CustomAfterMicrosoftCommonTargets= /p:RestoreNoCache=true /p:RestoreSources='
$buildContract = 'dotnet build domain/Headquarters/Headquarters.csproj -c Release --no-restore -noAutoResponse -p:UseSharedCompilation=false -m:1 -nr:false /p:ImportDirectoryBuildProps=false /p:ImportDirectoryBuildTargets=false /p:CustomBeforeMicrosoftCommonProps= /p:CustomAfterMicrosoftCommonProps= /p:CustomBeforeMicrosoftCommonTargets= /p:CustomAfterMicrosoftCommonTargets= /p:SourceRevisionId=<accepted> /p:ContinuousIntegrationBuild=true /p:Deterministic=true /p:DeterministicSourcePaths=true /p:EnableSourceControlManagerQueries=false /p:EmbedUntrackedSources=false /p:EmbedAllSources=false /p:DebugType=portable /p:DebugSymbols=true /p:PathMap=<clean-source>=/_/'
$isolatedEnvironmentKeys = @(
    'SystemRoot', 'WINDIR', 'ComSpec', 'PATH', 'PATHEXT', 'TEMP', 'TMP',
    'DOTNET_CLI_HOME', 'DOTNET_CLI_TELEMETRY_OPTOUT', 'DOTNET_NOLOGO',
    'DOTNET_GENERATE_ASPNET_CERTIFICATE', 'DOTNET_ADD_GLOBAL_TOOLS_TO_PATH',
    'DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE', 'DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER',
    'MSBUILDDISABLENODEREUSE', 'NUGET_PACKAGES', 'ProgramFiles(x86)', 'ProgramFiles',
    'APPDATA', 'LOCALAPPDATA'
)
$expectedArtifacts = [ordered]@{
    'Headquarters.dll' = @{ sha256 = '1c5ee0dad38a850134f799ddf29ec0a370158379b79d9a88d9fd444a04029066'; size_bytes = 32256 }
    'Headquarters.pdb' = @{ sha256 = '56bc77ca13e4a092181733b963bf62693292520e49f081196a8c770830de9fce'; size_bytes = 17212 }
    'Progression.dll' = @{ sha256 = '185e81cf5c6fdab699e19e58f593a16df006fc55dcbf96532977e443b0eeae7c'; size_bytes = 16896 }
    'Progression.pdb' = @{ sha256 = 'e2b7d57449d6f662709fd722356c5d362c872a9b63a85416f6efceeb6e920bba'; size_bytes = 12344 }
}
$artifactNames = @($expectedArtifacts.Keys)
$domainInputPaths = @(
    'domain/Headquarters/Contracts.cs',
    'domain/Headquarters/Headquarters.csproj',
    'domain/Headquarters/HeadquartersHost.cs',
    'domain/Headquarters/HeadquartersRules.cs',
    'domain/Headquarters/HeadquartersStateMachine.cs',
    'domain/Headquarters/IHeadquartersStore.cs',
    'domain/Headquarters/README.md',
    'domain/NuGet.Config',
    'domain/Progression/BalanceRules.cs',
    'domain/Progression/ContentRewards.cs',
    'domain/Progression/Contracts.cs',
    'domain/Progression/HeroProgression.cs',
    'domain/Progression/Progression.csproj',
    'domain/Progression/README.md',
    'domain/Progression/SquadXp.cs',
    'domain/Progression/StepRewards.cs',
    'domain/Progression/WalletTrust.cs',
    'domain/global.json'
)
$b0ClientBlobs = [ordered]@{
    'client/Assets/Dvoroviki/Headquarters.meta' = '538695c46fc66d28d242dc3a2e6a99f5cd6e0f37'
    'client/Assets/Dvoroviki/Headquarters/Persistence.meta' = 'fc86ef26603f34923b6d98d72f72969ae8ed2187'
    'client/Assets/Dvoroviki/Headquarters/Persistence/HeadquartersLocalCodec.cs' = 'abcb43b06788185beb5a43849d040bde8ae967b6'
    'client/Assets/Dvoroviki/Headquarters/Persistence/HeadquartersLocalCodec.cs.meta' = 'd36709c33c7d35c02f3381e12c864b04c9dd5a44'
    'client/Assets/Dvoroviki/Headquarters/Persistence/HeadquartersLocalStore.cs' = 'fda516e97be63e5a6f1b023a7abb5ba28aabf6a9'
    'client/Assets/Dvoroviki/Headquarters/Persistence/HeadquartersLocalStore.cs.meta' = '2a0b9b3ba9719fe292d66d0a4c684a27ce8d20f4'
    'client/Assets/Dvoroviki/Headquarters/Runtime.meta' = '52fa42b3487e9065144de3d6e156d6cb58fc121e'
    'client/Assets/Dvoroviki/Headquarters/Runtime/IUtcClock.cs' = 'd6e2dc47776cbab88a8f38ef43f7c895a58764f8'
    'client/Assets/Dvoroviki/Headquarters/Runtime/IUtcClock.cs.meta' = 'c24365ee658cc16725b1d573254380c120ee2d75'
    'client/Assets/Dvoroviki/Headquarters/Runtime/SyntheticProfileProvider.cs' = 'e148a795795f41c4cd798c7d870204a68860931e'
    'client/Assets/Dvoroviki/Headquarters/Runtime/SyntheticProfileProvider.cs.meta' = '8c028779f8f2b3d4e79db2e1c552e4ce91cd0a6e'
}
$expectedGuids = [ordered]@{
    'Dvoroviki.Headquarters.Client.asmdef.meta' = '6929da3bd55443009e24d914d4a0afa7'
    'Model.meta' = '4a2f59ac103b4d0c8485518bcfb8ddc4'
    'Model/Headquarters.model-build.json.meta' = '4d789cb0f6c44520baadf14ceb9e169b'
    'Model/Headquarters.dll.meta' = 'df123a3ae818447194524cd6546bf152'
    'Model/Headquarters.pdb.meta' = '7af64ba386a446cb9b92e6d414981e98'
    'Model/Progression.dll.meta' = '15ad5dabcaea4817a0c6ed373a759dd6'
    'Model/Progression.pdb.meta' = '122589f5ca88468b930ff0b8f904fb8d'
    'Tests.meta' = '0d231c31ddc845ac9f03fd21fec0920c'
    'Tests/Editor.meta' = 'c0711ab5ba3044959c1b6922ee0297da'
    'Tests/Editor/HeadquartersBridgeContractTests.cs.meta' = 'd872205f5d34400c9b8c8ef76ae460b2'
    'Tests/Editor/Dvoroviki.Headquarters.Bridge.EditorTests.asmdef.meta' = '4a967b73a16441afa34e700146eaca40'
    'Tests/PlayMode.meta' = '39415462b6944abaae500b559388e8ae'
    'Tests/PlayMode/HeadquartersBridgeLifecycleTests.cs.meta' = 'a22a5cb6a41546f5a49af6f156a1de95'
    'Tests/PlayMode/Dvoroviki.Headquarters.Bridge.PlayModeTests.asmdef.meta' = '6f015bb9916740d297097606d6c5d04d'
}

function Get-CanonicalPath {
    param([Parameter(Mandatory = $true)][string]$Path)
    return [IO.Path]::GetFullPath($Path).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
}

function Assert-PathWithin {
    param([string]$Path, [string]$Parent, [string]$Label)
    $resolvedPath = Get-CanonicalPath $Path
    $resolvedParent = Get-CanonicalPath $Parent
    $prefix = $resolvedParent + [IO.Path]::DirectorySeparatorChar
    if (-not $resolvedPath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "$Label must stay under $resolvedParent"
    }
    return $resolvedPath
}

function New-DvUnmanagedDelegateType {
    param([Type]$ReturnType, [Type[]]$ParameterTypes)
    $assemblyName = [Reflection.AssemblyName]::new('DvorovikiPathApi' + [Guid]::NewGuid().ToString('N'))
    $assembly = [Reflection.Emit.AssemblyBuilder]::DefineDynamicAssembly(
        $assemblyName, [Reflection.Emit.AssemblyBuilderAccess]::Run)
    $module = $assembly.DefineDynamicModule('main')
    $builder = $module.DefineType(
        'DvorovikiPathDelegate' + [Guid]::NewGuid().ToString('N'),
        [Reflection.TypeAttributes]'Class,Public,Sealed', [MulticastDelegate])
    $constructor = $builder.DefineConstructor(
        [Reflection.MethodAttributes]'RTSpecialName,HideBySig,Public',
        [Reflection.CallingConventions]::Standard, @([object], [IntPtr]))
    $constructor.SetImplementationFlags([Reflection.MethodImplAttributes]'Runtime,Managed')
    $invoke = $builder.DefineMethod(
        'Invoke', [Reflection.MethodAttributes]'Public,HideBySig,NewSlot,Virtual',
        $ReturnType, $ParameterTypes)
    $invoke.SetImplementationFlags([Reflection.MethodImplAttributes]'Runtime,Managed')
    return $builder.CreateType()
}

function Initialize-DvWin32PathApi {
    $createVariable = Get-Variable -Scope Script -Name dvCreateFileW -ErrorAction SilentlyContinue
    $finalVariable = Get-Variable -Scope Script -Name dvGetFinalPathNameByHandleW -ErrorAction SilentlyContinue
    if ($null -ne $createVariable -and $null -ne $finalVariable) { return }
    if (-not [OperatingSystem]::IsWindows()) { throw 'The guarded writer currently requires Windows handle semantics.' }
    $script:dvKernel32 = [Runtime.InteropServices.NativeLibrary]::Load('kernel32.dll')
    $createType = New-DvUnmanagedDelegateType -ReturnType ([IntPtr]) -ParameterTypes @(
        [IntPtr], [uint32], [uint32], [IntPtr], [uint32], [uint32], [IntPtr])
    $finalType = New-DvUnmanagedDelegateType -ReturnType ([uint32]) -ParameterTypes @(
        [IntPtr], [IntPtr], [uint32], [uint32])
    $script:dvCreateFileW = [Runtime.InteropServices.Marshal]::GetDelegateForFunctionPointer(
        [Runtime.InteropServices.NativeLibrary]::GetExport($script:dvKernel32, 'CreateFileW'), $createType)
    $script:dvGetFinalPathNameByHandleW = [Runtime.InteropServices.Marshal]::GetDelegateForFunctionPointer(
        [Runtime.InteropServices.NativeLibrary]::GetExport($script:dvKernel32, 'GetFinalPathNameByHandleW'), $finalType)
}

function Get-DvFinalPathFromHandle {
    param([Microsoft.Win32.SafeHandles.SafeFileHandle]$Handle)
    Initialize-DvWin32PathApi
    $capacity = 32768
    $buffer = [Runtime.InteropServices.Marshal]::AllocHGlobal($capacity * 2)
    try {
        $length = $script:dvGetFinalPathNameByHandleW.Invoke(
            $Handle.DangerousGetHandle(), $buffer, [uint32]$capacity, [uint32]0)
        if ($length -eq 0 -or $length -ge $capacity) { throw 'Unable to resolve a stable final path from the open handle.' }
        $path = [Runtime.InteropServices.Marshal]::PtrToStringUni($buffer, [int]$length)
        if ($path.StartsWith('\\?\UNC\', [StringComparison]::OrdinalIgnoreCase)) {
            $path = '\\' + $path.Substring(8)
        }
        elseif ($path.StartsWith('\\?\', [StringComparison]::OrdinalIgnoreCase)) {
            $path = $path.Substring(4)
        }
        return Get-CanonicalPath $path
    }
    finally { [Runtime.InteropServices.Marshal]::FreeHGlobal($buffer) }
}

function Open-DvDirectoryHandle {
    param([string]$Path)
    Initialize-DvWin32PathApi
    $pointer = [Runtime.InteropServices.Marshal]::StringToHGlobalUni($Path)
    try {
        $raw = $script:dvCreateFileW.Invoke(
            $pointer,
            [uint32]0x00000080,
            [uint32]0x00000003,
            [IntPtr]::Zero,
            [uint32]3,
            [uint32](0x02000000 -bor 0x00200000),
            [IntPtr]::Zero)
        if ($raw -eq [IntPtr](-1)) { throw "Unable to open guarded directory handle: $Path" }
        return [Microsoft.Win32.SafeHandles.SafeFileHandle]::new($raw, $true)
    }
    finally { [Runtime.InteropServices.Marshal]::FreeHGlobal($pointer) }
}

function Assert-DvNoReparseAbsolutePath {
    param([string]$Path)
    $full = Get-CanonicalPath $Path
    $root = [IO.Path]::GetPathRoot($full)
    if ([string]::IsNullOrWhiteSpace($root)) { throw "Path has no absolute root: $full" }
    $current = $root
    $relative = $full.Substring($root.Length)
    foreach ($segment in @($relative.Split(@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar),
        [StringSplitOptions]::RemoveEmptyEntries))) {
        $current = Join-Path $current $segment
        $attributes = [IO.File]::GetAttributes($current)
        if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse path component is forbidden: $current"
        }
        if (($attributes -band [IO.FileAttributes]::Directory) -eq 0) {
            throw "Directory path component is not a directory: $current"
        }
    }
}

function Assert-DvTreeContainsNoReparsePoints {
    param([string]$Root)
    $rootPath = Get-CanonicalPath $Root
    $rootAttributes = [IO.File]::GetAttributes($rootPath)
    if (($rootAttributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
        ($rootAttributes -band [IO.FileAttributes]::Directory) -eq 0) {
        throw "Tree root is a reparse point or non-directory: $rootPath"
    }
    foreach ($entry in Get-ChildItem -LiteralPath $rootPath -Force -Recurse) {
        if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse entry is forbidden in the guarded tree: $($entry.FullName)"
        }
    }
}

function Enter-DvOwnedDirectoryLease {
    param(
        [string]$AnchorRoot,
        [string]$Directory,
        [switch]$Create,
        [string]$ExistingGuardFile,
        [switch]$EphemeralGuard
    )
    $anchor = Get-CanonicalPath $AnchorRoot
    $target = Get-CanonicalPath $Directory
    $relative = [IO.Path]::GetRelativePath($anchor, $target)
    Assert-DvSessionBudget -Stage 'owned directory lease'
    if ($relative -eq '..' -or $relative.StartsWith('..' + [IO.Path]::DirectorySeparatorChar) -or
        [IO.Path]::IsPathRooted($relative)) { throw "Owned directory escapes its anchor: $target" }
    Assert-DvNoReparseAbsolutePath -Path $anchor
    $handles = [Collections.Generic.List[Microsoft.Win32.SafeHandles.SafeFileHandle]]::new()
    $guards = [Collections.Generic.List[IO.FileStream]]::new()
    try {
        $anchorHandle = Open-DvDirectoryHandle -Path $anchor
        $handles.Add($anchorHandle)
        if (-not [string]::Equals((Get-DvFinalPathFromHandle $anchorHandle), $anchor, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Anchor final path mismatch: $anchor"
        }
        $current = $anchor
        if ($relative -ne '.') {
            foreach ($segment in @($relative.Split(@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar),
                [StringSplitOptions]::RemoveEmptyEntries))) {
                $current = Join-Path $current $segment
                try { $attributes = [IO.File]::GetAttributes($current) }
                catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException] {
                    if (-not $Create) { throw "Owned directory is missing: $current" }
                    Assert-DvSessionBudget -Stage 'owned directory creation'
                    [IO.Directory]::CreateDirectory($current) | Out-Null
                    $attributes = [IO.File]::GetAttributes($current)
                }
                if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                    ($attributes -band [IO.FileAttributes]::Directory) -eq 0) {
                    throw "Owned directory is a reparse point or non-directory: $current"
                }
                $handle = Open-DvDirectoryHandle -Path $current
                $handles.Add($handle)
                if (-not [string]::Equals((Get-DvFinalPathFromHandle $handle), (Get-CanonicalPath $current),
                    [StringComparison]::OrdinalIgnoreCase)) { throw "Owned directory final path mismatch: $current" }
                $attributes = [IO.File]::GetAttributes($current)
                if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                    throw "Owned directory became a reparse point: $current"
                }
            }
        }
        if ($Create -or $EphemeralGuard) {
            $guardPath = Join-Path $target ('.dvoroviki-path-lease-' + [Guid]::NewGuid().ToString('N') + '.lock')
            Assert-DvSessionBudget -Stage 'owned directory guard creation'
            $guard = [IO.FileStream]::new($guardPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite,
                [IO.FileShare]::Read, 1, [IO.FileOptions]::DeleteOnClose)
            $guards.Add($guard)
        }
        elseif (-not [string]::IsNullOrWhiteSpace($ExistingGuardFile)) {
            $guardPath = Get-CanonicalPath $ExistingGuardFile
            $guardRelative = [IO.Path]::GetRelativePath($target, $guardPath)
            if ($guardRelative -eq '..' -or
                $guardRelative.StartsWith('..' + [IO.Path]::DirectorySeparatorChar) -or
                [IO.Path]::IsPathRooted($guardRelative)) { throw 'Existing guard file is outside the leased directory.' }
            $guardAttributes = [IO.File]::GetAttributes($guardPath)
            if (($guardAttributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                ($guardAttributes -band [IO.FileAttributes]::Directory) -ne 0) {
                throw 'Existing guard file is a reparse point or directory.'
            }
            $guard = [IO.FileStream]::new($guardPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            if (-not [string]::Equals((Get-DvFinalPathFromHandle $guard.SafeFileHandle), $guardPath,
                [StringComparison]::OrdinalIgnoreCase)) { $guard.Dispose(); throw 'Existing guard final path mismatch.' }
            $guards.Add($guard)
        }
        return [pscustomobject]@{ Anchor = $anchor; Path = $target; Handles = $handles; Guards = $guards }
    }
    catch {
        for ($index = $guards.Count - 1; $index -ge 0; $index--) { $guards[$index].Dispose() }
        for ($index = $handles.Count - 1; $index -ge 0; $index--) { $handles[$index].Dispose() }
        throw
    }
}

function Exit-DvOwnedDirectoryLease {
    param([object]$Lease)
    if ($null -eq $Lease) { return }
    for ($index = $Lease.Handles.Count - 1; $index -ge 0; $index--) { $Lease.Handles[$index].Dispose() }
    for ($index = $Lease.Guards.Count - 1; $index -ge 0; $index--) { $Lease.Guards[$index].Dispose() }
}

function Get-DvOwnedFileRecord {
    param(
        [object]$DirectoryLease,
        [string]$Path,
        [switch]$AllowMissing
    )
    Assert-DvSessionBudget -Stage 'owned file read'
    $full = Get-CanonicalPath $Path
    if (-not [string]::Equals((Get-CanonicalPath (Split-Path -Parent $full)), $DirectoryLease.Path,
        [StringComparison]::OrdinalIgnoreCase)) { throw "File is outside its leased directory: $full" }
    try { $attributes = [IO.File]::GetAttributes($full) }
    catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException] {
        if ($AllowMissing) { return $null }
        throw "Owned file is missing: $full"
    }
    if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
        ($attributes -band [IO.FileAttributes]::Directory) -ne 0) {
        throw "Owned file is a reparse point or directory: $full"
    }
    $stream = [IO.FileStream]::new($full, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        if (-not [string]::Equals((Get-DvFinalPathFromHandle $stream.SafeFileHandle), $full,
            [StringComparison]::OrdinalIgnoreCase)) { throw "Owned file final path mismatch: $full" }
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
        finally { $sha.Dispose() }
        $stream.Position = 0
        return [pscustomobject]@{ Path = $full; Size = $stream.Length; Sha256 = $hash; Stream = $stream }
    }
    catch { $stream.Dispose(); throw }
}

function Close-DvOwnedFileRecord {
    param([object]$Record)
    if ($null -ne $Record -and $null -ne $Record.Stream) { $Record.Stream.Dispose() }
}

function Read-DvOwnedTextFile {
    param([object]$DirectoryLease, [string]$Path)
    $record = Get-DvOwnedFileRecord -DirectoryLease $DirectoryLease -Path $Path
    try {
        $reader = [IO.StreamReader]::new($record.Stream, [Text.UTF8Encoding]::new($false, $true), $true, 4096, $true)
        try { return $reader.ReadToEnd() }
        finally { $reader.Dispose() }
    }
    finally { Close-DvOwnedFileRecord $record }
}

function Write-DvOwnedNewBytes {
    param([object]$DirectoryLease, [string]$Path, [byte[]]$Bytes)
    Assert-DvSessionBudget -Stage 'owned file creation'
    $full = Get-CanonicalPath $Path
    if (-not [string]::Equals((Get-CanonicalPath (Split-Path -Parent $full)), $DirectoryLease.Path,
        [StringComparison]::OrdinalIgnoreCase)) { throw "Write target is outside its leased directory: $full" }
    $existing = Get-DvOwnedFileRecord -DirectoryLease $DirectoryLease -Path $full -AllowMissing
    if ($null -ne $existing) {
        Close-DvOwnedFileRecord $existing
        throw "Refusing to overwrite an existing owned file: $full"
    }
    $temporary = Join-Path $DirectoryLease.Path ('.dvoroviki-new-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    $created = $false
    try {
        Assert-DvSessionBudget -Stage 'owned temporary creation'
        $stream = [IO.FileStream]::new($temporary, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write,
            [IO.FileShare]::None, 4096, [IO.FileOptions]::WriteThrough)
        $created = $true
        try {
            Assert-DvSessionBudget -Stage 'owned bytes write'
            $stream.Write($Bytes, 0, $Bytes.Length); $stream.Flush($true)
        }
        finally { $stream.Dispose() }
        $attributes = [IO.File]::GetAttributes($temporary)
        if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'New temporary file became a reparse point.' }
        Assert-DvSessionBudget -Stage 'owned temporary promotion'
        [IO.File]::Move($temporary, $full)
        $created = $false
    }
    finally { if ($created) { Write-Warning "Preserved unpromoted owned temporary for diagnosis: $temporary" } }
}

function Write-DvOwnedNewText {
    param([object]$DirectoryLease, [string]$Path, [string]$Text)
    Write-DvOwnedNewBytes -DirectoryLease $DirectoryLease -Path $Path -Bytes (
        [Text.UTF8Encoding]::new($false).GetBytes($Text.Replace("`r`n", "`n")))
}

function Copy-DvOwnedNewFile {
    param([object]$DirectoryLease, [string]$Path, [object]$SourceRecord)
    Assert-DvSessionBudget -Stage 'artifact promotion'
    $full = Get-CanonicalPath $Path
    if (-not [string]::Equals((Get-CanonicalPath (Split-Path -Parent $full)), $DirectoryLease.Path,
        [StringComparison]::OrdinalIgnoreCase)) { throw "Copy target is outside its leased directory: $full" }
    $existing = Get-DvOwnedFileRecord -DirectoryLease $DirectoryLease -Path $full -AllowMissing
    if ($null -ne $existing) {
        Close-DvOwnedFileRecord $existing
        throw "Refusing to overwrite an existing owned file: $full"
    }
    $temporary = Join-Path $DirectoryLease.Path ('.dvoroviki-copy-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    $created = $false
    try {
        Assert-DvSessionBudget -Stage 'artifact temporary creation'
        $stream = [IO.FileStream]::new($temporary, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write,
            [IO.FileShare]::None, 4096, [IO.FileOptions]::WriteThrough)
        $created = $true
        try {
            $SourceRecord.Stream.Position = 0
            Assert-DvSessionBudget -Stage 'artifact bytes copy'
            $SourceRecord.Stream.CopyTo($stream)
            $stream.Flush($true)
        }
        finally { $stream.Dispose(); $SourceRecord.Stream.Position = 0 }
        $attributes = [IO.File]::GetAttributes($temporary)
        if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Copied temporary file became a reparse point.' }
        Assert-DvSessionBudget -Stage 'artifact atomic promotion'
        [IO.File]::Move($temporary, $full)
        $created = $false
        $result = Get-DvOwnedFileRecord -DirectoryLease $DirectoryLease -Path $full
        try {
            if ($result.Size -ne $SourceRecord.Size -or $result.Sha256 -ne $SourceRecord.Sha256) {
                throw "Atomic copied file readback mismatch: $full"
            }
        }
        finally { Close-DvOwnedFileRecord $result }
    }
    finally { if ($created) { Write-Warning "Preserved unpromoted owned temporary for diagnosis: $temporary" } }
}

function Convert-DvCapSecondsToMilliseconds {
    param([long]$Seconds)
    if ($Seconds -le 0 -or $Seconds -gt [long][Math]::Floor([int]::MaxValue / 1000.0)) {
        throw 'Process cap seconds must be positive and fit an Int32 millisecond wait.'
    }
    return [int]($Seconds * 1000)
}

function Assert-DvSessionBudget {
    param([string]$Stage)
    $limit = Convert-DvCapSecondsToMilliseconds -Seconds 1200
    if ($script:dvRunCapped -or $script:dvRunClock.ElapsedMilliseconds -ge $limit) {
        $script:dvRunCapped = $true
        throw "MATERIALIZER_CAP_EXCEEDED before $Stage; no new operation is permitted."
    }
}

function Get-DvOperationCapMilliseconds {
    param([ValidateSet('Git', 'Probe', 'Restore', 'Build')][string]$OperationKind)
    $seconds = switch ($OperationKind) {
        'Git' { 60 }
        'Probe' { 60 }
        'Restore' { 180 }
        'Build' { 300 }
    }
    return Convert-DvCapSecondsToMilliseconds -Seconds $seconds
}

function Update-DvOwnedProcessObservation {
    param([object]$Owner, [long]$OperationElapsedMs, [long]$SessionElapsedMs)
    $Owner.ObservationCount++
    if ($OperationElapsedMs -lt 0 -or $SessionElapsedMs -lt 0) {
        $Owner.Capped = $true
        $Owner.LastObservationError = 'Negative monotonic observation; no new operation is permitted.'
        $script:dvRunCapped = $true
    }
    if ($OperationElapsedMs -ge $Owner.CapMs -or $SessionElapsedMs -ge $Owner.SessionCapMs) {
        $Owner.Capped = $true
        $script:dvRunCapped = $true
    }
    if ($Owner.Capped) { $Owner.Disposition = 'CAP_EXCEEDED_UNKNOWN_OWNED' }
    try {
        if ($Owner.Process.WaitForExit(0)) {
            if (-not $Owner.ExitObserved) {
                $Owner.ExitObserved = $true
                $Owner.ExitObservedUtc = [DateTime]::UtcNow.ToString('O')
            }
            if (-not $Owner.ExitCodeCaptured) {
                $native = $Owner.Process.ExitCode
                if ($native -isnot [int]) { throw 'Native exit code is not a strict Int32.' }
                $Owner.ExitCode = $native
                $Owner.ExitCodeCaptured = $true
                $Owner.NativeCapturedUtc = [DateTime]::UtcNow.ToString('O')
            }
        }
    }
    catch { $Owner.LastObservationError = $_.Exception.Message }
    if (-not $Owner.ExitObserved -or -not $Owner.ExitCodeCaptured) { return $false }
    if (($null -ne $Owner.StdoutTask -and -not $Owner.StdoutTask.IsCompleted) -or
        ($null -ne $Owner.StderrTask -and -not $Owner.StderrTask.IsCompleted)) { return $false }
    if ($Owner.OutputKind -eq 'File' -and -not $Owner.WriterStarted) {
        $Owner.WriterStarted = $true
        try { $Owner.WriterTask = $Owner.OutputStream.FlushAsync() }
        catch { $Owner.Faults.Add("Writer flush start: $($_.Exception.Message)") }
    }
    if ($null -ne $Owner.WriterTask -and -not $Owner.WriterTask.IsCompleted) { return $false }
    $Owner.TasksCompletedUtc = [DateTime]::UtcNow.ToString('O')
    return $true
}

function Wait-DvOwnedProcessCompletion {
    param([object]$Owner, [object]$OperationClock, [scriptblock]$ObservationPause)
    $nextHoldReceiptMs = [long]0
    while ($true) {
        $terminal = Update-DvOwnedProcessObservation -Owner $Owner `
            -OperationElapsedMs $OperationClock.ElapsedMilliseconds `
            -SessionElapsedMs $script:dvRunClock.ElapsedMilliseconds
        if ($terminal) { return }
        if ($Owner.Capped -and $OperationClock.ElapsedMilliseconds -ge $nextHoldReceiptMs) {
            # Console failure is not authority to unwind and abandon the owner.
            try {
                Write-Warning "$($Owner.OperationKind) CAP_EXCEEDED: retained exact PID $($Owner.ProcessId), observations $($Owner.ObservationCount); no retry or new stage."
            }
            catch { $Owner.LastObservationError = $_.Exception.Message }
            $nextHoldReceiptMs = $OperationClock.ElapsedMilliseconds + 30000
        }
        try { [void](& $ObservationPause 100) }
        catch {
            $Owner.LastObservationError = $_.Exception.Message
            Start-Sleep -Milliseconds 100
        }
    }
}

function Invoke-DvOwnedProcess {
    param(
        [string]$Executable,
        [string[]]$Arguments,
        [string]$WorkingDirectory,
        [hashtable]$EnvironmentVariables,
        [switch]$ClearEnvironment,
        [ValidateSet('Git', 'Probe', 'Restore', 'Build')][string]$OperationKind,
        [ValidateSet('Text', 'Memory', 'File')][string]$OutputKind = 'Text',
        [string]$OutputPath,
        [object]$DestinationLease,
        [scriptblock]$ProcessFactory = { [Diagnostics.Process]::new() },
        [scriptblock]$OperationClockFactory = { [Diagnostics.Stopwatch]::StartNew() },
        [scriptblock]$ObservationPause = { param([int]$Milliseconds) Start-Sleep -Milliseconds $Milliseconds }
    )
    Assert-DvSessionBudget -Stage "$OperationKind process"
    if ($null -ne $script:dvActiveProcessOwner) { throw 'Another exact process owner is still active.' }
    if ($OutputKind -eq 'File' -and [string]::IsNullOrWhiteSpace($OutputPath)) {
        throw 'A new owned file path is required for binary file output.'
    }
    if ($OutputKind -eq 'File' -and ($null -eq $DestinationLease -or
        -not [string]::Equals((Get-CanonicalPath (Split-Path -Parent $OutputPath)), $DestinationLease.Path,
            [StringComparison]::OrdinalIgnoreCase))) {
        throw 'Binary file output must remain in its exact owned destination lease.'
    }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $WorkingDirectory
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    if ($ClearEnvironment) { $start.Environment.Clear() }
    if ($null -ne $EnvironmentVariables) {
        foreach ($entry in $EnvironmentVariables.GetEnumerator()) {
            $start.Environment[[string]$entry.Key] = [string]$entry.Value
        }
    }
    foreach ($argument in $Arguments) { [void]$start.ArgumentList.Add($argument) }
    $process = & $ProcessFactory
    if ($null -eq $process) { throw 'Process factory returned no owned process.' }
    $process.StartInfo = $start
    $owner = [pscustomobject]@{
        Process = $process; OperationKind = $OperationKind; OutputKind = $OutputKind
        SourceRoot = $SourceRoot; Executable = $Executable; Arguments = @($Arguments)
        DestinationLease = $DestinationLease
        WorkingDirectory = $WorkingDirectory; CapMs = (Get-DvOperationCapMilliseconds $OperationKind)
        SessionCapMs = (Convert-DvCapSecondsToMilliseconds -Seconds 1200)
        CreatedUtc = [DateTime]::UtcNow.ToString('O'); StartAttemptUtc = $null
        StartConfirmedUtc = $null; ProcessCreatedUtc = $null; ProcessId = $null
        ExitObservedUtc = $null; ExitObserved = $false; ExitCodeCaptured = $false; ExitCode = $null
        NativeCapturedUtc = $null; TasksCompletedUtc = $null; DrainConfirmedUtc = $null
        ObservationCount = 0
        Disposition = 'CREATED_OWNED'
        ProvenNoStart = $false
        StdoutTask = $null; StderrTask = $null; WriterTask = $null; WriterStarted = $false
        OutputStream = $null; Capped = $false; LastObservationError = $null
        Faults = [Collections.Generic.List[string]]::new()
    }
    # Publish the exact owner before the only possible Start call.
    $script:dvActiveProcessOwner = $owner
    $started = $false
    try {
        if ($OutputKind -eq 'Memory') { $owner.OutputStream = [IO.MemoryStream]::new() }
        elseif ($OutputKind -eq 'File') {
            Assert-DvSessionBudget -Stage 'Git blob destination creation'
            $owner.OutputStream = [IO.File]::Open($OutputPath, [IO.FileMode]::CreateNew,
                [IO.FileAccess]::Write, [IO.FileShare]::None)
        }
        Assert-DvSessionBudget -Stage "$OperationKind Start"
        $operationClock = & $OperationClockFactory
        Assert-DvSessionBudget -Stage "$OperationKind Start after clock setup"
        $owner.StartAttemptUtc = [DateTime]::UtcNow.ToString('O')
        $owner.Disposition = 'START_ATTEMPT_UNKNOWN_OWNED'
        try { $started = $process.Start() }
        catch { $owner.Faults.Add("START_UNKNOWN: $($_.Exception.Message)") }
        if ($started -or $owner.Faults.Count -gt 0) {
            if ($started) { $owner.StartConfirmedUtc = [DateTime]::UtcNow.ToString('O') }
            try {
                $owner.ProcessId = [int]$process.Id
                $owner.ProcessCreatedUtc = $process.StartTime.ToUniversalTime().ToString('O')
            }
            catch { $owner.Faults.Add("Start provenance: $($_.Exception.Message)") }
            try {
                if ($OutputKind -eq 'Text') { $owner.StdoutTask = $process.StandardOutput.ReadToEndAsync() }
                else { $owner.StdoutTask = $process.StandardOutput.BaseStream.CopyToAsync($owner.OutputStream) }
            }
            catch { $owner.Faults.Add("Stdout task start: $($_.Exception.Message)") }
            try { $owner.StderrTask = $process.StandardError.ReadToEndAsync() }
            catch { $owner.Faults.Add("Stderr task start: $($_.Exception.Message)") }
        }
        elseif ($owner.Faults.Count -eq 0) {
            $owner.ProvenNoStart = $true
            $owner.Disposition = 'PROVEN_NO_START'
            throw "Process Start returned false: $Executable"
        }
        Wait-DvOwnedProcessCompletion -Owner $owner -OperationClock $operationClock -ObservationPause $ObservationPause
        $stdout = $null
        $stderr = $null
        if ($null -ne $owner.StdoutTask) {
            try {
                if ($OutputKind -eq 'Text') { $stdout = $owner.StdoutTask.GetAwaiter().GetResult() }
                else { [void]$owner.StdoutTask.GetAwaiter().GetResult() }
            }
            catch { $owner.Faults.Add("Stdout drain: $($_.Exception.Message)") }
        }
        if ($null -ne $owner.StderrTask) {
            try { $stderr = $owner.StderrTask.GetAwaiter().GetResult() }
            catch { $owner.Faults.Add("Stderr drain: $($_.Exception.Message)") }
        }
        if ($null -ne $owner.WriterTask) {
            try { [void]$owner.WriterTask.GetAwaiter().GetResult() }
            catch { $owner.Faults.Add("Writer flush: $($_.Exception.Message)") }
        }
        if ($owner.Faults.Count -eq 0) { $owner.DrainConfirmedUtc = [DateTime]::UtcNow.ToString('O') }
        $bytes = $null
        if ($OutputKind -eq 'Memory' -and $owner.Faults.Count -eq 0) {
            $bytes = $owner.OutputStream.ToArray()
        }
        if ($operationClock.ElapsedMilliseconds -ge $owner.CapMs -or
            $script:dvRunClock.ElapsedMilliseconds -ge $owner.SessionCapMs) {
            $owner.Capped = $true
            $script:dvRunCapped = $true
        }
        if ($owner.Capped) {
            $owner.Disposition = 'CAP_EXCEEDED_EXIT_TASKS_TERMINAL'
            throw "$OperationKind CAP_EXCEEDED; native exit $($owner.ExitCode) observed, but success is forbidden."
        }
        if ($owner.Faults.Count -gt 0) {
            $owner.Disposition = 'FAULT_EXIT_TASKS_TERMINAL'
            throw "$OperationKind owned process failure: $($owner.Faults -join ' | ')"
        }
        $owner.Disposition = 'NORMAL_EXIT_DRAIN_CONFIRMED'
        return [pscustomobject]@{
            exit_code = $owner.ExitCode; stdout = $stdout; stdout_bytes = $bytes; stderr = $stderr
            owner = [pscustomobject]@{
                operation_kind = $owner.OperationKind; executable = $owner.Executable
                arguments = $owner.Arguments; source_root = $owner.SourceRoot
                process_id = $owner.ProcessId; process_created_utc = $owner.ProcessCreatedUtc
                created_utc = $owner.CreatedUtc; native_captured_utc = $owner.NativeCapturedUtc
                start_attempt_utc = $owner.StartAttemptUtc; start_confirmed_utc = $owner.StartConfirmedUtc
                exit_observed_utc = $owner.ExitObservedUtc; native_exit_code = $owner.ExitCode
                drain_confirmed_utc = $owner.DrainConfirmedUtc; disposition = $owner.Disposition
            }
        }
    }
    finally {
        if ($null -ne $owner.StartAttemptUtc -and -not $owner.ProvenNoStart -and
            $null -eq $owner.TasksCompletedUtc) {
            Wait-DvOwnedProcessCompletion -Owner $owner -OperationClock $operationClock -ObservationPause $ObservationPause
        }
        # This branch is reached only for proven no-Start or after direct exit and all owned tasks finish.
        if ($owner.ProvenNoStart -or $null -eq $owner.StartAttemptUtc) {
            $owner.ProvenNoStart = $true
            $owner.Capped = $script:dvRunCapped
            $owner.Disposition = if ($owner.Capped) { 'CAP_EXCEEDED_PROVEN_NO_START' } else { 'PROVEN_NO_START' }
            if ($null -ne $owner.OutputStream) { $owner.OutputStream.Dispose() }
            $process.Dispose()
            $script:dvProcessObservations.Add($owner)
            $script:dvActiveProcessOwner = $null
        }
        elseif ($owner.ExitObserved -and $owner.ExitCodeCaptured -and
            ($null -eq $owner.StdoutTask -or $owner.StdoutTask.IsCompleted) -and
            ($null -eq $owner.StderrTask -or $owner.StderrTask.IsCompleted) -and
            ($null -eq $owner.WriterTask -or $owner.WriterTask.IsCompleted)) {
            if ($null -ne $owner.OutputStream) { $owner.OutputStream.Dispose() }
            $process.Dispose()
            $script:dvProcessObservations.Add($owner)
            $script:dvActiveProcessOwner = $null
        }
    }
}

function Invoke-TextProcess {
    param(
        [string]$Executable, [string[]]$Arguments, [string]$WorkingDirectory,
        [hashtable]$EnvironmentVariables, [switch]$ClearEnvironment,
        [ValidateSet('Git', 'Probe', 'Restore', 'Build')][string]$OperationKind,
        [switch]$AllowFailure,
        [scriptblock]$ProcessFactory = { [Diagnostics.Process]::new() },
        [scriptblock]$OperationClockFactory = { [Diagnostics.Stopwatch]::StartNew() },
        [scriptblock]$ObservationPause = { param([int]$Milliseconds) Start-Sleep -Milliseconds $Milliseconds }
    )
    $result = Invoke-DvOwnedProcess -Executable $Executable -Arguments $Arguments `
        -WorkingDirectory $WorkingDirectory -EnvironmentVariables $EnvironmentVariables `
        -ClearEnvironment:$ClearEnvironment -OperationKind $OperationKind `
        -ProcessFactory $ProcessFactory -OperationClockFactory $OperationClockFactory `
        -ObservationPause $ObservationPause
    if (-not $AllowFailure -and $result.exit_code -ne 0) {
        throw "$Executable exited $($result.exit_code): $($result.stderr)"
    }
    return $result
}

function Get-DvIsolatedBuildEnvironment {
    param(
        [string]$DotnetPath,
        [string]$BuildRoot,
        [string]$Packages,
        [string]$TemporaryRoot,
        [string]$CliHome,
        [string]$ProgramFilesX86,
        [string]$ProgramFiles,
        [string]$AppData,
        [string]$LocalAppData
    )
    $systemRoot = [Environment]::GetEnvironmentVariable('SystemRoot')
    if ([string]::IsNullOrWhiteSpace($systemRoot)) { throw 'SystemRoot is unavailable for the isolated build process.' }
    if ([string]::IsNullOrWhiteSpace($ProgramFilesX86) -or [string]::IsNullOrWhiteSpace($ProgramFiles) -or
        [string]::IsNullOrWhiteSpace($AppData) -or [string]::IsNullOrWhiteSpace($LocalAppData)) {
        throw 'All four owned virtual ProgramFiles and app-data paths are required and cannot be null or empty.'
    }
    $resolvedBuildRoot = Get-CanonicalPath $BuildRoot
    foreach ($ownedEnvironmentRoot in @($ProgramFilesX86, $ProgramFiles, $AppData, $LocalAppData)) {
        $resolved = Get-CanonicalPath $ownedEnvironmentRoot
        $relative = [IO.Path]::GetRelativePath($resolvedBuildRoot, $resolved)
        if ($relative -eq '..' -or $relative.StartsWith('..' + [IO.Path]::DirectorySeparatorChar) -or
            [IO.Path]::IsPathRooted($relative)) { throw "Virtual environment path escapes the owned build root: $resolved" }
        $attributes = [IO.File]::GetAttributes($resolved)
        if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
            ($attributes -band [IO.FileAttributes]::Directory) -eq 0) {
            throw "Virtual environment path is a reparse point or non-directory: $resolved"
        }
        if (@(Get-ChildItem -LiteralPath $resolved -Force).Count -ne 0) {
            throw "Virtual environment path must be empty: $resolved"
        }
    }
    return @{
        'SystemRoot' = $systemRoot
        'WINDIR' = $systemRoot
        'ComSpec' = Join-Path $systemRoot 'System32\cmd.exe'
        'PATH' = ((Split-Path -Parent $DotnetPath), (Join-Path $systemRoot 'System32')) -join [IO.Path]::PathSeparator
        'PATHEXT' = '.COM;.EXE;.BAT;.CMD'
        'TEMP' = $TemporaryRoot
        'TMP' = $TemporaryRoot
        'DOTNET_CLI_HOME' = $CliHome
        'DOTNET_CLI_TELEMETRY_OPTOUT' = '1'
        'DOTNET_NOLOGO' = '1'
        'DOTNET_GENERATE_ASPNET_CERTIFICATE' = 'false'
        'DOTNET_ADD_GLOBAL_TOOLS_TO_PATH' = 'false'
        'DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE' = '1'
        'DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER' = '1'
        'MSBUILDDISABLENODEREUSE' = '1'
        'NUGET_PACKAGES' = $Packages
        'ProgramFiles(x86)' = $ProgramFilesX86
        'ProgramFiles' = $ProgramFiles
        'APPDATA' = $AppData
        'LOCALAPPDATA' = $LocalAppData
    }
}

function Invoke-GitText {
    param([string]$GitPath, [string]$RepositoryRoot, [string[]]$Arguments)
    $result = Invoke-TextProcess -Executable $GitPath -Arguments (@('-C', $RepositoryRoot) + $Arguments) `
        -WorkingDirectory $RepositoryRoot -OperationKind Git
    return $result.stdout.Trim()
}

function Write-GitBlob {
    param(
        [string]$GitPath,
        [string]$RepositoryRoot,
        [string]$Blob,
        [string]$Destination,
        [object]$DestinationLease
    )
    if (-not [string]::Equals((Get-CanonicalPath (Split-Path -Parent $Destination)), $DestinationLease.Path,
        [StringComparison]::OrdinalIgnoreCase)) { throw 'Git blob destination is outside its leased directory.' }
    $result = Invoke-DvOwnedProcess -Executable $GitPath -WorkingDirectory $RepositoryRoot `
        -Arguments @('-C', $RepositoryRoot, 'cat-file', 'blob', $Blob) `
        -OperationKind Git -OutputKind File -OutputPath $Destination -DestinationLease $DestinationLease
    if ($result.exit_code -ne 0) { throw "Git blob extraction failed: $($result.stderr)" }
    return Get-DvOwnedFileRecord -DirectoryLease $DestinationLease -Path $Destination
}

function Get-GitBlobForFile {
    param([string]$GitPath, [string]$RepositoryRoot, [string]$Path)
    return (Invoke-GitText -GitPath $GitPath -RepositoryRoot $RepositoryRoot -Arguments @('hash-object', '--no-filters', '--', $Path)).Trim()
}

function Get-DvGitBlobFacts {
    param([string]$GitPath, [string]$RepositoryRoot, [string]$Revision, [string]$RelativePath)
    $blob = Invoke-GitText -GitPath $GitPath -RepositoryRoot $RepositoryRoot -Arguments @(
        'rev-parse', "${Revision}:$RelativePath")
    if ($blob -notmatch '^[0-9a-f]{40}$') { throw "Invalid Git blob pin: $RelativePath" }
    $result = Invoke-DvOwnedProcess -Executable $GitPath -WorkingDirectory $RepositoryRoot `
        -Arguments @('-C', $RepositoryRoot, 'cat-file', 'blob', $blob) `
        -OperationKind Git -OutputKind Memory
    if ($result.exit_code -ne 0) { throw "Git blob verification failed: $($result.stderr)" }
    $bytes = $result.stdout_bytes
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $sha256 = ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
    return [ordered]@{ path = $RelativePath; git_blob = $blob; size_bytes = $bytes.Length; sha256 = $sha256 }
}

function Get-DvPinnedInputManifest {
    param([string]$GitPath, [string]$RepositoryRoot)
    return @($domainInputPaths | ForEach-Object {
        Get-DvGitBlobFacts -GitPath $GitPath -RepositoryRoot $RepositoryRoot `
            -Revision $acceptedSourceRevision -RelativePath $_
    })
}

function Get-JsonSha256 {
    param([string[]]$Lines)
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($Lines -join "`n") + "`n")
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Get-DvBuildId {
    param([object[]]$Artifacts)
    $lines = @($acceptedSourceRevision, $acceptedRepositoryTree, $headquartersTree, $progressionTree, $b0SourceRevision) +
        @($Artifacts | ForEach-Object { "$($_.relative_path)|$($_.size_bytes)|$($_.sha256)" })
    return 'dv-t007-b0-' + (Get-JsonSha256 -Lines $lines).Substring(0, 24)
}

function Get-PublicApiFingerprint {
    param([string]$HeadquartersDll, [string]$ProgressionDll)
    [void][Reflection.Assembly]::LoadFrom($ProgressionDll)
    $assembly = [Reflection.Assembly]::LoadFrom($HeadquartersDll)
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($type in @($assembly.GetExportedTypes() | Sort-Object FullName)) {
        $lines.Add("type $($type.FullName)")
        $flags = [Reflection.BindingFlags]'Public,Instance,Static,DeclaredOnly'
        foreach ($member in @($type.GetMembers($flags) | Sort-Object MemberType, Name, { $_.ToString() })) {
            if ($member.MemberType -in @([Reflection.MemberTypes]::NestedType)) { continue }
            $lines.Add("  $($member.MemberType) $($member.ToString())")
        }
    }
    return [pscustomobject]@{ sha256 = Get-JsonSha256 -Lines $lines.ToArray(); lines = $lines.ToArray() }
}

function Get-DvVerifiedAssemblyBundle {
    param([object]$ModelLease)
    $fileRecords = [Collections.Generic.List[object]]::new()
    try {
        $records = @()
        foreach ($name in $artifactNames) {
            $file = Get-DvOwnedFileRecord -DirectoryLease $ModelLease -Path (Join-Path $ModelLease.Path $name)
            $fileRecords.Add($file)
            $records += [ordered]@{
                relative_path = "client/Assets/Dvoroviki/Headquarters/Model/$name"
                size_bytes = $file.Size
                sha256 = $file.Sha256
            }
        }
        Assert-ExpectedArtifacts -Records $records
        $progressionPath = Join-Path $ModelLease.Path 'Progression.dll'
        $headquartersPath = Join-Path $ModelLease.Path 'Headquarters.dll'
        $progressionAssembly = [Reflection.Assembly]::LoadFrom($progressionPath)
        $headquartersAssembly = [Reflection.Assembly]::LoadFrom($headquartersPath)
        $headquartersReferences = @($headquartersAssembly.GetReferencedAssemblies() | ForEach-Object Name | Sort-Object)
        $progressionReferences = @($progressionAssembly.GetReferencedAssemblies() | ForEach-Object Name | Sort-Object)
        if ($headquartersAssembly.GetName().Name -ne 'Headquarters' -or
            $progressionAssembly.GetName().Name -ne 'Progression' -or
            -not ($headquartersReferences -contains 'Progression') -or
            @($headquartersReferences | Where-Object { $_ -like 'UnityEngine*' }).Count -ne 0 -or
            @($progressionReferences | Where-Object { $_ -like 'UnityEngine*' }).Count -ne 0) {
            throw 'Assembly identity, dependency, or UnityEngine boundary is invalid.'
        }
        $hqProduct = (Get-Item -LiteralPath $headquartersPath).VersionInfo.ProductVersion
        $progressionProduct = (Get-Item -LiteralPath $progressionPath).VersionInfo.ProductVersion
        if ($hqProduct -ne "1.0.0+$acceptedSourceRevision" -or
            $progressionProduct -ne "1.0.0+$acceptedSourceRevision") {
            throw 'Assembly ProductVersion is not bound to the accepted source revision.'
        }
        $api = Get-PublicApiFingerprint -HeadquartersDll $headquartersPath -ProgressionDll $progressionPath
        return [pscustomobject]@{
            Records = $records
            FileRecords = $fileRecords
            PublicApiSha256 = $api.sha256
            HeadquartersReferences = $headquartersReferences
            ProgressionReferences = $progressionReferences
            HeadquartersProductVersion = $hqProduct
            ProgressionProductVersion = $progressionProduct
        }
    }
    catch {
        foreach ($record in $fileRecords) { Close-DvOwnedFileRecord $record }
        throw
    }
}

function Close-DvVerifiedAssemblyBundle {
    param([object]$Bundle)
    if ($null -eq $Bundle) { return }
    foreach ($record in $Bundle.FileRecords) { Close-DvOwnedFileRecord $record }
}

function Assert-B0ClientPins {
    param([string]$GitPath, [string]$RepositoryRoot)
    $actualTree = Invoke-GitText -GitPath $GitPath -RepositoryRoot $RepositoryRoot -Arguments @('rev-parse', "${b0SourceRevision}^{tree}")
    if ($actualTree -ne $b0SourceTree) { throw "B0-A source tree mismatch: $actualTree" }
    if ($b0ClientBlobs.Count -ne 11) { throw 'The B0-A client allowlist must contain exactly 11 paths.' }
    foreach ($entry in $b0ClientBlobs.GetEnumerator()) {
        $absolute = Join-Path $RepositoryRoot ($entry.Key -replace '/', [IO.Path]::DirectorySeparatorChar)
        $sourceFacts = Get-DvGitBlobFacts -GitPath $GitPath -RepositoryRoot $RepositoryRoot `
            -Revision $b0SourceRevision -RelativePath $entry.Key
        if ($sourceFacts.git_blob -ne $entry.Value) { throw "Embedded B0-A blob pin drift: $($entry.Key)" }
        $directoryLease = Enter-DvOwnedDirectoryLease -AnchorRoot $RepositoryRoot `
            -Directory (Split-Path -Parent $absolute)
        $fileRecord = $null
        try {
            $fileRecord = Get-DvOwnedFileRecord -DirectoryLease $directoryLease -Path $absolute
            if ($fileRecord.Size -ne $sourceFacts.size_bytes -or $fileRecord.Sha256 -ne $sourceFacts.sha256) {
                throw "Candidate B0-A bytes drift: $($entry.Key)"
            }
        }
        finally {
            Close-DvOwnedFileRecord $fileRecord
            Exit-DvOwnedDirectoryLease $directoryLease
        }
    }
}

function Assert-ClientContract {
    param([string]$RepositoryRoot, [string]$ModelRoot)
    $headquartersRoot = Join-Path $RepositoryRoot 'client\Assets\Dvoroviki\Headquarters'
    Assert-DvTreeContainsNoReparsePoints -Root $headquartersRoot
    $clientAsmdef = Get-Content -LiteralPath (Join-Path $headquartersRoot 'Dvoroviki.Headquarters.Client.asmdef') -Raw | ConvertFrom-Json
    if (-not $clientAsmdef.overrideReferences -or $clientAsmdef.autoReferenced -or -not $clientAsmdef.noEngineReferences) {
        throw 'Headquarters client asmdef boundary is invalid.'
    }
    $precompiled = @($clientAsmdef.precompiledReferences)
    if (($precompiled -join '|') -ne 'Headquarters.dll|Progression.dll') {
        throw 'Headquarters client asmdef must explicitly reference both pinned DLLs.'
    }
    foreach ($relative in @(
        'Tests/Editor/Dvoroviki.Headquarters.Bridge.EditorTests.asmdef',
        'Tests/PlayMode/Dvoroviki.Headquarters.Bridge.PlayModeTests.asmdef'
    )) {
        $definition = Get-Content -LiteralPath (Join-Path $headquartersRoot $relative) -Raw | ConvertFrom-Json
        if (-not $definition.overrideReferences -or $definition.autoReferenced -eq $false -or
            -not (@($definition.references) -contains 'Dvoroviki.Headquarters.Client') -or
            ((@($definition.precompiledReferences) -join '|') -ne 'Headquarters.dll|Progression.dll')) {
            throw "Test asmdef does not bind the client and both DLLs: $relative"
        }
    }
    $ignore = @((Get-Content -LiteralPath (Join-Path $ModelRoot '.gitignore')) | Where-Object { $_ -ne '' })
    if (($ignore -join '|') -ne ($artifactNames -join '|')) {
        throw 'Model .gitignore must exclude exactly the four derived DLL/PDB files.'
    }
    foreach ($entry in $expectedGuids.GetEnumerator()) {
        $metaPath = Join-Path $headquartersRoot ($entry.Key -replace '/', [IO.Path]::DirectorySeparatorChar)
        $text = Get-Content -LiteralPath $metaPath -Raw
        if ($text -notmatch "(?m)^guid: $([regex]::Escape($entry.Value))$") { throw "Stable GUID mismatch: $($entry.Key)" }
    }
    foreach ($dll in @('Headquarters.dll.meta', 'Progression.dll.meta')) {
        $text = Get-Content -LiteralPath (Join-Path $ModelRoot $dll) -Raw
        if ($text -notmatch '(?m)^PluginImporter:$' -or
            $text -notmatch '(?m)^  isExplicitlyReferenced: 1$' -or
            $text -notmatch '(?m)^  validateReferences: 1$') {
            throw "DLL importer contract is invalid: $dll"
        }
    }
    foreach ($pdb in @('Headquarters.pdb.meta', 'Progression.pdb.meta')) {
        $text = Get-Content -LiteralPath (Join-Path $ModelRoot $pdb) -Raw
        if ($text -notmatch '(?m)^DefaultImporter:$' -or $text -match '(?m)^PluginImporter:$') {
            throw "PDB importer must remain a separate DefaultImporter pending Editor confirmation: $pdb"
        }
    }
    $seen = @{}
    $clientAssets = Join-Path $RepositoryRoot 'client\Assets'
    Assert-DvTreeContainsNoReparsePoints -Root $clientAssets
    Get-ChildItem -LiteralPath $clientAssets -Filter '*.meta' -File -Recurse | ForEach-Object {
        $match = [regex]::Match((Get-Content -LiteralPath $_.FullName -Raw), '(?m)^guid:\s*([0-9a-f]{32})\s*$')
        if (-not $match.Success) { return }
        $guid = $match.Groups[1].Value
        if ($seen.ContainsKey($guid)) { throw "Duplicate Unity meta GUID: $guid in $($_.FullName) and $($seen[$guid])" }
        $seen[$guid] = $_.FullName
    }
}

function Assert-ExpectedArtifacts {
    param([object[]]$Records)
    foreach ($record in $Records) {
        $name = [IO.Path]::GetFileName([string]$record.relative_path)
        $expected = $expectedArtifacts[$name]
        if ($expected.sha256 -eq 'BOOTSTRAP') { throw 'Expected artifact pins are not frozen in the materializer.' }
        if ([string]$record.sha256 -ne [string]$expected.sha256 -or [long]$record.size_bytes -ne [long]$expected.size_bytes) {
            throw "Derived artifact pin mismatch: $name"
        }
    }
}

function Assert-Manifest {
    param(
        [object]$Manifest,
        [object[]]$Inputs,
        [object[]]$Artifacts,
        [string]$PublicApiSha,
        [string]$BuildId
    )
    if ($Manifest.schema_version -ne 1 -or $Manifest.state -ne 'source_materialized_editor_not_run' -or
        $Manifest.source.revision -ne $acceptedSourceRevision -or $Manifest.source.repository_tree -ne $acceptedRepositoryTree -or
        $Manifest.source.headquarters_tree -ne $headquartersTree -or $Manifest.source.progression_tree -ne $progressionTree -or
        $Manifest.client_source.revision -ne $b0SourceRevision -or $Manifest.client_source.repository_tree -ne $b0SourceTree -or
        [int]$Manifest.client_source.path_count -ne 11 -or @($Manifest.client_source.paths).Count -ne 11 -or
        $Manifest.toolchain.dotnet_sdk -ne $requiredSdk -or $Manifest.toolchain.target_framework -ne 'netstandard2.1' -or
        $Manifest.toolchain.lock_revision -ne $candidateBaseRevision -or
        $Manifest.toolchain.lock_git_blob -ne $toolchainLockBlob -or
        $Manifest.toolchain.lock_sha256 -ne $toolchainLockSha256 -or
        [long]$Manifest.toolchain.lock_size_bytes -ne $toolchainLockSize -or
        $Manifest.toolchain.restore -ne $restoreContract -or $Manifest.toolchain.build -ne $buildContract -or
        $Manifest.toolchain.auto_response_files -ne 'disabled' -or
        $Manifest.toolchain.ambient_directory_build_imports -ne 'disabled' -or
        $Manifest.toolchain.environment_mode -ne 'clear_then_allowlist' -or
        $Manifest.toolchain.virtual_program_files -ne 'two_owned_empty_roots_per_build' -or
        $Manifest.toolchain.virtual_app_data -ne 'two_distinct_owned_empty_roots_per_build' -or
        $Manifest.toolchain.unsupported_skip_first_time_experience_present -ne $false -or
        $Manifest.toolchain.supported_first_use_suppression.DOTNET_NOLOGO -ne '1' -or
        $Manifest.toolchain.supported_first_use_suppression.DOTNET_GENERATE_ASPNET_CERTIFICATE -ne 'false' -or
        $Manifest.toolchain.supported_first_use_suppression.DOTNET_ADD_GLOBAL_TOOLS_TO_PATH -ne 'false' -or
        ((@($Manifest.toolchain.environment_allowlist) -join '|') -ne ($isolatedEnvironmentKeys -join '|')) -or
        $Manifest.proof.Unity_Editor_import_compiled -ne $false -or $Manifest.proof.Android_emulator -ne 'NOT_RUN' -or
        $Manifest.build_id -ne $BuildId) {
        throw 'Tracked manifest header, pins, or proof boundary is invalid.'
    }
    $clientPaths = @($Manifest.client_source.paths)
    $clientIndex = 0
    foreach ($entry in $b0ClientBlobs.GetEnumerator()) {
        if ($clientPaths[$clientIndex].path -ne $entry.Key -or $clientPaths[$clientIndex].git_blob -ne $entry.Value) {
            throw "Tracked manifest client source drift: $($entry.Key)"
        }
        $clientIndex++
    }
    if (@($Manifest.inputs).Count -ne $Inputs.Count) { throw 'Tracked manifest input count mismatch.' }
    for ($index = 0; $index -lt $Inputs.Count; $index++) {
        $expected = $Inputs[$index]; $actual = @($Manifest.inputs)[$index]
        foreach ($field in @('path', 'git_blob', 'sha256')) {
            if ([string]$actual.$field -ne [string]$expected.$field) { throw "Tracked manifest input drift: $($expected.path) $field" }
        }
        if ([long]$actual.size_bytes -ne [long]$expected.size_bytes) { throw "Tracked manifest input size drift: $($expected.path)" }
    }
    if (@($Manifest.artifacts).Count -ne $Artifacts.Count) { throw 'Tracked manifest artifact count mismatch.' }
    for ($index = 0; $index -lt $Artifacts.Count; $index++) {
        $expected = $Artifacts[$index]; $actual = @($Manifest.artifacts)[$index]
        if ($actual.relative_path -ne $expected.relative_path -or $actual.sha256 -ne $expected.sha256 -or
            [long]$actual.size_bytes -ne [long]$expected.size_bytes) { throw "Tracked manifest artifact drift: $($expected.relative_path)" }
    }
    if ($Manifest.assembly_identity.headquarters.name -ne 'Headquarters' -or
        $Manifest.assembly_identity.progression.name -ne 'Progression' -or
        $Manifest.assembly_identity.headquarters.product_version -ne "1.0.0+$acceptedSourceRevision" -or
        $Manifest.assembly_identity.progression.product_version -ne "1.0.0+$acceptedSourceRevision" -or
        -not (@($Manifest.assembly_identity.headquarters.references) -contains 'Progression') -or
        @(@($Manifest.assembly_identity.headquarters.references) | Where-Object { $_ -like 'UnityEngine*' }).Count -ne 0 -or
        @(@($Manifest.assembly_identity.progression.references) | Where-Object { $_ -like 'UnityEngine*' }).Count -ne 0 -or
        $Manifest.assembly_identity.headquarters.public_api_sha256 -ne $PublicApiSha) {
        throw 'Tracked manifest assembly identity or API fingerprint is invalid.'
    }
}

$resolvedRoot = Get-CanonicalPath (Resolve-Path -LiteralPath $SourceRoot).Path
$sourceRootLease = Enter-DvOwnedDirectoryLease -AnchorRoot $resolvedRoot -Directory $resolvedRoot `
    -ExistingGuardFile (Join-Path $resolvedRoot 'AGENTS.md')
$modelLease = $null
$reportLease = $null
$logsLease = $null
$workLease = $null
$gitDirectoryLease = $null
$dotnetDirectoryLease = $null
$lockRecord = $null
$gitRecord = $null
$dotnetRecord = $null
$finalBundle = $null
$trackedManifestRecord = $null
$ownedBuildLeases = [Collections.Generic.List[object]]::new()
$ownedInputRecords = [Collections.Generic.List[object]]::new()
$ownedArtifactRecords = [Collections.Generic.List[object]]::new()
try {
$lockPath = Join-Path $resolvedRoot 'toolchain-lock.json'
$lockRecord = Get-DvOwnedFileRecord -DirectoryLease $sourceRootLease -Path $lockPath
$lockReader = [IO.StreamReader]::new($lockRecord.Stream, [Text.UTF8Encoding]::new($false, $true), $true, 4096, $true)
try { $lock = $lockReader.ReadToEnd() | ConvertFrom-Json }
finally { $lockReader.Dispose(); $lockRecord.Stream.Position = 0 }
$gitPath = Get-CanonicalPath ([string]$lock.support_tools.git.path)
$dotnetPath = Get-CanonicalPath ([string]$lock.server_dotnet.executable)
if (-not (Test-Path -LiteralPath $gitPath -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetPath -PathType Leaf)) {
    throw 'Pinned Git or dotnet executable is unavailable.'
}
$gitDirectoryLease = Enter-DvOwnedDirectoryLease -AnchorRoot (Split-Path -Parent $gitPath) `
    -Directory (Split-Path -Parent $gitPath) -ExistingGuardFile $gitPath
$dotnetDirectoryLease = Enter-DvOwnedDirectoryLease -AnchorRoot (Split-Path -Parent $dotnetPath) `
    -Directory (Split-Path -Parent $dotnetPath) -ExistingGuardFile $dotnetPath
$gitRecord = Get-DvOwnedFileRecord -DirectoryLease $gitDirectoryLease -Path $gitPath
$dotnetRecord = Get-DvOwnedFileRecord -DirectoryLease $dotnetDirectoryLease -Path $dotnetPath
$gitVersion = (Invoke-TextProcess -Executable $gitPath -Arguments @('--version') `
    -WorkingDirectory $resolvedRoot -OperationKind Git).stdout.Trim()
if ($gitVersion -ne "git version $($lock.support_tools.git.version)") { throw "Pinned Git version mismatch: $gitVersion" }
$dotnetVersion = (Invoke-TextProcess -Executable $dotnetPath -Arguments @('--version') `
    -WorkingDirectory $resolvedRoot -OperationKind Probe).stdout.Trim()
if ($dotnetVersion -ne $requiredSdk -or $dotnetVersion -ne [string]$lock.server_dotnet.selected_sdk) {
    throw "Pinned dotnet SDK mismatch: $dotnetVersion"
}
$gitRoot = Get-CanonicalPath (Invoke-GitText -GitPath $gitPath -RepositoryRoot $resolvedRoot -Arguments @('rev-parse', '--show-toplevel'))
if (-not [string]::Equals($gitRoot, $resolvedRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'SourceRoot must be the Git repository root.' }
$actualLockBlob = Invoke-GitText -GitPath $gitPath -RepositoryRoot $resolvedRoot -Arguments @('rev-parse', "${candidateBaseRevision}:toolchain-lock.json")
$candidateLockBlob = Get-GitBlobForFile -GitPath $gitPath -RepositoryRoot $resolvedRoot -Path $lockPath
if ($actualLockBlob -ne $toolchainLockBlob -or $candidateLockBlob -ne $toolchainLockBlob -or
    $lockRecord.Sha256 -ne $toolchainLockSha256 -or $lockRecord.Size -ne $toolchainLockSize) {
    throw 'toolchain-lock.json drifted from the assigned candidate base.'
}
$actualSourceTree = Invoke-GitText -GitPath $gitPath -RepositoryRoot $resolvedRoot -Arguments @('rev-parse', "${acceptedSourceRevision}^{tree}")
$actualHeadquartersTree = Invoke-GitText -GitPath $gitPath -RepositoryRoot $resolvedRoot -Arguments @('rev-parse', "${acceptedSourceRevision}:domain/Headquarters")
$actualProgressionTree = Invoke-GitText -GitPath $gitPath -RepositoryRoot $resolvedRoot -Arguments @('rev-parse', "${acceptedSourceRevision}:domain/Progression")
if ($actualSourceTree -ne $acceptedRepositoryTree -or $actualHeadquartersTree -ne $headquartersTree -or $actualProgressionTree -ne $progressionTree) {
    throw 'Accepted T007-A commit or subtree pin mismatch.'
}
Assert-B0ClientPins -GitPath $gitPath -RepositoryRoot $resolvedRoot

$modelRoot = if ($OutputDirectory) { Get-CanonicalPath $OutputDirectory } else { Get-CanonicalPath (Join-Path $resolvedRoot 'client\Assets\Dvoroviki\Headquarters\Model') }
$expectedModelRoot = Get-CanonicalPath (Join-Path $resolvedRoot 'client\Assets\Dvoroviki\Headquarters\Model')
if (-not [string]::Equals($modelRoot, $expectedModelRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "OutputDirectory must be the owned Headquarters Model directory: $expectedModelRoot"
}
$modelLease = Enter-DvOwnedDirectoryLease -AnchorRoot $resolvedRoot -Directory $modelRoot `
    -ExistingGuardFile (Join-Path $modelRoot '.gitignore')
$manifestPath = Join-Path $modelRoot 'Headquarters.model-build.json'
Assert-ClientContract -RepositoryRoot $resolvedRoot -ModelRoot $modelRoot
$reportRoot = Get-CanonicalPath (Join-Path $resolvedRoot 'reports\DV-T007-B0-UNITY-BRIDGE-FIX1')
$reportLease = Enter-DvOwnedDirectoryLease -AnchorRoot $resolvedRoot -Directory $reportRoot `
    -ExistingGuardFile (Join-Path $reportRoot '.gitignore')

if ($AdversarialProbe) {
    throw 'Legacy in-materializer adversarial writes are disabled; use the guarded FIX1 test harness.'
}

if ($VerifyArtifactsOnly) {
    $manifestRecord = $null
    $bundle = $null
    try {
        $manifestRecord = Get-DvOwnedFileRecord -DirectoryLease $modelLease -Path $manifestPath
        $reader = [IO.StreamReader]::new($manifestRecord.Stream, [Text.UTF8Encoding]::new($false, $true), $true, 4096, $true)
        try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json }
        finally { $reader.Dispose(); $manifestRecord.Stream.Position = 0 }
        $expectedInputs = Get-DvPinnedInputManifest -GitPath $gitPath -RepositoryRoot $resolvedRoot
        $bundle = Get-DvVerifiedAssemblyBundle -ModelLease $modelLease
        $expectedBuildId = Get-DvBuildId -Artifacts $bundle.Records
        Assert-Manifest -Manifest $manifest -Inputs $expectedInputs -Artifacts $bundle.Records `
            -PublicApiSha $bundle.PublicApiSha256 -BuildId $expectedBuildId
        Assert-DvSessionBudget -Stage 'verified artifacts SUCCESS output'
        [ordered]@{
            state = 'verified_existing_artifacts_and_provenance'
            build_id = $expectedBuildId
            input_count = $expectedInputs.Count
            public_api_sha256 = $bundle.PublicApiSha256
            artifacts = $bundle.Records
            checked_at_utc = [DateTime]::UtcNow.ToString('O')
        } | ConvertTo-Json -Depth 8
        return
    }
    finally {
        Close-DvVerifiedAssemblyBundle $bundle
        Close-DvOwnedFileRecord $manifestRecord
    }
}

if (-not $BootstrapManifest) {
    $dirty = (Invoke-TextProcess -Executable $gitPath -Arguments @('-C', $resolvedRoot, 'status', '--porcelain', '--untracked-files=all', '--',
        'build-scripts/prepare-headquarters-b0.ps1', 'client/Assets/Dvoroviki/Headquarters.meta', 'client/Assets/Dvoroviki/Headquarters') `
        -WorkingDirectory $resolvedRoot -OperationKind Git).stdout
    if (-not [string]::IsNullOrWhiteSpace($dirty)) { throw "Owned source scope must be clean before materialization: $($dirty.Trim())" }
}
elseif (@($expectedArtifacts.Values | Where-Object { $_.sha256 -ne 'BOOTSTRAP' }).Count -ne 0) {
    throw 'BootstrapManifest is disabled after artifact pins are frozen.'
}

$runId = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffffffZ') + '-' + $PID
$resolvedLogs = if ($LogDirectory) { Assert-PathWithin -Path $LogDirectory -Parent $reportRoot -Label 'LogDirectory' } else { Join-Path $reportRoot "verification\materialize-$runId" }
if ([IO.Directory]::Exists($resolvedLogs) -or [IO.File]::Exists($resolvedLogs)) {
    throw "LogDirectory must be a fresh non-existing owned path: $resolvedLogs"
}
$logsLease = Enter-DvOwnedDirectoryLease -AnchorRoot $reportRoot -Directory $resolvedLogs -Create
$workRoot = Join-Path $reportRoot "work\$runId"
if ([IO.Directory]::Exists($workRoot) -or [IO.File]::Exists($workRoot)) {
    throw "Work root already exists: $workRoot"
}
$workLease = Enter-DvOwnedDirectoryLease -AnchorRoot $reportRoot -Directory $workRoot -Create

$inputPins = @()
$buildRoots = @()
for ($buildNumber = 1; $buildNumber -le 2; $buildNumber++) {
    $buildRoot = Join-Path $workRoot "build-$buildNumber"
    $source = Join-Path $buildRoot 'source'
    $sourceLease = Enter-DvOwnedDirectoryLease -AnchorRoot $workRoot -Directory $source -Create
    $ownedBuildLeases.Add($sourceLease)
    $buildRoots += $buildRoot
    $currentPins = @()
    foreach ($relative in $domainInputPaths) {
        $blob = Invoke-GitText -GitPath $gitPath -RepositoryRoot $resolvedRoot -Arguments @('rev-parse', "${acceptedSourceRevision}:$relative")
        if ($blob -notmatch '^[0-9a-f]{40}$') { throw "Invalid Git blob pin: $relative" }
        $destination = Join-Path $source ($relative -replace '/', [IO.Path]::DirectorySeparatorChar)
        $destinationLease = Enter-DvOwnedDirectoryLease -AnchorRoot $source -Directory (Split-Path -Parent $destination) -Create
        $ownedBuildLeases.Add($destinationLease)
        $fileRecord = Write-GitBlob -GitPath $gitPath -RepositoryRoot $resolvedRoot -Blob $blob `
            -Destination $destination -DestinationLease $destinationLease
        $ownedInputRecords.Add($fileRecord)
        $record = [ordered]@{
            path = $relative
            git_blob = $blob
            size_bytes = $fileRecord.Size
            sha256 = $fileRecord.Sha256
        }
        $currentPins += $record
    }
    if ($buildNumber -eq 1) { $inputPins = $currentPins }
    else {
        if (($currentPins | ConvertTo-Json -Depth 5 -Compress) -ne ($inputPins | ConvertTo-Json -Depth 5 -Compress)) {
            throw 'The two clean extractions do not have identical input pins.'
        }
    }
    $domainRoot = Join-Path $source 'domain'
    $project = Join-Path $domainRoot 'Headquarters\Headquarters.csproj'
    $nuget = Join-Path $domainRoot 'NuGet.Config'
    $packages = Join-Path $buildRoot '.nuget\packages'
    $temporaryRoot = Join-Path $buildRoot 'temp'
    $cliHome = Join-Path $buildRoot 'cli-home'
    foreach ($ownedDirectory in @($packages, $temporaryRoot, $cliHome)) {
        $directoryLease = Enter-DvOwnedDirectoryLease -AnchorRoot $workRoot -Directory $ownedDirectory -Create
        $ownedBuildLeases.Add($directoryLease)
    }
    $programFilesX86 = Join-Path $buildRoot 'virtual-program-files-x86'
    $programFiles = Join-Path $buildRoot 'virtual-program-files'
    $appData = Join-Path $buildRoot 'virtual-appdata'
    $localAppData = Join-Path $buildRoot 'virtual-localappdata'
    foreach ($virtualRoot in @($programFilesX86, $programFiles, $appData, $localAppData)) {
        $creationLease = Enter-DvOwnedDirectoryLease -AnchorRoot $workRoot -Directory $virtualRoot -Create
        Exit-DvOwnedDirectoryLease $creationLease
        $emptyLease = Enter-DvOwnedDirectoryLease -AnchorRoot $workRoot -Directory $virtualRoot
        $ownedBuildLeases.Add($emptyLease)
        if (@(Get-ChildItem -LiteralPath $virtualRoot -Force).Count -ne 0 -or
            (Test-Path -LiteralPath (Join-Path $virtualRoot 'NuGetDefaults.Config')) -or
            (Test-Path -LiteralPath (Join-Path $virtualRoot 'NuGet.Config')) -or
            (Test-Path -LiteralPath (Join-Path $virtualRoot 'NuGet\Config\NuGetDefaults.Config')) -or
            (Test-Path -LiteralPath (Join-Path $virtualRoot 'NuGet\NuGet.Config'))) {
            throw "Virtual environment root is not an empty configuration-free directory: $virtualRoot"
        }
    }
    foreach ($projectDirectory in @('Headquarters', 'Progression')) {
        foreach ($relativeOutput in @('obj', 'obj\Release\netstandard2.1', 'bin', 'bin\Release\netstandard2.1')) {
            $outputLease = Enter-DvOwnedDirectoryLease -AnchorRoot $workRoot `
                -Directory (Join-Path $domainRoot "$projectDirectory\$relativeOutput") -Create
            $ownedBuildLeases.Add($outputLease)
        }
    }
    $buildEnvironment = Get-DvIsolatedBuildEnvironment -DotnetPath $dotnetPath -BuildRoot $buildRoot `
        -Packages $packages -TemporaryRoot $temporaryRoot -CliHome $cliHome `
        -ProgramFilesX86 $programFilesX86 -ProgramFiles $programFiles `
        -AppData $appData -LocalAppData $localAppData
    $restoreArguments = @(
        'restore', $project, '--configfile', $nuget, '--packages', $packages,
        '-noAutoResponse', '-p:UseSharedCompilation=false', '-m:1', '-nr:false',
        '/p:ImportDirectoryBuildProps=false', '/p:ImportDirectoryBuildTargets=false',
        '/p:CustomBeforeMicrosoftCommonProps=', '/p:CustomAfterMicrosoftCommonProps=',
        '/p:CustomBeforeMicrosoftCommonTargets=', '/p:CustomAfterMicrosoftCommonTargets=',
        '/p:RestoreNoCache=true', '/p:RestoreSources='
    )
    Assert-DvTreeContainsNoReparsePoints -Root $buildRoot
    $restore = Invoke-TextProcess -Executable $dotnetPath -WorkingDirectory $domainRoot -Arguments @(
        $restoreArguments
    ) -EnvironmentVariables $buildEnvironment -ClearEnvironment -OperationKind Restore -AllowFailure
    Write-DvOwnedNewText -DirectoryLease $logsLease -Path (Join-Path $resolvedLogs "0$buildNumber-restore.stdout.log") `
        -Text $restore.stdout
    Write-DvOwnedNewText -DirectoryLease $logsLease -Path (Join-Path $resolvedLogs "0$buildNumber-restore.stderr.log") `
        -Text $restore.stderr
    Write-DvOwnedNewText -DirectoryLease $logsLease -Path (Join-Path $resolvedLogs "0$buildNumber-restore.meta.json") -Text (
        ([ordered]@{ command = 'dotnet restore'; exit_code = $restore.exit_code; build = $buildNumber } |
            ConvertTo-Json) + "`n")
    if ($restore.exit_code -ne 0) { throw "Pinned restore failed for clean build $buildNumber." }
    Assert-DvTreeContainsNoReparsePoints -Root $buildRoot
    $buildArguments = @(
        'build', $project, '-c', 'Release', '--no-restore', '-noAutoResponse',
        '-p:UseSharedCompilation=false', '-m:1', '-nr:false',
        '/p:ImportDirectoryBuildProps=false', '/p:ImportDirectoryBuildTargets=false',
        '/p:CustomBeforeMicrosoftCommonProps=', '/p:CustomAfterMicrosoftCommonProps=',
        '/p:CustomBeforeMicrosoftCommonTargets=', '/p:CustomAfterMicrosoftCommonTargets=',
        "/p:SourceRevisionId=$acceptedSourceRevision", '/p:ContinuousIntegrationBuild=true',
        '/p:Deterministic=true', '/p:DeterministicSourcePaths=true',
        '/p:EnableSourceControlManagerQueries=false', '/p:EmbedUntrackedSources=false', '/p:EmbedAllSources=false',
        '/p:DebugType=portable', '/p:DebugSymbols=true',
        "/p:PathMap=$source=/_/"
    )
    $build = Invoke-TextProcess -Executable $dotnetPath -WorkingDirectory $domainRoot -Arguments @(
        $buildArguments
    ) -EnvironmentVariables $buildEnvironment -ClearEnvironment -OperationKind Build -AllowFailure
    Write-DvOwnedNewText -DirectoryLease $logsLease -Path (Join-Path $resolvedLogs "0$buildNumber-build.stdout.log") `
        -Text $build.stdout
    Write-DvOwnedNewText -DirectoryLease $logsLease -Path (Join-Path $resolvedLogs "0$buildNumber-build.stderr.log") `
        -Text $build.stderr
    Write-DvOwnedNewText -DirectoryLease $logsLease -Path (Join-Path $resolvedLogs "0$buildNumber-build.meta.json") -Text (
        ([ordered]@{ command = 'dotnet build'; exit_code = $build.exit_code; build = $buildNumber } |
            ConvertTo-Json) + "`n")
    if ($build.exit_code -ne 0) { throw "Pinned Release build failed for clean build $buildNumber." }
    Assert-DvTreeContainsNoReparsePoints -Root $buildRoot
}

$builtArtifacts = @()
foreach ($name in $artifactNames) {
    $projectName = if ($name.StartsWith('Headquarters', [StringComparison]::Ordinal)) { 'Headquarters' } else { 'Progression' }
    $first = Join-Path $buildRoots[0] "source\domain\$projectName\bin\Release\netstandard2.1\$name"
    $second = Join-Path $buildRoots[1] "source\domain\$projectName\bin\Release\netstandard2.1\$name"
    $firstLease = Enter-DvOwnedDirectoryLease -AnchorRoot $workRoot -Directory (Split-Path -Parent $first)
    $secondLease = Enter-DvOwnedDirectoryLease -AnchorRoot $workRoot -Directory (Split-Path -Parent $second)
    $ownedBuildLeases.Add($firstLease); $ownedBuildLeases.Add($secondLease)
    $firstRecord = Get-DvOwnedFileRecord -DirectoryLease $firstLease -Path $first
    $secondRecord = Get-DvOwnedFileRecord -DirectoryLease $secondLease -Path $second
    $ownedArtifactRecords.Add($firstRecord); $ownedArtifactRecords.Add($secondRecord)
    if ($firstRecord.Sha256 -ne $secondRecord.Sha256 -or $firstRecord.Size -ne $secondRecord.Size) {
        throw "Reproducibility mismatch between clean builds: $name"
    }
    $builtArtifacts += [ordered]@{
        relative_path = "client/Assets/Dvoroviki/Headquarters/Model/$name"
        size_bytes = $firstRecord.Size
        sha256 = $firstRecord.Sha256
        source_path = $first
        source_record = $firstRecord
    }
}

$firstHq = Join-Path $buildRoots[0] 'source\domain\Headquarters\bin\Release\netstandard2.1\Headquarters.dll'
$firstProgression = Join-Path $buildRoots[0] 'source\domain\Progression\bin\Release\netstandard2.1\Progression.dll'
$progressionAssembly = [Reflection.Assembly]::LoadFrom($firstProgression)
$headquartersAssembly = [Reflection.Assembly]::LoadFrom($firstHq)
$headquartersReferences = @($headquartersAssembly.GetReferencedAssemblies() | ForEach-Object Name | Sort-Object)
$progressionReferences = @($progressionAssembly.GetReferencedAssemblies() | ForEach-Object Name | Sort-Object)
if ($headquartersAssembly.GetName().Name -ne 'Headquarters' -or $progressionAssembly.GetName().Name -ne 'Progression' -or
    -not ($headquartersReferences -contains 'Progression') -or
    @($headquartersReferences | Where-Object { $_ -like 'UnityEngine*' }).Count -ne 0 -or
    @($progressionReferences | Where-Object { $_ -like 'UnityEngine*' }).Count -ne 0) {
    throw 'Built assembly identity, dependency, or UnityEngine boundary is invalid.'
}
$hqProduct = (Get-Item -LiteralPath $firstHq).VersionInfo.ProductVersion
$progressionProduct = (Get-Item -LiteralPath $firstProgression).VersionInfo.ProductVersion
if ($hqProduct -ne "1.0.0+$acceptedSourceRevision" -or $progressionProduct -ne "1.0.0+$acceptedSourceRevision") {
    throw 'Built assembly ProductVersion is not bound to the accepted source revision.'
}
$api = Get-PublicApiFingerprint -HeadquartersDll $firstHq -ProgressionDll $firstProgression

$artifactManifestRecords = @($builtArtifacts | ForEach-Object {
    [ordered]@{ relative_path = $_.relative_path; size_bytes = $_.size_bytes; sha256 = $_.sha256 }
})
if (-not $BootstrapManifest) { Assert-ExpectedArtifacts -Records $artifactManifestRecords }
$buildId = Get-DvBuildId -Artifacts $artifactManifestRecords
$canonicalBuiltAt = if ($BootstrapManifest) { [DateTime]::UtcNow.ToString('O') } else {
    $trackedManifestRecord = Get-DvOwnedFileRecord -DirectoryLease $modelLease -Path $manifestPath
    $manifestReader = [IO.StreamReader]::new(
        $trackedManifestRecord.Stream, [Text.UTF8Encoding]::new($false, $true), $true, 4096, $true)
    try { $trackedManifestText = $manifestReader.ReadToEnd() }
    finally { $manifestReader.Dispose(); $trackedManifestRecord.Stream.Position = 0 }
    $trackedManifest = $trackedManifestText | ConvertFrom-Json
    $builtAtMatch = [regex]::Match($trackedManifestText,
        '"canonical_built_at_utc"\s*:\s*"([0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z)"')
    if (-not $builtAtMatch.Success) { throw 'Tracked manifest canonical build time is missing or malformed.' }
    $builtAtMatch.Groups[1].Value
}
$manifest = [ordered]@{
    schema_version = 1
    state = 'source_materialized_editor_not_run'
    build_id = $buildId
    canonical_built_at_utc = $canonicalBuiltAt
    source = [ordered]@{
        revision = $acceptedSourceRevision
        repository_tree = $acceptedRepositoryTree
        headquarters_tree = $headquartersTree
        progression_tree = $progressionTree
        accepted_readme_note = 'The pinned T007-A README has 25 checks; base c08c856 contains the accepted documentation-only 29-check successor and no C# substitution is used for this build.'
    }
    client_source = [ordered]@{
        revision = $b0SourceRevision
        repository_tree = $b0SourceTree
        path_count = 11
        paths = @($b0ClientBlobs.GetEnumerator() | ForEach-Object { [ordered]@{ path = $_.Key; git_blob = $_.Value } })
    }
    inputs = $inputPins
    toolchain = [ordered]@{
        lock_revision = $candidateBaseRevision
        lock_git_blob = $toolchainLockBlob
        lock_size_bytes = $toolchainLockSize
        lock_sha256 = $toolchainLockSha256
        git_version = [string]$lock.support_tools.git.version
        dotnet_sdk = $requiredSdk
        target_framework = 'netstandard2.1'
        configuration = 'Release'
        restore = $restoreContract
        build = $buildContract
        auto_response_files = 'disabled'
        ambient_directory_build_imports = 'disabled'
        environment_mode = 'clear_then_allowlist'
        virtual_program_files = 'two_owned_empty_roots_per_build'
        virtual_app_data = 'two_distinct_owned_empty_roots_per_build'
        unsupported_skip_first_time_experience_present = $false
        supported_first_use_suppression = [ordered]@{
            DOTNET_NOLOGO = '1'
            DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
            DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
        }
        environment_allowlist = $isolatedEnvironmentKeys
        clean_build_count = 2
    }
    assembly_identity = [ordered]@{
        headquarters = [ordered]@{
            name = $headquartersAssembly.GetName().Name
            version = $headquartersAssembly.GetName().Version.ToString()
            product_version = $hqProduct
            references = $headquartersReferences
            public_api_sha256 = $api.sha256
        }
        progression = [ordered]@{
            name = $progressionAssembly.GetName().Name
            version = $progressionAssembly.GetName().Version.ToString()
            product_version = $progressionProduct
            references = $progressionReferences
        }
    }
    artifacts = $artifactManifestRecords
    proof = [ordered]@{
        source_build_reproducible = $true
        Unity_Editor_import_compiled = $false
        Unity_Editor_importer_confirmed = $false
        Android_emulator = 'NOT_RUN'
        physical_Android = 'OUT_OF_SCOPE'
        full_T007_P1 = 'NOT_ACCEPTED'
    }
}

if ($BootstrapManifest) {
    throw 'BootstrapManifest is permanently disabled after the frozen artifact pins were created.'
}
else {
    Assert-Manifest -Manifest $trackedManifest -Inputs $inputPins -Artifacts $artifactManifestRecords `
        -PublicApiSha $api.sha256 -BuildId $buildId
    $existing = @($artifactNames | Where-Object {
        try {
            $attributes = [IO.File]::GetAttributes((Join-Path $modelRoot $_))
            if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                ($attributes -band [IO.FileAttributes]::Directory) -ne 0) {
                throw "Existing derived artifact is a reparse point or directory: $_"
            }
            return $true
        }
        catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException] { return $false }
    })
    if ($existing.Count -gt 0) {
        if ($existing.Count -ne $artifactNames.Count) { throw 'Existing derived bundle is partial; remove only owned derived files and rematerialize.' }
        $finalBundle = Get-DvVerifiedAssemblyBundle -ModelLease $modelLease
    }
}

if ($null -eq $finalBundle) {
    Assert-DvSessionBudget -Stage 'artifact bundle promotion'
    foreach ($artifact in $builtArtifacts) {
        Copy-DvOwnedNewFile -DirectoryLease $modelLease `
            -Path (Join-Path $modelRoot ([IO.Path]::GetFileName($artifact.relative_path))) `
            -SourceRecord $artifact.source_record
    }
    $finalBundle = Get-DvVerifiedAssemblyBundle -ModelLease $modelLease
}
$finalRecords = $finalBundle.Records
Assert-DvSessionBudget -Stage 'SUCCESS summary'
$summary = [ordered]@{
    state = if ($BootstrapManifest) { 'bootstrap_manifest_written_pins_pending' } else { 'materialized_source_only_editor_not_run' }
    build_id = $buildId
    source_revision = $acceptedSourceRevision
    client_source_revision = $b0SourceRevision
    input_count = $inputPins.Count
    artifact_count = $finalRecords.Count
    artifacts = $finalRecords
    public_api_sha256 = $api.sha256
    clean_builds_match = $true
    Unity_Editor = 'NOT_RUN'
    Android_emulator = 'NOT_RUN'
    log_directory = $resolvedLogs
    work_root = $workRoot
    checked_at_utc = [DateTime]::UtcNow.ToString('O')
}
Write-DvOwnedNewText -DirectoryLease $logsLease -Path (Join-Path $resolvedLogs 'materializer-summary.json') -Text (
    ($summary | ConvertTo-Json -Depth 10) + "`n")
Assert-DvSessionBudget -Stage 'SUCCESS output'
$summary | ConvertTo-Json -Depth 10
}
finally {
    Close-DvVerifiedAssemblyBundle $finalBundle
    Close-DvOwnedFileRecord $trackedManifestRecord
    Close-DvOwnedFileRecord $dotnetRecord
    Close-DvOwnedFileRecord $gitRecord
    Close-DvOwnedFileRecord $lockRecord
    foreach ($record in $ownedArtifactRecords) { Close-DvOwnedFileRecord $record }
    foreach ($record in $ownedInputRecords) { Close-DvOwnedFileRecord $record }
    for ($index = $ownedBuildLeases.Count - 1; $index -ge 0; $index--) {
        Exit-DvOwnedDirectoryLease $ownedBuildLeases[$index]
    }
    Exit-DvOwnedDirectoryLease $workLease
    Exit-DvOwnedDirectoryLease $logsLease
    Exit-DvOwnedDirectoryLease $dotnetDirectoryLease
    Exit-DvOwnedDirectoryLease $gitDirectoryLease
    Exit-DvOwnedDirectoryLease $reportLease
    Exit-DvOwnedDirectoryLease $modelLease
    Exit-DvOwnedDirectoryLease $sourceRootLease
}
