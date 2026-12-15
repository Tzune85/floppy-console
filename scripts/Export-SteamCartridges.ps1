#requires -Version 5.1
[CmdletBinding()]
param(
    [string[]]$LibraryPath,
    [string]$OutputRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'cartridges')
)

$ErrorActionPreference = 'Stop'
$outputRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($outputRoot)).DriveType -ne [IO.DriveType]::Fixed) {
    throw 'The export destination must be on a local fixed drive.'
}
# Refuse existing junction/symlink destinations rather than following them
# to a potentially removable volume. Never overwrite an existing manifest.
function Assert-ExportDirectory([string]$Path) {
    $directory = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $directory) {
        if ($directory.Exists -and ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Export destinations must not traverse directory reparse points.'
        }
        $directory = $directory.Parent
    }
}
Assert-ExportDirectory $outputRoot
$utf8 = New-Object System.Text.UTF8Encoding($false)
$libraries = @{}

# Steam uses Valve KeyValues (VDF/ACF). Parse tokens and object boundaries
# instead of searching arbitrary nested keys with line-oriented regexes.
function ConvertFrom-VdfString([string]$Value) {
    return [regex]::Replace($Value, '\\([\\"])', { param($match) $match.Groups[1].Value })
}

function Read-VdfObject([object[]]$Tokens, [ref]$Position, [bool]$Nested, [int]$Depth) {
    if ($Depth -gt 32) { throw 'VDF nesting limit exceeded.' }
    $result = @{}
    while ($Position.Value -lt $Tokens.Count) {
        $key = $Tokens[$Position.Value]
        $Position.Value++
        if ($key.Kind -eq '}') {
            if (-not $Nested) { throw 'Unexpected VDF closing brace.' }
            return $result
        }
        if ($key.Kind -ne 'text' -or $Position.Value -ge $Tokens.Count) {
            throw 'Invalid VDF key or missing value.'
        }
        if ($result.ContainsKey($key.Value)) { throw 'Duplicate VDF key.' }
        $value = $Tokens[$Position.Value]
        $Position.Value++
        if ($value.Kind -eq '{') {
            $result[$key.Value] = Read-VdfObject $Tokens $Position $true ($Depth + 1)
        } elseif ($value.Kind -eq 'text') {
            $result[$key.Value] = $value.Value
        } else {
            throw 'Invalid VDF value.'
        }
    }
    if ($Nested) { throw 'Unclosed VDF object.' }
    return $result
}

function ConvertFrom-Vdf([string]$Text) {
    $pattern = [regex]'\G(?:\s+|//[^\r\n]*|(?<brace>[{}])|"(?<quoted>(?:\\.|[^"\\])*)"|(?<bare>[^{}\s"]+))'
    $tokens = [System.Collections.Generic.List[object]]::new()
    $offset = 0
    while ($offset -lt $Text.Length) {
        $match = $pattern.Match($Text, $offset)
        if (-not $match.Success) { throw 'Invalid VDF token.' }
        $offset += $match.Length
        if ($match.Groups['brace'].Success) {
            $tokens.Add(@{ Kind = $match.Value; Value = $match.Value })
        } elseif ($match.Groups['quoted'].Success) {
            $tokens.Add(@{ Kind = 'text'; Value = (ConvertFrom-VdfString $match.Groups['quoted'].Value) })
        } elseif ($match.Groups['bare'].Success) {
            $tokens.Add(@{ Kind = 'text'; Value = $match.Groups['bare'].Value })
        }
    }
    $position = 0
    return (Read-VdfObject ($tokens.ToArray()) ([ref]$position) $false 0)
}

function Add-Library([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return }
    try {
        $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path.Trim().Trim('"'))
        if ((Split-Path -Leaf $path) -ne 'steamapps') { $path = Join-Path $path 'steamapps' }
        $root = [IO.Path]::GetPathRoot($path)
        if ([IO.DriveInfo]::new($root).DriveType -ne [IO.DriveType]::Fixed) { return }
        if (Test-Path -LiteralPath $path -PathType Container) {
            $libraries[$path.TrimEnd('\')] = $true
        }
    } catch { Write-Warning "Cannot access library: $Path" }
}

# Explicit paths enable reproducible, noninteractive exports without
# scanning the registry or discovering other installed Steam libraries.
if ($PSBoundParameters.ContainsKey('LibraryPath')) {
    foreach ($path in $LibraryPath) { Add-Library $path }
    $selected = @($libraries.Keys | Sort-Object)
    if ($selected.Count -eq 0) { Write-Warning 'No Steam libraries found.'; return }
} else {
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
                if ((Get-Item -LiteralPath $vdf).Length -gt 4194304) { throw 'Library manifest exceeds 4 MiB.' }
                $document = ConvertFrom-Vdf ([IO.File]::ReadAllText($vdf))
                $folders = $document['libraryfolders']
                if ($folders -isnot [hashtable]) { throw 'Missing libraryfolders object.' }
                foreach ($key in $folders.Keys) {
                    if ($key -notmatch '^\d+$') { continue }
                    $entry = $folders[$key]
                    if ($entry -is [hashtable]) { Add-Library $entry['path'] }
                    elseif ($entry -is [string]) { Add-Library $entry }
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

}

$apps = @{}
foreach ($library in ($selected | Sort-Object -Unique)) {
    foreach ($file in (Get-ChildItem -LiteralPath $library -Filter 'appmanifest_*.acf' -File -ErrorAction Continue)) {
        try {
            if ($file.Length -gt 1048576) { throw 'App manifest exceeds 1 MiB.' }
            $document = ConvertFrom-Vdf ([IO.File]::ReadAllText($file.FullName))
            $state = $document['AppState']
            if ($state -isnot [hashtable]) { continue }
            $title = $state['name']
            $id = [uint32]0
            $flags = [uint32]0
            $installDir = $state['installdir']
            if ($state['appid'] -isnot [string] -or -not [uint32]::TryParse($state['appid'], [ref]$id) -or $id -eq 0) { continue }
            if ($file.Name -ne "appmanifest_$id.acf") { continue }
            if ($state['StateFlags'] -isnot [string] -or -not [uint32]::TryParse($state['StateFlags'], [ref]$flags) -or ($flags -band 4) -eq 0) { continue }
            if ($title -isnot [string] -or [string]::IsNullOrWhiteSpace($title) -or $title.Length -gt 100) { continue }
            if ($installDir -isnot [string] -or [string]::IsNullOrWhiteSpace($installDir) -or $installDir -match '[\\/:]' -or $installDir -in @('.', '..')) { continue }
            if (-not (Test-Path -LiteralPath (Join-Path (Join-Path $library 'common') $installDir) -PathType Container)) { continue }
            if (-not $apps.ContainsKey($id)) {
                $apps[$id] = [ordered]@{ version = 1; title = $title; platform = 'steam'; appId = $id }
            }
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
    $name = ($name -replace '\p{Cf}', '').Trim(' ', '.')
    if ($name.Length -gt 60) {
        $name = $name.Substring(0, 60)
        if ([char]::IsHighSurrogate($name[$name.Length - 1])) { $name = $name.Substring(0, $name.Length - 1) }
        $name = $name.TrimEnd(' ', '.')
    }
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
        Assert-ExportDirectory $folder
        [void][IO.Directory]::CreateDirectory($folder)
        # Stage a complete file in the destination directory, then rename
        # without overwrite. Failed writes never leave a partial manifest.
        $temporary = Join-Path $folder ('.cartridge-' + [Guid]::NewGuid().ToString('N') + '.tmp')
        try {
            $stream = [IO.File]::Open($temporary, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            try {
                $bytes = $utf8.GetBytes($json)
                $stream.Write($bytes, 0, $bytes.Length)
            } finally { $stream.Dispose() }
            [IO.File]::Move($temporary, $target)
        } finally {
            if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
        }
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
