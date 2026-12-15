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
if (-not (Test-Path -LiteralPath $license -PathType Leaf)) { throw 'Required project LICENSE not found.' }
Copy-Item -LiteralPath $license -Destination $stage

Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $archive -Force

# Verify the delivered archive, not just the staging directory.
$extract = Join-Path ([IO.Path]::GetTempPath()) ("floppy-package-check-" + [Guid]::NewGuid().ToString('N'))
try {
    Expand-Archive -LiteralPath $archive -DestinationPath $extract
    $extractedExe = Join-Path $extract 'FloppyConsole.exe'
    foreach ($relative in @('FloppyConsole.exe', 'README.md', 'LICENSE', 'scripts/Export-SteamCartridges.ps1')) {
        if (-not (Test-Path -LiteralPath (Join-Path $extract $relative) -PathType Leaf)) {
            throw "Release archive missing required file: $relative"
        }
    }
    if ((Get-FileHash -LiteralPath $license -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath (Join-Path $extract 'LICENSE') -Algorithm SHA256).Hash) {
        throw 'Release archive LICENSE differs from the project license.'
    }

    $process = Start-Process -FilePath $extractedExe -ArgumentList @('--package-check', $Version) -WorkingDirectory $extract -PassThru
    try {
        if (-not $process.WaitForExit(60000)) {
            $process.Kill()
            $process.WaitForExit()
            throw 'Packaged executable did not complete its smoke check within 60 seconds.'
        }
        if ($process.ExitCode -ne 0) {
            throw "Packaged executable smoke check failed (exit $($process.ExitCode); 3 = version mismatch, 4 = resource failure)."
        }
    }
    finally { $process.Dispose() }
}
catch {
    # Never leave a failed archive available for the release upload step.
    Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
    throw
}
finally {
    if (Test-Path -LiteralPath $extract) { Remove-Item -LiteralPath $extract -Recurse -Force }
}

Write-Host "Release package verified: $archive"
