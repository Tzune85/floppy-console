# Floppy Console

Insert disk to play. A Windows 11 launcher for physical floppy game cartridges.

## v0.1 — MVP

- C# / .NET 10 / WPF; no external packages.
- Steam AppID manifest (`cartridge.json`, version 1).
- Floppy Console starts in the Windows notification area. A recognized cartridge opens the DOS-style window with the game title and an **Avvia** button. Windows may signal the window through the taskbar or a tray notification if another app holds focus.
- A detected disk with a missing, unreadable or invalid manifest opens the window with a red **DISK READ ERROR** and a descending two-note sound once per insertion. After an observed ejection the panel shows **Inserisci un floppy** and disables **Avvia** until another valid cartridge is ready.
- Click **Avvia** to play. A short block animation accompanies preparation. A successful launch request plays a four-note chiptune and hides the window in the tray. Double-click the tray icon to reopen it. F2 pauses or resumes monitoring and F10 exits.
- Dry run by default; `--live` enables actual Steam launch.
- One launch attempt per observed insertion, rearmed after two consecutive absent probes.
- Simulated drive (a folder) for development without hardware.

## First run (PowerShell, Windows 11)

Install the .NET 10 SDK if needed: `winget install Microsoft.DotNet.SDK.10`. Open a new terminal.

From the repository root:

```powershell
dotnet build .\src\FloppyConsole
```

To check the monitor automatically with temporary folders, run:

```powershell
dotnet run --project .\tests\Simulation
```

The check exercises the sample cartridge, a second game, duplicate prompt suppression, an invalid AppID, ejection and reinsertion. It also reports whether the monitor detected an immediate swap. When swapping cartridges manually, wait for `Rimozione rilevata.` in the log before inserting the next one.

On a Windows desktop, run the window check to exercise the tray, confirmation button, animation, chime playback request and return to the tray in dry run:

```powershell
dotnet run --project .\tests\Simulation -- --window
```

To try the desktop window, open terminal 1 (no real drive required):

```powershell
dotnet run --project .\src\FloppyConsole -- --test-folder (Join-Path (Get-Location) "test-drive")
```

Open terminal 2 in the same repository and simulate insertion:

```powershell
Copy-Item .\samples\cartridge .\test-drive-staged -Recurse
Rename-Item .\test-drive-staged test-drive
```

The window displays Cyberpunk 2077 and waits for **Avvia**. Click it to see the animation, hear the chime and return to the tray. Open the window from the tray to see `SIMULAZIONE: steam://rungameid/1091500` logged once. Simulate removal and reinsertion:

```powershell
Rename-Item .\test-drive test-drive-off
Start-Sleep -Seconds 3
Rename-Item .\test-drive-off test-drive
```

The window offers **Avvia** again. Use **Esci** or **F10** to exit the app. To actually launch via Steam repeat with `--live` and confirm with **Avvia**. Steam must be installed, the game accessible and installed for immediate play. The animation covers preparation of the request. Steam handles game startup.

## Physical drive (after the reader arrives)

With a physical drive selected, the status line shows its letter and current state. On each observed insertion the monitor asks Windows for the current medium's format and nominal capacity. If the driver exposes only filesystem capacity, the line labels that value `VOLUME`. Folder simulation displays its folder path.

Copy `samples/cartridge/cartridge.json` onto a known-good, writable floppy. Verify the drive letter in Explorer. Then eject the disk and run:

```powershell
dotnet run --project .\src\FloppyConsole -- --drive A:
```

Insert it, check the log and observe whether repeated readiness probes activate the motor. Remove it for at least 12 seconds, then reinsert. Try another disk, a blank disk and a corrupt manifest. Use `--live` only after dry-run tests succeed. This version only accepts drives classified as removable by Windows.

## Security and limitations

The launcher constructs a fixed Steam URI from a positive numeric AppID. On confirmation it re-reads the manifest on a worker thread and compares its validated fields with the cartridge shown in the window. An unreadable or changed cartridge leaves an error in the window. Both live and dry-run modes require confirmation.

Physical detection is provisional. The USB reader may not reliably report media readiness or may activate its motor during polling. Real mode currently probes every five seconds. Two absent readings are needed to rearm, so quick swaps may be missed and readiness errors may be mistaken for removal. A disk already present at startup is treated as an insertion. Pausing discards the current offer. After resuming, eject the disk and wait for observed removal before reinserting it. Ejection leaves running games alone. Use **Esci** to stop monitoring.

## Next steps

1. Test the actual reader and choose the least intrusive media-change detection strategy.
2. Add Steam library discovery and a cartridge writer with read-back verification.
3. Add persistent settings, startup opt-in, per-cartridge artwork and label maker.
4. Add other launchers using a locally configured allowlist, not executable paths from floppy.

The desktop project builds with .NET 10. The monitor has been exercised in folder simulation. Physical drive behavior and live Steam launches still need testing.
