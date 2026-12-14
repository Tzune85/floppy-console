#requires -Version 5.1
[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '0.1.0'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist "package-$Version"
$archive = Join-Path $dist "FloppyConsole-$Version-win-x64.zip"

# Refuse to reuse a package directory, to avoid shipping stale files.
if (Test-Path -LiteralPath $stage) {
    throw "Package directory already exists: $stage. Remove it explicitly before rebuilding."
}
[void][IO.Directory]::CreateDirectory($stage)
dotnet publish (Join-Path $root 'src/FloppyConsole/FloppyConsole.csproj') -c Release -r win-x64 --self-contained true "-p:Version=$Version" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o $stage
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

$exe = Join-Path $stage 'FloppyConsole.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Published executable not found.' }
[void][IO.Directory]::CreateDirectory((Join-Path $stage 'scripts'))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Export-SteamCartridges.ps1') -Destination (Join-Path $stage 'scripts')
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $stage
$license = Join-Path $root 'LICENSE'
if (Test-Path -LiteralPath $license -PathType Leaf) { Copy-Item -LiteralPath $license -Destination $stage }

Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $archive -Force
Write-Host "Release package: $archive"
