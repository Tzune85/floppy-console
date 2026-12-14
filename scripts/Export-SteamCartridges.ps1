#requires -Version 5.1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$outputRoot = Join-Path (Split-Path -Parent $PSScriptRoot) 'cartridges'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$libraries = @{}

function ConvertFrom-VdfString([string]$Value) {
    return $Value.Replace('\\', '\').Replace('\"', '"')
}

function Get-VdfValue([string]$Text, [string]$Key) {
    $pattern = '(?m)^\s*"' + [regex]::Escape($Key) + '"\s+"((?:\\.|[^"\\])*)"'
    $match = [regex]::Match($Text, $pattern)
    if ($match.Success) { return (ConvertFrom-VdfString $match.Groups[1].Value) }
}

function Add-Library([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return }
    try {
        $path = [IO.Path]::GetFullPath($Path.Trim().Trim('"'))
        if ((Split-Path -Leaf $path) -ne 'steamapps') { $path = Join-Path $path 'steamapps' }
        $root = [IO.Path]::GetPathRoot($path)
        if ([IO.DriveInfo]::new($root).DriveType -ne [IO.DriveType]::Fixed) { return }
        if (Test-Path -LiteralPath $path -PathType Container) {
            $libraries[$path.TrimEnd('\')] = $true
        }
    } catch { Write-Warning "Cannot access library: $Path" }
}

$steamRoots = @()
foreach ($key in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam')) {
    $entry = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
    if ($entry) { $steamRoots += @($entry.SteamPath, $entry.InstallPath) }
}
foreach ($variable in @('ProgramFiles', 'ProgramFiles(x86)')) {
    $programFiles = [Environment]::GetEnvironmentVariable($variable)
    if ($programFiles) { $steamRoots += (Join-Path $programFiles 'Steam') }
}
foreach ($steam in ($steamRoots | Where-Object { $_ } | Sort-Object -Unique)) {
    Add-Library $steam
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if (Test-Path -LiteralPath $vdf -PathType Leaf) {
        try {
            $text = [IO.File]::ReadAllText($vdf)
            foreach ($m in [regex]::Matches($text, '(?m)^\s*"path"\s+"((?:\\.|[^"\\])*)"')) {
                Add-Library (ConvertFrom-VdfString $m.Groups[1].Value)
            }
            foreach ($m in [regex]::Matches($text, '(?m)^\s*"\d+"\s+"([A-Za-z]:[\\/](?:\\.|[^"\\])*)"')) {
                Add-Library (ConvertFrom-VdfString $m.Groups[1].Value)
            }
        } catch { Write-Warning "Cannot read $vdf" }
    }
}

Write-Host 'FLOPPY CONSOLE - Steam cartridge generator' -ForegroundColor Cyan
Write-Host 'Steam libraries are discovered automatically; no full-drive scan is needed.'
do {
    $extra = Read-Host 'Add another local Steam library path (Enter to continue)'
    if ($extra) { Add-Library $extra }
} while ($extra)

$choices = @($libraries.Keys | Sort-Object)
if ($choices.Count -eq 0) { Write-Warning 'No Steam libraries found.'; return }

for ($i = 0; $i -lt $choices.Count; $i++) {
    Write-Host ('[{0}] {1}' -f ($i + 1), $choices[$i])
}
do {
    $answer = (Read-Host 'Select libraries by number (e.g. 1,3), Enter for all, Q to cancel').Trim()
    if ($answer -ieq 'q') { return }
    $selected = @()
    $valid = $true
    if ($answer -eq '') { $selected = $choices }
    else {
        foreach ($part in ($answer -split ',')) {
            $index = 0
            if (-not [int]::TryParse($part.Trim(), [ref]$index) -or $index -lt 1 -or $index -gt $choices.Count) {
                $valid = $false
                break
            }
            $selected += $choices[$index - 1]
        }
    }
    if (-not $valid) { Write-Warning 'Invalid selection. Try again.' }
} until ($valid)

$apps = @{}
foreach ($library in ($selected | Sort-Object -Unique)) {
    foreach ($file in (Get-ChildItem -LiteralPath $library -Filter 'appmanifest_*.acf' -File -ErrorAction Continue)) {
        try {
            $text = [IO.File]::ReadAllText($file.FullName)
            $title = Get-VdfValue $text 'name'
            $id = [uint32]0
            $flags = [uint32]0
            $installDir = Get-VdfValue $text 'installdir'
            if (-not [uint32]::TryParse((Get-VdfValue $text 'appid'), [ref]$id) -or $id -eq 0) { continue }
            if ($file.Name -ne "appmanifest_$id.acf") { continue }
            if (-not [uint32]::TryParse((Get-VdfValue $text 'StateFlags'), [ref]$flags) -or ($flags -band 4) -eq 0) { continue }
            if ([string]::IsNullOrWhiteSpace($title) -or $title.Length -gt 100) { continue }
            if ([string]::IsNullOrWhiteSpace($installDir) -or $installDir -match '[\\/:]' -or $installDir -in @('.', '..')) { continue }
            if (-not (Test-Path -LiteralPath (Join-Path (Join-Path $library 'common') $installDir) -PathType Container)) { continue }
            $apps[$id] = [ordered]@{ version = 1; title = $title; platform = 'steam'; appId = $id }
        } catch { Write-Warning "Skipping unreadable manifest: $($file.Name)" }
    }
}

if ($apps.Count -eq 0) { Write-Warning 'No installed Steam apps found in the selected libraries.'; return }
[void][IO.Directory]::CreateDirectory($outputRoot)
$created = 0
$skipped = 0
$failed = 0
foreach ($app in ($apps.Values | Sort-Object { $_.title })) {
    $name = ($app.title -replace '[<>:"/\\|?*\x00-\x1f]', '_').Trim(' ', '.')
    if ($name.Length -gt 60) { $name = $name.Substring(0, 60).TrimEnd(' ', '.') }
    if (-not $name) { $name = 'Game' }
    $folder = Join-Path $outputRoot ('{0} [{1}]' -f $name, $app.appId)
    $target = Join-Path $folder 'cartridge.json'
    if (Test-Path -LiteralPath $target) {
        Write-Host "SKIP $($app.title) (already exported)"
        $skipped++
        continue
    }
    try {
        $json = ($app | ConvertTo-Json -Compress)
        if ($utf8.GetByteCount($json) -gt 4096) { throw 'Manifest exceeds 4 KiB.' }
        [void][IO.Directory]::CreateDirectory($folder)
        $stream = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        try {
            $bytes = $utf8.GetBytes($json)
            $stream.Write($bytes, 0, $bytes.Length)
        } finally { $stream.Dispose() }
        Write-Host "OK   $($app.title)" -ForegroundColor Green
        $created++
    } catch {
        Write-Warning "Cannot export $($app.title): $_"
        $failed++
    }
}
Write-Host ""
Write-Host "Created: $created | Existing: $skipped | Failed: $failed"
Write-Host "Output: $outputRoot"
Write-Host 'Copy one cartridge.json to the root of each floppy. No floppy has been written.'
Write-Host 'Steam app manifests may include tools, runtimes or dedicated servers; review the output.'
