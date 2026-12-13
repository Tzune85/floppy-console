# Floppy Console 💾

**Modern games. Retro rituals.**

Turn physical 3.5-inch floppy disks into game cartridges for modern PC gaming. Insert a disk, confirm the launch in a DOS-inspired interface, and let Steam start the game.

Floppy Console does not store games on floppy disks. Each disk holds a tiny manifest identifying a game already available through Steam. The game itself remains on your PC.

## Current status — v0.1 (MVP)

- Windows 11 desktop application built with C#, .NET 10 and WPF, with no external packages.
- DOS-inspired interface with pixel-art diskette, custom title bar, application/tray icon, event log and keyboard shortcuts.
- Runs in the Windows notification area and opens a launch prompt when a cartridge is detected. If Windows prevents focus stealing, the taskbar or tray notification can signal the prompt.
- Explicit launch confirmation, animated progress blocks and a four-note 8-bit launch chime.
- Red `DISK READ ERROR` and a descending two-note sound for missing, unreadable or invalid manifests, once per observed insertion.
- Steam launch support, using a validated AppID.
- Dry-run mode by default and a simulated drive for development without floppy hardware.
- Physical drive status, including media format/capacity when reported by Windows.

**Experimental:** real USB floppy detection and live Steam launches still need validation. The folder simulation has been exercised; the hardware behavior is not yet certified. The current UI is in Italian.

## Requirements

- Windows 11.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build and run from source.
- Steam and access to the selected game for live launching; install the game in advance for immediate play.
- Optional: a USB floppy drive and compatible, readable floppy disks.

Install the SDK if needed, then open a new PowerShell terminal:

```powershell
winget install Microsoft.DotNet.SDK.10
```

From the repository root:

```powershell
dotnet build .\src\FloppyConsole
```

## Cartridge format

A cartridge is a floppy disk containing a file named `cartridge.json` in its root directory. For example, the included [Cyberpunk 2077 sample](samples/cartridge/cartridge.json):

```json
{
  "version": 1,
  "title": "Cyberpunk 2077",
  "platform": "steam",
  "appId": 1091500
}
```

| Field | Requirement |
| --- | --- |
| `version` | Must be 1 |
| `title` | Non-blank game title, at most 100 characters |
| `platform` | `steam` (case-insensitive) |
| `appId` | Positive unsigned 32-bit Steam AppID |

The manifest must not exceed 4 KiB. No executable, shortcut or script is required on the disk. In v0.1, cartridges are prepared manually; an integrated writer is planned.

## Try it without a floppy drive

In PowerShell, from the repository root, start the application (terminal 1):

```powershell
dotnet run --project .\src\FloppyConsole -- --test-folder (Join-Path (Get-Location) "test-drive")
```

The application starts in the notification area. In terminal 2, from the same directory, simulate inserting a disk (use fresh folder names if these already exist):

```powershell
Copy-Item .\samples\cartridge .\test-drive-staged -Recurse
Rename-Item .\test-drive-staged test-drive
```

The window opens with **Cyberpunk 2077**. Click **Avvia** or press Enter to see the animation, hear the chime and return to the tray. Reopen the window from the tray to see the logged dry-run request:

```text
SIMULAZIONE: steam://rungameid/1091500
```

Simulate ejection and reinsertion:

```powershell
Rename-Item .\test-drive test-drive-off
Start-Sleep -Seconds 3
Rename-Item .\test-drive-off test-drive
```

Wait for `Rimozione rilevata.` before reinserting if the monitor has not yet observed removal. A new launch prompt should appear. Use F10 to exit.

## Use a physical floppy drive

1. Connect the reader and check its drive letter in Windows Explorer.
2. Copy the sample manifest (or your own valid manifest) to the root of a known-good writable floppy. Do not overwrite files you want to keep.
3. Eject the disk, then run the application in dry-run mode:

```powershell
dotnet run --project .\src\FloppyConsole -- --drive A:
```

4. Insert the floppy and confirm the prompt. Inspect the event log and listen for motor activity during readiness polling.
5. Remove the disk for at least 12 seconds and wait for observed removal before reinserting. Test another valid disk, a blank disk and an invalid manifest.

Once dry-run testing succeeds, enable real launching:

```powershell
dotnet run --project .\src\FloppyConsole -- --drive A: --live
```

Replace `A:` with the actual drive letter if needed. Only drives classified as removable by Windows are accepted by the physical monitor.

### Launch options

| Option | Behavior |
| --- | --- |
| No arguments | Monitor A: in dry-run mode |
| `--drive A:` | Select a physical drive |
| `--test-folder <path>` | Simulate media insertion/ejection using a folder |
| `--live` | Enable actual Steam launch requests after confirmation |

Choose either a physical drive or a simulated folder, not both. The launch animation represents preparation of the request, not the game's actual loading progress. Steam handles game startup.

### Controls

| Control | Action |
| --- | --- |
| Enter / Avvia | Confirm a ready cartridge |
| F2 / Pausa | Pause or resume monitoring |
| F10 / Esci | Exit the application |
| Window close | Hide to the notification area |
| Tray icon (double-click) | Reopen the window |

## Security and hardware limitations

- The application constructs a fixed Steam URI from the validated numeric AppID. It never executes arbitrary programs, scripts, commands or URLs supplied by a floppy.
- Both dry-run and live modes require user confirmation. The manifest is read again on a worker thread before launching to detect unreadable or changed cartridges.
- The monitor offers a cartridge once per observed insertion. Two consecutive absent probes are required before rearming. A disk already present at startup counts as an insertion.
- Physical readiness is currently polled every five seconds (one second in folder simulation). Some USB readers may activate the motor, fail to report readiness reliably or miss quick swaps. Readiness errors may be mistaken for removal.
- A pause discards the pending launch offer. After resuming, eject the disk and wait for observed removal before reinserting.
- The physical status line displays the medium's format and nominal capacity when available. If Windows only exposes filesystem capacity, that value is labeled `VOLUME`.
- Ejecting a cartridge does not close a running game. Exit the application to stop monitoring completely.

## Development and testing

```powershell
dotnet build .\src\FloppyConsole
dotnet run --project .\tests\Simulation
dotnet run --project .\tests\Simulation -- --window
```

The simulation check covers the sample cartridge, a second game, invalid AppIDs, duplicate prompt suppression, ejection/reinsertion and media descriptions. It also reports whether an immediate swap was observed. The window check requires a Windows desktop and exercises the tray, confirmation button, animation, chime playback request and return to the tray in dry run.

| Path | Purpose |
| --- | --- |
| `src/FloppyConsole/` | WPF desktop application, monitor and cartridge validation |
| `src/FloppyConsole/Assets/` | Application icon |
| `src/FloppyConsole/Audio/` | Embedded launch and disk-error sounds |
| `samples/cartridge/` | Example game manifest |
| `tests/Simulation/` | Hardware-free monitor and desktop checks |
| `AGENTS.md` | Project conventions and instructions for coding agents |

## Roadmap

- [x] Retro launcher UI, custom window chrome and icon.
- [x] Launch animation, chiptune and disk-error feedback.
- [x] Steam manifest support and folder simulation.
- [ ] Validate the physical USB reader and minimize mechanical polling.
- [ ] Validate live Steam launching.
- [ ] Cartridge Manager: Steam library discovery, cartridge creation and read-back verification.
- [ ] Persistent settings, optional Windows startup and English/Italian localization.
- [ ] Per-cartridge artwork and printable floppy labels.
- [ ] Optional support for other launchers using locally configured launch targets.
- [ ] Optional 3D-printable reader mount/enclosure (hardware measurements required).

These are proposed directions, not features already available.

## Contributing

Issues and contributions are welcome. For hardware reports, include the reader model, Windows version, drive classification/letter, disk format and relevant log output. Never include private paths or personal data unnecessarily.

Floppy Console is an independent project and is not affiliated with Steam or Valve.
