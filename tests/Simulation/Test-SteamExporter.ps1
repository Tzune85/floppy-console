#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('floppy-export-' + [Guid]::NewGuid().ToString('N'))
$script = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'scripts/Export-SteamCartridges.ps1'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$libraryA = Join-Path $root 'A/steamapps'
$libraryB = Join-Path $root 'B/steamapps'
$output = Join-Path $root 'output'
$empty = Join-Path $root 'Empty/steamapps'
$emptyOutput = Join-Path $root 'empty-output'
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}
function Write-App([string]$Library, [int]$Id, [string]$Text) {
    [IO.File]::WriteAllText((Join-Path $Library "appmanifest_$Id.acf"), $Text, $utf8)
}
try {
    foreach ($library in @($libraryA, $libraryB, $empty)) {
        [void][IO.Directory]::CreateDirectory((Join-Path $library 'common/Game'))
    }
    # Nested decoy keys must not override AppState fields. Same-line fields,
    # comments and escaped quotes are deliberately present.
    Write-App $libraryA 400 @'
"AppState" {
    "Nested" { "name" "Decoy" "appid" "999" }
    "appid" "400" // valid game
    "name" "Portal \"Test\"" "StateFlags" "4" "installdir" "Game"
}
'@
    $unicode = 'Okami ' + [char]::ConvertFromUtf32(0x1F3AE)
    Write-App $libraryA 500 ('"AppState" { "appid" "500" "name" "' + $unicode + '" "StateFlags" "4" "installdir" "Game" }')
    Write-App $libraryB 400 '"AppState" { "appid" "400" "name" "Duplicate" "StateFlags" "4" "installdir" "Game" }'
    Write-App $libraryB 600 '"AppState" { "appid" "600" "name" "Not installed" "StateFlags" "0" "installdir" "Game" }'
    Write-App $libraryB 700 '"AppState" { "appid" "701" "name" "Wrong ID" "StateFlags" "4" "installdir" "Game" }'
    Write-App $libraryB 800 '"AppState" { "appid" "800" "name" "Broken" '
    Write-App $libraryB 900 '"AppState" { "appid" "900" "name" "Traversal" "StateFlags" "4" "installdir" ".." }'
    Write-App $libraryB 1000 '"AppState" { "appid" "1000" "name" "Duplicate key" "appid" "1000" "StateFlags" "4" "installdir" "Game" }'
    Write-App $libraryB 1100 '"AppState" { "appid" "1100" "name" "Missing directory" "StateFlags" "4" "installdir" "Missing" }'

    & $script -LibraryPath @($libraryA, $libraryB) -OutputRoot $output
    $manifests = @(Get-ChildItem -LiteralPath $output -Filter 'cartridge.json' -Recurse -File)
    Assert-True ($manifests.Count -eq 2) 'Expected exactly two valid unique cartridges.'
    $titles = @{}
    foreach ($manifest in $manifests) {
        $bytes = [IO.File]::ReadAllBytes($manifest.FullName)
        Assert-True ($bytes.Length -le 4096 -and $bytes[0] -eq 123) 'Expected UTF-8 JSON without BOM.'
        $cartridge = [IO.File]::ReadAllText($manifest.FullName, $utf8) | ConvertFrom-Json
        Assert-True ($cartridge.version -eq 1 -and $cartridge.platform -eq 'steam') 'Unexpected cartridge contract.'
        $titles[[int]$cartridge.appId] = $cartridge.title
    }
    Assert-True ($titles[400] -ceq 'Portal "Test"') 'Expected scoped, unescaped title and deterministic duplicate selection.'
    Assert-True ($titles[500] -ceq $unicode) 'Unicode title was corrupted.'

    $existing = ($manifests | Where-Object { $_.Directory.Name -like '*[[]400[]]' })[0].FullName
    [IO.File]::WriteAllText($existing, 'keep me', $utf8)
    & $script -LibraryPath @($libraryA, $libraryB) -OutputRoot $output
    Assert-True ([IO.File]::ReadAllText($existing) -ceq 'keep me') 'Existing export was overwritten.'
    Assert-True (@(Get-ChildItem -LiteralPath $output -Filter 'cartridge.json' -Recurse -File).Count -eq 2) 'Repeat export created duplicates.'
    & $script -LibraryPath @($empty) -OutputRoot $emptyOutput
    Assert-True (-not (Test-Path -LiteralPath $emptyOutput)) 'Empty library should not create an output directory.'
    Write-Host 'Passed: scoped VDF, escaped/Unicode titles, duplicate AppIDs, malformed/uninstalled apps, no overwrite and empty library.'
}
finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
