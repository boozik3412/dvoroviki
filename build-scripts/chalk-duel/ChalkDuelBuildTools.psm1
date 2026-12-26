Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-DvSha256 {
    [CmdletBinding()]
    param([Parameter(Mandatory=$true)][string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Invoke-DvGitText {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][string]$WorkingDirectory,
        [Parameter(Mandatory=$true)][string[]]$Arguments,
        [string]$GitPath = 'git'
    )
    $output = @(& $GitPath -C $WorkingDirectory @Arguments 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Git failed: $GitPath -C $WorkingDirectory $($Arguments -join ' '): $($output -join ' ')"
    }
    return ($output -join "`n").Trim()
}

function Get-DvPinnedGit {
    [CmdletBinding()]
    param([Parameter(Mandatory=$true)][string]$LockPath)

    if (-not (Test-Path -LiteralPath $LockPath -PathType Leaf)) {
        throw "Toolchain lock is missing: $LockPath"
    }
    $lock = Get-Content -LiteralPath $LockPath -Raw | ConvertFrom-Json
    $path = [string]$lock.support_tools.git.path
    $version = [string]$lock.support_tools.git.version
    if ([string]::IsNullOrWhiteSpace($path) -or [string]::IsNullOrWhiteSpace($version)) {
        throw 'Toolchain lock does not pin the Git executable and version.'
    }
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Pinned Git executable is missing: $path"
    }
    $actual = @(& $path --version 2>&1)
    if ($LASTEXITCODE -ne 0 -or ($actual -join "`n").Trim() -ne "git version $version") {
        throw "Pinned Git version mismatch: expected git version $version, actual $($actual -join ' ')"
    }
    return (Resolve-Path -LiteralPath $path).Path
}

function Get-DvCanonicalPath {
    [CmdletBinding()]
    param([Parameter(Mandatory=$true)][string]$Path)
    return [IO.Path]::GetFullPath($Path).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
}

function Assert-DvRelativePath {
    [CmdletBinding()]
    param([Parameter(Mandatory=$true)][string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path) -or $Path -match '^[\\/]' -or $Path -match '^[A-Za-z]:') {
        throw "Input path must be repository-relative: $Path"
    }
    $normalized = $Path.Replace('\\', '/')
    foreach ($segment in $normalized.Split('/')) {
        if ($segment -eq '' -or $segment -eq '.' -or $segment -eq '..') {
            throw "Input path is not canonical: $Path"
        }
    }
    return $normalized
}

function Get-DvGitInputManifest {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][string]$RepositoryRoot,
        [Parameter(Mandatory=$true)][string]$Revision,
        [Parameter(Mandatory=$true)][string[]]$InputRoots,
        [Parameter(Mandatory=$true)][string]$GitPath
    )
    $treeText = Invoke-DvGitText -WorkingDirectory $RepositoryRoot -GitPath $GitPath -Arguments (
        @('ls-tree','-r','--full-tree',$Revision,'--') + $InputRoots)
    $inputs = @()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($line in @($treeText -split "`n")) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^[0-9]+\s+blob\s+([0-9a-f]{40})\t(.+)$') {
            throw "Unexpected git ls-tree row: $line"
        }
        $relative = Assert-DvRelativePath -Path $Matches[2]
        if (-not $seen.Add($relative)) { throw "Duplicate Git manifest input: $relative" }
        $inputs += [pscustomobject]@{
            path = $relative
            git_blob = $Matches[1]
            sha256 = Get-DvGitBlobSha256 -RepositoryRoot $RepositoryRoot -Revision $Revision -RelativePath $relative -GitPath $GitPath
        }
    }
    if ($inputs.Count -eq 0) { throw 'Git source input manifest is empty.' }
    return @($inputs | Sort-Object path)
}

function Get-DvGitBlobSha256 {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][string]$RepositoryRoot,
        [Parameter(Mandatory=$true)][string]$Revision,
        [Parameter(Mandatory=$true)][string]$RelativePath,
        [Parameter(Mandatory=$true)][string]$GitPath
    )
    $relative = Assert-DvRelativePath -Path $RelativePath
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $GitPath
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.ArgumentList.Add('-C')
    $startInfo.ArgumentList.Add($RepositoryRoot)
    $startInfo.ArgumentList.Add('cat-file')
    $startInfo.ArgumentList.Add('blob')
    $startInfo.ArgumentList.Add("${Revision}:${relative}")
    $process = [Diagnostics.Process]::Start($startInfo)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = $sha.ComputeHash($process.StandardOutput.BaseStream) }
        finally { $sha.Dispose() }
        $stderr = $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "Git blob read failed for ${relative}: $stderr" }
        return [Convert]::ToHexString($hash).ToLowerInvariant()
    }
    finally { $process.Dispose() }
}

function Copy-DvGitBlobToFile {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][string]$RepositoryRoot,
        [Parameter(Mandatory=$true)][string]$Revision,
        [Parameter(Mandatory=$true)][string]$RelativePath,
        [Parameter(Mandatory=$true)][string]$GitPath,
        [Parameter(Mandatory=$true)][string]$DestinationPath
    )
    $relative = Assert-DvRelativePath -Path $RelativePath
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $GitPath
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    foreach ($argument in @('-C',$RepositoryRoot,'cat-file','blob',"${Revision}:${relative}")) { $startInfo.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($startInfo)
    try {
        New-Item -ItemType Directory -Path (Split-Path -Parent $DestinationPath) -Force | Out-Null
        $target = [IO.File]::Open($DestinationPath, [IO.FileMode]::Create, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $process.StandardOutput.BaseStream.CopyTo($target) }
        finally { $target.Dispose() }
        $stderr = $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "Git blob copy failed for ${relative}: $stderr" }
    }
    finally { $process.Dispose() }
}

function Get-DvFilesUnderRoots {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][string]$SourceRoot,
        [Parameter(Mandatory=$true)][string[]]$InputRoots
    )
    $canonicalRoot = Get-DvCanonicalPath -Path $SourceRoot
    $prefix = $canonicalRoot + [IO.Path]::DirectorySeparatorChar
    $files = [Collections.Generic.List[string]]::new()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($inputRoot in $InputRoots) {
        $relativeRoot = Assert-DvRelativePath -Path $inputRoot
        $candidate = [IO.Path]::GetFullPath((Join-Path $canonicalRoot ($relativeRoot -replace '/', [IO.Path]::DirectorySeparatorChar)))
        if (-not $candidate.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Input root escapes source root: $relativeRoot"
        }
        if (-not (Test-Path -LiteralPath $candidate)) { throw "Expected input root is missing: $relativeRoot" }
        $items = if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            @(Get-Item -LiteralPath $candidate)
        }
        else {
            @(Get-ChildItem -LiteralPath $candidate -File -Recurse -Force)
        }
        foreach ($item in $items) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse-point input is not allowed: $($item.FullName)"
            }
            $full = [IO.Path]::GetFullPath($item.FullName)
            if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Input file escapes source root: $full"
            }
            $relative = $full.Substring($prefix.Length).Replace([IO.Path]::DirectorySeparatorChar, '/')
            if ($seen.Add($relative)) { $files.Add($relative) }
        }
    }
    return @($files | Sort-Object)
}

function Assert-DvFreshFile {
    param(
        [Parameter(Mandatory=$true)][string]$Path,
        [Parameter(Mandatory=$true)][DateTime]$StartedAtUtc,
        [Parameter(Mandatory=$true)][string]$Label
    )
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "$Label is missing: $Path"
    }
    if ((Get-Item -LiteralPath $Path).LastWriteTimeUtc -lt $StartedAtUtc) {
        throw "$Label is not fresh: $Path"
    }
}

function Get-DvUnityCaseCounts {
    param(
        [Parameter(Mandatory=$true)][object[]]$Cases,
        [Parameter(Mandatory=$true)][string]$Label
    )
    $passed = 0
    $failed = 0
    $skipped = 0
    $inconclusive = 0
    foreach ($case in $Cases) {
        switch -Regex ([string]$case.result) {
            '^Passed$' { $passed++; break }
            '^Failed' { $failed++; break }
            '^Skipped$' { $skipped++; break }
            '^Inconclusive$' { $inconclusive++; break }
            default { throw "$Label contains a test-case with unsupported result: $($case.result)" }
        }
    }
    return [pscustomobject]@{
        Total = $Cases.Count
        Passed = $passed
        Failed = $failed
        Skipped = $skipped
        Inconclusive = $inconclusive
    }
}

function Assert-DvUnityNodeCounts {
    param(
        [Parameter(Mandatory=$true)]$Node,
        [Parameter(Mandatory=$true)]$Counts,
        [Parameter(Mandatory=$true)][string]$Label
    )
    foreach ($name in @('Total','Passed','Failed','Skipped','Inconclusive')) {
        $attribute = $name.ToLowerInvariant()
        $declared = [int]$Node.$attribute
        $actual = [int]$Counts.$name
        if ($declared -ne $actual) {
            throw "$Label counters do not match test-case nodes: $attribute=$declared actual=$actual"
        }
    }
    $result = [string]$Node.result
    if ($Counts.Failed -gt 0 -and $result -notmatch '^Failed') {
        throw "$Label result is inconsistent with failed test cases: $result"
    }
    if ($Counts.Failed -eq 0 -and $Counts.Skipped -eq 0 -and $Counts.Inconclusive -eq 0 -and
        $Counts.Passed -eq $Counts.Total -and $result -ne 'Passed') {
        throw "$Label result is inconsistent with passing test cases: $result"
    }
}

function Read-DvUnityTestXml {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][string]$ResultsPath,
        [Parameter(Mandatory=$true)][DateTime]$StartedAtUtc,
        [Parameter(Mandatory=$true)][string]$ExpectedFixture
    )
    Assert-DvFreshFile -Path $ResultsPath -StartedAtUtc $StartedAtUtc -Label 'Unity test XML'
    try { [xml]$document = Get-Content -LiteralPath $ResultsPath -Raw }
    catch { throw "Unity test XML is invalid: $($_.Exception.Message)" }
    $run = $document.'test-run'
    if ($null -eq $run) { throw 'Unity test XML has no test-run root.' }
    $total = [int]$run.total
    $passed = [int]$run.passed
    $failed = [int]$run.failed
    $skipped = [int]$run.skipped
    $inconclusive = [int]$run.inconclusive
    if ($total -le 0) { throw 'Unity test XML must contain a nonempty test set.' }
    $fixtures = @($document.SelectNodes("//test-suite[@type='TestFixture']"))
    $matchingFixtures = @($fixtures | Where-Object { [string]$_.fullname -eq $ExpectedFixture })
    if ($matchingFixtures.Count -eq 0) {
        throw "Unity test XML does not contain expected fixture: $ExpectedFixture"
    }
    if ($matchingFixtures.Count -ne 1) {
        throw "Unity test XML contains duplicate expected fixtures: $ExpectedFixture"
    }
    $fixtureCases = @($matchingFixtures[0].SelectNodes('.//test-case'))
    if ($fixtureCases.Count -le 0) {
        throw "Unity expected fixture must contain a nonempty test-case set: $ExpectedFixture"
    }
    $fixtureCounts = Get-DvUnityCaseCounts -Cases $fixtureCases -Label 'Unity expected fixture'
    Assert-DvUnityNodeCounts -Node $matchingFixtures[0] -Counts $fixtureCounts -Label 'Unity expected fixture'
    $allCases = @($document.SelectNodes('//test-case'))
    if ($allCases.Count -le 0) { throw 'Unity test XML must contain test-case nodes.' }
    $rootCounts = Get-DvUnityCaseCounts -Cases $allCases -Label 'Unity test root'
    Assert-DvUnityNodeCounts -Node $run -Counts $rootCounts -Label 'Unity test root'
    return [pscustomobject]@{
        Total = $total
        Passed = $passed
        Failed = $failed
        Skipped = $skipped
        Inconclusive = $inconclusive
        Result = [string]$run.result
        Fixture = $ExpectedFixture
        FixtureTotal = $fixtureCounts.Total
        FixturePassed = $fixtureCounts.Passed
        FixtureFailed = $fixtureCounts.Failed
        FixtureSkipped = $fixtureCounts.Skipped
        FixtureInconclusive = $fixtureCounts.Inconclusive
    }
}

function Assert-DvUnityOutcome {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)][ValidateSet('CompilationFailure','TestFailure','Pass')][string]$ExpectedOutcome,
        [Parameter(Mandatory=$true)][int]$ProcessExitCode,
        [Parameter(Mandatory=$true)][DateTime]$StartedAtUtc,
        [Parameter(Mandatory=$true)][string]$ResultsPath,
        [Parameter(Mandatory=$true)][string]$LogPath,
        [Parameter(Mandatory=$true)][string]$ExpectedFixture,
        [string]$RequiredLogPattern = ''
    )
    Assert-DvFreshFile -Path $LogPath -StartedAtUtc $StartedAtUtc -Label 'Unity log'
    $log = Get-Content -LiteralPath $LogPath -Raw
    $licensePatterns = @(
        'No valid Unity Editor license found',
        'License is not active',
        'License has expired',
        'Failed to activate/update license'
    )
    foreach ($pattern in $licensePatterns) {
        if ($log -match [regex]::Escape($pattern)) { throw "Unity license failure cannot satisfy expected RED: $pattern" }
    }

    if ($ExpectedOutcome -eq 'CompilationFailure') {
        if ($ProcessExitCode -eq 0) { throw 'CompilationFailure requires a nonzero process exit.' }
        if ([string]::IsNullOrWhiteSpace($RequiredLogPattern)) { throw 'CompilationFailure requires a log pattern.' }
        if ($log -notmatch $RequiredLogPattern) { throw "Unity log does not contain required compilation marker: $RequiredLogPattern" }
        return [pscustomobject]@{
            Outcome = 'CompilationFailure'
            ExitCode = $ProcessExitCode
            Total = 0
            Passed = 0
            Failed = 0
            Skipped = 0
            Fixture = $ExpectedFixture
        }
    }

    $result = Read-DvUnityTestXml -ResultsPath $ResultsPath -StartedAtUtc $StartedAtUtc -ExpectedFixture $ExpectedFixture
    if ($ExpectedOutcome -eq 'TestFailure') {
        if ($ProcessExitCode -eq 0) { throw 'TestFailure requires a nonzero process exit.' }
        if ($result.Failed -le 0) { throw 'TestFailure requires failed>0.' }
        if ($result.FixtureFailed -le 0) { throw 'TestFailure requires expected fixture failed>0.' }
        if ($result.Skipped -ne 0) { throw 'TestFailure requires skipped=0.' }
        if ($result.FixtureSkipped -ne 0) { throw 'TestFailure requires expected fixture skipped=0.' }
    }
    else {
        if ($ProcessExitCode -ne 0) { throw "Pass requires process exit 0, actual $ProcessExitCode." }
        if ($result.Failed -ne 0) { throw "Pass requires failed=0, actual $($result.Failed)." }
        if ($result.Skipped -ne 0) { throw "Pass requires skipped=0, actual $($result.Skipped)." }
        if ($result.Inconclusive -ne 0) { throw "Pass requires inconclusive=0, actual $($result.Inconclusive)." }
        if ($result.Passed -ne $result.Total) { throw "Pass requires passed=total, actual $($result.Passed)/$($result.Total)." }
    }
    return [pscustomobject]@{
        Outcome = $ExpectedOutcome
        ExitCode = $ProcessExitCode
        Total = $result.Total
        Passed = $result.Passed
        Failed = $result.Failed
        Skipped = $result.Skipped
        Inconclusive = $result.Inconclusive
        Result = $result.Result
        Fixture = $ExpectedFixture
        FixtureTotal = $result.FixtureTotal
        FixturePassed = $result.FixturePassed
        FixtureFailed = $result.FixtureFailed
        FixtureSkipped = $result.FixtureSkipped
        FixtureInconclusive = $result.FixtureInconclusive
    }
}

Export-ModuleMember -Function Get-DvSha256, Invoke-DvGitText, Get-DvPinnedGit, Get-DvCanonicalPath, Assert-DvRelativePath, Get-DvGitInputManifest, Get-DvGitBlobSha256, Copy-DvGitBlobToFile, Get-DvFilesUnderRoots, Read-DvUnityTestXml, Assert-DvUnityOutcome
