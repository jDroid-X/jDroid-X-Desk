param(
    [ValidateSet('Bump', 'Sync')]
    [string]$Mode = 'Sync',
    [string]$TargetExe = '',
    [string]$Description = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($TargetExe)) {
    $TargetExe = Join-Path $root 'jDroid-X-Desk.exe'
}

$assemblyInfoPath = Join-Path $root 'Native\AssemblyInfo.cs'
$versionJsonPath  = Join-Path $root 'version.json'

if (-not (Test-Path $assemblyInfoPath)) {
    throw "AssemblyInfo.cs not found at $assemblyInfoPath"
}
if (-not (Test-Path $versionJsonPath)) {
    throw "version.json not found at $versionJsonPath"
}

$asmText = Get-Content -Path $assemblyInfoPath -Raw -Encoding UTF8
$verMatch = [regex]::Match($asmText, '\[assembly:\s*AssemblyVersion\("(\d+)\.(\d+)\.(\d+)\.(\d+)"\)\]')
if (-not $verMatch.Success) {
    throw "Could not parse AssemblyVersion from $assemblyInfoPath"
}

$major = [int]$verMatch.Groups[1].Value
$minor = [int]$verMatch.Groups[2].Value
$build = [int]$verMatch.Groups[3].Value
$rev   = [int]$verMatch.Groups[4].Value
$currentVer = "$major.$minor.$build.$rev"
$todayUtc = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')

if ($Mode -eq 'Bump') {
    $nextRev = $rev + 1
    $nextVer = "$major.$minor.$build.$nextRev"

    $updatedAsm = [regex]::Replace($asmText, '(\[assembly:\s*AssemblyVersion\(")[^"]+("\)\])', "`${1}$nextVer`${2}")
    $updatedAsm = [regex]::Replace($updatedAsm, '(\[assembly:\s*AssemblyFileVersion\(")[^"]+("\)\])', "`${1}$nextVer`${2}")
    [System.IO.File]::WriteAllText($assemblyInfoPath, $updatedAsm, (New-Object System.Text.UTF8Encoding($false)))

    $manifest = Get-Content -Path $versionJsonPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $manifest.version = $nextVer
    $manifest.releaseDate = $todayUtc
    if (-not [string]::IsNullOrWhiteSpace($Description)) {
        $manifest.description = $Description
    }
    $outJson = $manifest | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($versionJsonPath, $outJson, (New-Object System.Text.UTF8Encoding($false)))

    Write-Output "[VERSION] Bumped $currentVer -> $nextVer ($todayUtc)"
    exit 0
}

if (-not (Test-Path $TargetExe)) {
    throw "Target EXE not found at $TargetExe"
}

$fi = Get-Item -Path $TargetExe
$hash = (Get-FileHash -Path $TargetExe -Algorithm SHA256).Hash.ToLowerInvariant()

$manifest = Get-Content -Path $versionJsonPath -Raw -Encoding UTF8 | ConvertFrom-Json
$manifest.version = $currentVer
$manifest.releaseDate = $todayUtc
$manifest.exeSize = [int64]$fi.Length
$manifest.sha256 = $hash
if (-not [string]::IsNullOrWhiteSpace($Description)) {
    $manifest.description = $Description
}

$outJson = $manifest | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText($versionJsonPath, $outJson, (New-Object System.Text.UTF8Encoding($false)))

Write-Output "[VERSION] Synced version.json -> v$currentVer ($($fi.Length) bytes, sha256=$hash)"
