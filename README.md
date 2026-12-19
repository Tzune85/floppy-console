# Floppy Console 💾

**Modern games. Retro rituals.**

[![CI](https://github.com/Tzune85/floppy-console/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Tzune85/floppy-console/actions/workflows/ci.yml) · [Downloads and releases](https://github.com/Tzune85/floppy-console/releases) · [![License: GPL v3](https://img.shields.io/badge/license-GPLv3-blue.svg)](LICENSE) · [![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-support-FFDD00?logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/tzune85)

Turn physical 3.5-inch floppy disks into game cartridges for modern PC gaming. Insert a disk and launch a Steam or GOG game from a DOS-inspired interface.

Floppy Console does not store games on floppy disks. Each disk holds a tiny manifest identifying the platform and game. The game itself remains on your PC.

## Current status — MVP

- Windows 11 desktop application built with C#, .NET 10 and WPF, with no external packages.
- DOS-inspired interface with pixel-art diskette, custom title bar, application/tray icon, event log and keyboard shortcuts.
- An optional silent startup splash shows the assembly version and animated blocks for about two seconds. Monitoring starts immediately. Opening the launcher or receiving a cartridge prompt or disk error dismisses the splash early.
- Press **F1** or choose **Impostazioni** / **Settings** in the tray menu to customize the launcher.
- Manual startup opens the launcher after the splash, or immediately if the splash is disabled. Windows sign-in leaves it in the notification area. By default a detected cartridge opens a launch prompt. If Windows prevents focus stealing, the taskbar or tray notification can signal the prompt.
- Press **F3** to search Steam and GOG titles, export manifests and manage cartridges on the configured removable drive or in a simulated folder. Physical media support is experimental.
- Manual confirmation by default, optional automatic launch on insertion, animated progress blocks and a four-note 8-bit launch chime.
- Red `DISK READ ERROR` and a descending two-note sound for missing, unreadable or invalid manifests, once per observed insertion.
- Launch Steam games by AppID or GOG games by their locally registered game ID.
- Live launching by default for physical drives, with an explicit dry-run option and a simulated drive for development without floppy hardware. The development UI shows a `DRY RUN` badge only when actual launching is disabled; normal live mode has no badge.
- Physical drive status, including media format/capacity when reported by Windows.

**Experimental hardware support.** The maintainer wrote a cartridge to a physical floppy on drive A:, ejected and reinserted it, then confirmed that the game could be launched again from the tray with the disk still inserted. This check covers one reader and disk. Overwriting an existing cartridge and handling damaged or unformatted media still need hardware testing.

The development launcher supports Italian (default) and English via `--language en` or `--language it`. Technical DOS-style labels such as `DRY RUN`, `DISK READ ERROR` and `Steam AppID` remain shared. Windows/.NET exception details may follow the system language.

GOG support is available in this development build. [v0.4.0](https://github.com/Tzune85/floppy-console/releases/tag/v0.4.0) starts in the notification area on every launch.

## Download and run

1. Open [GitHub Releases](https://github.com/Tzune85/floppy-console/releases).
2. Download `FloppyConsole-<version>-win-x64.zip` from **Assets**.
3. Extract the ZIP to a writable folder and run `FloppyConsole.exe`.

The ZIP is the portable, self-contained Windows x64 application package. It also contains the Steam cartridge exporter and README. No .NET installation or installer is needed to run the published executable. The GitHub Packages registry (NuGet/npm/container packages) is not used for this desktop application.

Double-clicking the executable starts monitoring the saved physical drive in live mode (A: on first use). By default, press **Enter** to launch a game. To test a physical drive without starting a game, open PowerShell in the extracted folder:

```powershell
.\FloppyConsole.exe --drive A: --dry-run
```

To test actual Steam launching without a reader, pass a generated cartridge folder instead:

```powershell
.\FloppyConsole.exe --test-folder "cartridges\Portal [400]" --live
```

Replace the example folder with an existing exported cartridge directory. Confirm the game in the launch prompt. Only one instance is allowed per Windows session. Exit any existing instance from the tray before starting another with different options.

## Requirements

- Windows 11.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build and run from source. `global.json` selects .NET 10.0.100 or a later stable .NET 10 feature band/patch; prerelease SDKs are excluded.
- For Steam, install Steam and make sure you have access to the selected game.
- For GOG, install the game locally with a Windows registration as described below. Floppy Console starts the registered executable directly.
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

A cartridge is a floppy disk containing a file named `cartridge.json` in its root directory. For example:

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
| `platform` | `steam` or `gog` (case-insensitive) |
| `appId` | Positive unsigned 32-bit Steam AppID or GOG game ID |

In the development build, the manifest must be UTF-8, with or without a UTF-8 BOM. The 4 KiB limit includes the BOM. UTF-16 is not supported. The original title is retained for cartridge validation; visible titles collapse whitespace/control characters and omit invisible Unicode formatting characters (including bidi controls). Titles consisting entirely of removed characters display a fallback label. No executable, shortcut or script is required on the disk. Use F3 to create either type of cartridge. Existing Steam manifests work unchanged.

## Cartridge Manager

Open **Cartucce** / **Cartridges** with **F3** or choose **Cartridge Manager** from the tray. Choose **All**, **STEAM** or **GOG** beside the search box. Search by title or numeric ID and select an entry to preview its version 1 `cartridge.json`. The platform and ID together identify a game.

- **F4** starts a manual entry. Enter a title of 1–100 characters, choose the platform and enter a decimal ID from 1 to 4294967295. You can also edit a selection. Check the ID yourself. The title is a display label.
- **F5** refreshes the installed applications. GOG discovery uses the local installer registrations described below. Steam discovery reads local Steam library and app manifests on fixed drives in the background. It skips linked directories, checks installation folders and lists each AppID once. Steam tools and runtimes may also appear.
- **F8** copies a valid JSON preview to the clipboard. **Esc** cancels an open confirmation or closes the manager.
- **Ctrl+E** opens the export panel. Choose **Selection** for the current preview, including a manual entry, or **Entire library** for all discovered apps regardless of search and platform filters. Steam exports go to `Title [AppID]\cartridge.json` and GOG exports to `Title [GOG ID]\cartridge.json` (for example `Example [GOG 400]\cartridge.json`) under the displayed folder. The default is `cartridges` beside the executable. When developing, choose the repository's ignored `cartridges` folder to share exports with the PowerShell helper. Existing files are skipped. The result shows created, existing and failed counts.

### GOG games

Select **GOG** in the library filter and choose a game. The manager fills in the registered game ID. A GOG cartridge has the same four fields as a Steam cartridge. This example uses a sample ID.

```json
{ "version": 1, "title": "Example", "platform": "gog", "appId": 400 }
```

Floppy Console checks the 32-bit and 64-bit views of `HKLM\SOFTWARE\GOG.com\Games`. The numeric key must match `gameID`. Discovery skips entries without an executable, including typical DLC entries. Portable copies or installations without a compatible registration cannot launch. F4 can prepare a cartridge for another PC, but it does not register a new launch target.

On each launch or verification the app looks up the ID again. The registered `.exe` and working directory must be inside the registered game folder on a fixed local drive, without links or junctions. Only the local installation supplies launch arguments. The app starts the executable directly without a command shell. A game's own launcher may still appear. The check confirms the target exists, not that the game will start successfully.

To try it without a physical reader, start with an absent `test-drive` folder, run `dotnet run --project .\src\FloppyConsole -- --test-folder .\test-drive --dry-run`, select a GOG game in F3 and confirm F7. F6 should show **GOG** and the game ID. F9 should show **DRY RUN OK**. Close the manager and simulate ejection and reinsertion as described below.

### Choose the destination

On a normal start, **Physical drive** points to the launcher's configured reader (default `A:\`). Change the letter in **F1** and restart, or use `--drive` for one run. Only a ready drive that Windows classifies as removable is eligible. Check the letter carefully, as other removable devices can also qualify.

Choose **Simulate** to work in a local folder while the launcher continues monitoring its reader. **Reader** switches back. With `--test-folder`, the manager stays on that simulated folder. Folder simulation and bulk export require subfolders of local fixed drives without links or junctions. Keep exports separate from the simulated slot.

| Key | Action |
| --- | --- |
| **F6** | Read the selected destination's root `cartridge.json`, validate it and load its title, platform, numeric ID and manifest preview. This also works for games missing on this PC. |
| **F7** | Review the destination, title, platform and ID. Confirm creation or explicitly approve replacement. The manager stages the file, checks for changes since confirmation and reads it back after writing. |
| **F9** | Read and revalidate the cartridge in dry run. For Steam, preview the fixed URI. For GOG, verify the registered local executable is available and show the game ID. F9 never starts a game, even with `--live`. |

**Dry run disables game launches. F7 still writes to the selected disk after confirmation.** Use a formatted, writable disk with space for a temporary file. The manager never formats a disk. It compares the volume serial and the previous manifest before publishing a physical write. These checks cannot identify every swap. Keep the disk inserted until the operation completes. Files larger than 4 KiB are rejected even for replacement. F9 checks the manifest and simulated launch target only. It cannot certify media health or ownership of a game.

When writing the monitored drive or folder, the manager stops polling, clears any old offer and restores the previous monitoring state. A write that fails or is canceled before the file is created or replaced leaves a previously unoffered insertion eligible for a prompt. Once the file is published, the monitor requires ejection and reinsertion even if read-back fails.

If a write times out, Windows may still finish it. The next probe waits for the writer to release the shared drive lock. Use **F6** to check the file before retrying.

## Generate cartridges from your installed Steam games

From the extracted release folder or repository root in PowerShell:

```powershell
.\scripts\Export-SteamCartridges.ps1
```

The script discovers Steam libraries using the Windows registry and Steam's `libraryfolders.vdf`, including libraries on different fixed drives. You can add a missing Steam library path manually, then select specific libraries or press Enter to use all of them. It reads installed app manifests instead of recursively scanning entire disks. The development exporter parses scoped VDF/ACF objects, including legacy and modern library lists, quoted escapes and nested keys. Malformed manifests are skipped; duplicate AppIDs deterministically use the first valid library in sorted path order.

For noninteractive testing or explicit local libraries, pass `-LibraryPath` and optionally `-OutputRoot` (a local fixed-drive directory without directory junctions/symlinks):

```powershell
.\scripts\Export-SteamCartridges.ps1 -LibraryPath @('C:\Program Files (x86)\Steam', 'D:\SteamLibrary') -OutputRoot '.\cartridges'
```

This mode uses only the supplied libraries and does not discover others.

Each exported app gets a directory such as:

```text
cartridges/
  Cyberpunk 2077 [1091500]/
    cartridge.json
  Portal [400]/
    cartridge.json
```

The output is UTF-8 without a BOM and follows the version 1 cartridge format. Duplicate AppIDs in the selected libraries are consolidated and existing output files are not overwritten. New manifests are staged and renamed only after the write succeeds. The entire `cartridges/` directory is ignored by Git. No games are copied, no network requests are made, and no floppy is written automatically. Copy the desired `cartridge.json` to the root of a floppy yourself.

The script uses Steam's installed-state flag and checks the installation directory. Steam app manifests can also represent tools, runtimes or dedicated servers; review the exported files before using them. This standalone script is Steam-only. Use F3 for GOG. The exporter has been manually verified on Windows across three Steam libraries: 21 manifests generated with no reported errors. A No Man's Sky manifest was also checked in the launcher. P4 exporter regression fixtures passed in CI and locally, and the maintainer repeated real discovery across three Steam libraries with 21 manifests created and zero failures.

## Try it without a floppy drive

In PowerShell, from the repository root, start the application (terminal 1):

```powershell
dotnet run --project .\src\FloppyConsole -- --test-folder (Join-Path (Get-Location) "test-drive") --dry-run
```

The launcher opens after the optional splash. Add `--tray` to simulate Windows sign-in. Use fresh folder names if these already exist.

**With Cartridge Manager**, start with `test-drive` absent. Press **F3**, select a game or enter one with **F4**, then press **F7** and confirm. The manager creates the folder. Check it with **F6** and **F9**, close the manager and skip to the ejection and reinsertion commands below.

**With the sample fixture**, simulate an insertion from a second terminal in the same directory:

```powershell
New-Item -ItemType Directory .\test-drive-staged
Copy-Item .\tests\Simulation\Fixtures\sample.json .\test-drive-staged\cartridge.json
Rename-Item .\test-drive-staged test-drive
```

The window opens with **Cyberpunk 2077** (or the title of your own exported manifest if you used one instead). Check the displayed Steam AppID (hover over it to see the fixed Steam URI), then click **Avvia** or press Enter to see the animation, hear the chime and return to the tray. Reopen the window from the tray to see the logged dry-run request:

```text
SIMULAZIONE: steam://rungameid/1091500
```

To simulate ejection and reinsertion, run these commands from the repository root in a second terminal. Wait for the removal event before restoring the folder if the monitor is slow.

```powershell
Rename-Item .\test-drive test-drive-off
Start-Sleep -Seconds 3
Rename-Item .\test-drive-off test-drive
```

Wait for `Rimozione rilevata.` before reinserting if the monitor has not yet observed removal. The launcher prompts again by default. With automatic launch enabled, check the event log for a single new dry-run request. Use F10 to exit.

## Use a physical floppy drive

1. Connect the reader and check its drive letter in Windows Explorer.
2. With the drive empty, start the application in dry-run mode.

```powershell
dotnet run --project .\src\FloppyConsole -- --drive A: --dry-run
```

3. Use a spare, formatted floppy. Press **F2** to pause polling before inserting a blank disk to avoid the missing-manifest alert. Open **F3** and check the drive letter under **Physical drive**.
4. Select a game, press **F7** and review the destination and any overwrite warning before confirming. Wait for successful read-back. Use **F6** to inspect and **F9** to verify without starting the game.
5. Close the manager and resume polling with **F2** if paused. Remove the disk for at least 12 seconds and wait for observed removal before reinserting. Confirm the dry-run launch if prompted. Reopen the launcher from the tray to try another manual launch with the same disk.

Once dry-run testing succeeds, enable real launching:

```powershell
dotnet run --project .\src\FloppyConsole -- --drive A: --live
```

Replace `A:` with the actual drive letter if needed. Only drives classified as removable by Windows are accepted by the physical monitor.

### Settings

Open **Settings** from the tray, the launcher footer or **F1**. Use **Tab** to move between controls, the arrow keys to select values and **Space** to toggle a checkbox. Press **Enter** to save or **Esc** to discard changes. Monitoring continues while the panel is open.

| Preference | Default | Takes effect |
| --- | --- | --- |
| Floppy drive | A: | Next start. Choose a letter from A to Z. The list does not probe any drives. |
| Language | Italian | Next start. English is also available. |
| Startup splash | On | Next start |
| Start with Windows | Off | Next Windows sign-in, only after an explicit change |
| Launch automatically when I insert a floppy | Off | Next new insertion after saving |
| Game launch and disk error sounds | On | Next sound after saving |
| Game launch animation | On | Next manual or automatic launch after saving |

Preferences are stored in `%LOCALAPPDATA%\FloppyConsole\settings.json`. If this file is invalid, the launcher logs the problem and uses defaults until you save again. The panel shows saved preferences. Command-line options override them for the current process only. Live mode, dry run and simulation paths are never saved.

**Automatic game launch** is optional. In **F1 → Game launch**, select **Launch automatically when I insert a floppy** and save. Use trusted cartridges only. The title is supplied by the disk. The platform and numeric ID select the target. The launcher still checks the manifest again immediately before requesting launch. Sound and animation follow their own settings.

- Wait for the monitor to see an empty drive, then insert a valid cartridge. The launcher sends one request and returns to the tray.
- A disk already present when monitoring starts (including Windows sign-in or resuming after a pause) cannot launch automatically. Pending prompts, insertions detected with Cartridge Manager open and replays from the tray require confirmation. Closing the manager never launches a pending game.
- Test with `--dry-run` to log requests without starting Steam or a GOG game. The preference persists across sessions and also applies to folder simulation, including `--test-folder` with `--live`.

**Start with Windows** uses a separate per-user Windows Run entry named `FloppyConsole`. It starts the current EXE with `--tray`. The saved physical drive is monitored in live mode even if you enabled this option during a simulation. A disk already present at sign-in requires confirmation.

**Upgrading from v0.4.0 or moving the EXE?** Existing Run entries keep their original command. Disable **Start with Windows** and save, then enable it and save from the new EXE to register its path and `--tray`. Opening the app alone never changes the registration.

### Launch options

| Option | Behavior |
| --- | --- |
| No arguments | Monitor the saved physical drive in live mode (default A:) |
| `--drive A:` | Select a physical drive (live by default) |
| `--test-folder <path>` | Simulate media insertion/ejection using a folder (dry run by default) |
| `--live` | Explicitly enable real game launches using the saved confirmation preference |
| `--dry-run` | Validate the request and log it without starting a game |
| `--language it` / `--language en` | Override the saved language for this process |
| `--tray` | Keep the launcher in the notification area after the optional splash |

Choose either a physical drive or a simulated folder, not both. `--live` and `--dry-run` are mutually exclusive. Automated tests explicitly use dry run. The release executable uses the same runtime options as development builds; no separate build mode is needed. The launch animation represents preparation of the request, not the game's actual loading progress.

### Controls

| Control | Action |
| --- | --- |
| Enter / Avvia | Confirm a ready cartridge |
| F1 / Impostazioni | Open settings |
| F2 / Pausa | Pause or resume monitoring |
| F3 / Cartucce | Open Cartridge Manager |
| F10 / Esci | Exit the application |
| Launcher X | Hide to the notification area and keep monitoring |
| Tray icon (double-click) | Reopen the window |

## Security and hardware limitations

- The application constructs a fixed Steam URI from the validated AppID or looks up the GOG ID in the local machine registry. It never executes arbitrary programs, scripts, commands or URLs supplied by a floppy.
- The title is supplied by the manifest and can be misleading. Check the platform and ID before confirmation. The prompt and tray notification use the sanitized display title; the original manifest is still compared during launch revalidation.
- Both dry-run and live modes default to manual confirmation. Every request re-reads the manifest on a worker thread to detect unreadable or changed cartridges.
- The monitor issues at most one prompt or automatic attempt per observed insertion. Two consecutive absent probes are required before rearming. A reader error breaks the empty-to-ready sequence used for automatic launch.
- Physical readiness is currently polled every five seconds (one second in folder simulation). Some USB readers may produce mechanical activity, fail to report readiness reliably or miss quick swaps. Windows may report an unreadable or unformatted disk as not ready. On the maintainer's USB reader (Windows 11, A:), an audible click was observed about every five seconds with no disk inserted; it stopped when monitoring was paused. The front LED remained off with the drive empty. The mechanism behind the click, reader model, behavior with media inserted and support for media-change notifications are not yet verified.
- Readiness and manifest I/O run off the UI thread, with a ten-second timeout per device operation (including waiting for any earlier operation). Windows may continue a timed-out synchronous read; no new I/O is started until it returns. Pause and exit do not need to wait for that read. A stuck driver may require reconnecting the reader or restarting the application.
- Reader errors are deduplicated and do not by themselves prove ejection or cancel an existing offer. A confirmed launch still revalidates the manifest.
- A pause discards the pending launch offer. After resuming, eject the disk and wait for observed removal before reinserting.
- The physical status line displays the medium's format and nominal capacity when available. If Windows only exposes filesystem capacity, that value is labeled `VOLUME`.
- After a successful request, reopen the launcher from the tray to launch again without ejecting. Each replay requires confirmation and a fresh match against the original manifest. The launcher cannot tell whether the game is still running. Neither ejection nor exiting Floppy Console stops the game.

## Development and testing

```powershell
dotnet build .\src\FloppyConsole
dotnet test .\tests\UnitTests
dotnet run --project .\tests\Simulation
dotnet run --project .\tests\Simulation -- --window
dotnet run --project .\tests\Simulation -- --window --english
powershell -NoProfile -File .\tests\Simulation\Test-SteamExporter.ps1
```

Deterministic unit tests also exercise individual monitor polls, injected reader failures and fake launch requests without accessing Steam. The simulation check covers the sample cartridge, a second game, invalid AppIDs, duplicate prompt suppression, ejection/reinsertion and media descriptions. It also reports whether an immediate swap was observed.

The window check requires a Windows desktop. It covers manual and tray startup with and without the splash, X to hide and F10 to exit. Cartridge Manager checks use a simulated library and verify that searching, entering a title and refreshing leave a pending offer intact. Temporary folders cover single and bulk exports, cancellation, read-back, dry-run verification, reinsertion, overwrite, invalid data and writing while paused. The window check also verifies the localized splash, block animation, automatic dismissal and early dismissal on a disk error. It also exercises the tray, confirmation button, launch animation, chime playback request and return to the tray in dry run. The settings checks use a temporary file and a fake Windows startup registration. They cover F1, cancel, save, reopen and stale cartridge rejection with the animation disabled. Do not interact with the application while the automated desktop check is running. Manual interaction can change window visibility and invalidate the check. Failure diagnostics include window state, request count, visibility transitions and event log.

| Path | Purpose |
| --- | --- |
| `src/FloppyConsole/` | WPF desktop application, monitor and cartridge validation |
| `src/FloppyConsole/Assets/` | Application icon |
| `src/FloppyConsole/Audio/` | Embedded launch and disk-error sounds |
| `scripts/` | Interactive Steam cartridge exporter |
| `cartridges/` | Local generated manifests (Git-ignored) |
| `tests/Simulation/Fixtures/` | Independent automated test fixture |
| `tests/Simulation/` | Hardware-free monitor and desktop checks |
| `AGENTS.md` | Project conventions and instructions for coding agents |

## CI and manual releases

GitHub Actions runs the Windows build, MSTest unit tests, monitor simulation, isolated Steam exporter fixtures, package smoke check and locked release-tool installation automatically on pushes and pull requests targeting main. CI uses commit-pinned actions and cancels superseded push/PR checks; manual release runs are not canceled. Unit test reports are uploaded as TRX artifacts. The interactive desktop check is run separately on a Windows desktop.

Releases are never triggered automatically by a push or merge. Maintainers can open [Actions → Release](https://github.com/Tzune85/floppy-console/actions/workflows/release.yml), choose **Run workflow**, select `main` and **uncheck `dry_run` to publish**. The workflow re-runs CI first; failed checks block publication.

The `dry_run` checkbox is enabled by default for a release preview. A successful preview does **not** create a tag, build a versioned release ZIP for publication, or publish a GitHub Release. Its CI prerequisite now builds and smoke-tests a separate disposable package at version `0.0.1`. Confirm that the `Publish release` step ran rather than being skipped. This workflow input is independent of the application's `--dry-run` command-line flag.

Semantic-release calculates the version from Conventional Commits and Git tags, generates release notes, builds a versioned self-contained Windows x64 ZIP, then creates the GitHub release. Release tooling is installed with Node.js 24 and `npm ci` from `package-lock.json` (semantic-release is pinned to 25.0.9). Use `npm run release:check` after `npm ci` to verify the installed and locked semantic-release version. The manual preview step calls `npm run release:preview`, whose script includes `--dry-run` directly rather than forwarding flags through PowerShell. No npm package is published. `feat:` triggers a minor release, `fix:` a patch, and `BREAKING CHANGE:` a major release after the initial release. If no version tag exists, the normal first version is 1.0.0. Documentation and test-only commits normally do not trigger a new release.

For local package testing only (no GitHub publication):

```powershell
.\scripts\Publish-Release.ps1 -Version 0.1.0
```

The archive is created under `dist/`, which is ignored by Git. The script extracts the ZIP to a temporary directory, verifies the required files and executes the extracted EXE with `--package-check <version>` to check the assembly version, WPF icon and embedded audio resources. The check never monitors a drive, plays audio or launches Steam. A failing check aborts packaging; the failed archive is removed. The smoke check also verifies both Italian and English resources are present. The UI displays the assembly version (local baseline `v0.1.0`, overridden by the package version). Remove the existing versioned staging directory explicitly before rebuilding the same version. CI passed for PR #1 (Windows build, unit tests including nine new regression tests, and monitor integration simulation). The maintainer also passed the local WPF desktop check before the diagnostic-only follow-up commit, built and exercised the standalone EXE in folder dry-run mode, checked duplicate-instance rejection, and confirmed that pausing stops the empty reader's periodic click. CI and the maintainer's Windows desktop dry-run check also passed for PR #2, including safe title rendering, BOM support, AppID preview and stale cartridge rejection. The initial semantic-release preview passed. The manual release workflow published v0.4.0. Validation of the downloaded release asset and the full physical floppy workflow remain pending. A real Steam launch of No Man's Sky from a simulated cartridge folder succeeded on Windows 11.

## Roadmap

- [x] Retro launcher UI, custom window chrome and icon.
- [x] Silent two-second startup splash with assembly version and animated blocks.
- [x] Launch animation, chiptune and disk-error feedback.
- [x] Steam manifest support and folder simulation.
- [x] Monitor stability and testability (P0/P1, PR #1).
- [x] Initial empty USB reader check: A: recognized, polling activity and pause observed.
- [x] Compatibility fixes (P2, PR #2): UTF-8 BOM, safe title display and AppID before confirmation; CI and local WPF dry-run check passed.
- [x] Release/CI improvements (P3, PR #3): assembly version, package smoke check, pinned actions/SDK policy, CI concurrency and npm lockfile implemented. Local Windows desktop test, extracted package smoke check (0.0.1), npm ci and explicit release-tool version check passed. CI passed at 55a28b6.
- [x] Validate the updated manual release workflow with a dry run on main (run 49616518087 passed; predicted v0.1.1, tag creation and publication skipped).
- [x] Maintainability (P4, PR #4): Italian/English launcher resources, session-ending cleanup, exporter edge cases and tooling. CI passed at 2dbc4b6 (run 49632699604), including packaging with the license. Maintainer passed both local WPF desktop modes, Windows PowerShell exporter fixtures, real Steam discovery across C:, D: and E: (21 manifests created, zero failures), and a Windows logoff/login test with the standalone launcher in the tray. Logoff completed promptly and the launcher was no longer running after login. Logoff during an active native disk read or launch was not tested.
- [x] GNU GPL v3.0 license and optional community funding configured.
- [x] Write a physical cartridge, eject and reinsert it, then manually launch again from the tray with the disk still inserted.
- [ ] Test disk swaps, unformatted disks and media-change notifications. Minimize mechanical polling.
- [x] Validate live Steam launching from a simulated cartridge folder (No Man's Sky, Windows 11).
- [ ] Validate live launch and ejection with a physical floppy, including keeping a running game open.
- [x] Verify automated CI and manual semantic-release preview.
- [ ] Publish and verify the downloadable Windows package.
- [x] Standalone PowerShell Steam cartridge exporter (initial Windows multi-library test passed).
- [x] Persistent settings for the reader, language, startup splash, sounds and launch animation.
- [x] Optional automatic game launch on new insertions. WPF dry-run checks cover sign-in with a disk present, manager use, duplicate suppression, replay and a changed manifest.
- [x] The maintainer verified automatic game launch on insertion with a physical floppy.
- [ ] Verify the manual prompt with a floppy already present at startup on physical hardware.
- [x] The maintainer verified optional Windows startup with the development build and the standalone EXE from a locally built 0.4.0 ZIP.
- [x] Show the launcher on manual startup and keep it in the tray at Windows sign-in with `--tray`.
- [x] Cartridge Manager with Steam discovery, title/AppID search, manual entry and a JSON preview.
- [x] Export individual cartridges or the full Steam library, and read, write and verify a simulated cartridge with monitor coordination.
- [x] Add an experimental removable-drive destination with confirmation, read-back and dry-run verification. Test with simulated volumes.
- [ ] Verify F6 inspection, overwrite confirmation and F9 dry-run checks on physical media.
- [ ] Per-cartridge artwork and printable floppy labels.
- [x] GOG discovery, shared manager and launch target checks using local Windows installer registrations.
- [x] The maintainer verified a live GOG launch with a physical floppy.
- [ ] Verify GOG automatic launch on insertion and replay from the tray separately on physical media.
- [ ] Evaluate other launchers using locally configured launch targets.
- [ ] Optional 3D-printable reader mount/enclosure (hardware measurements required).

These are proposed directions, not features already available.

## Contributing

Issues and contributions are welcome. For hardware reports, include the reader model, Windows version, drive classification/letter, disk format and relevant log output. Never include private paths or personal data unnecessarily.

## License

Copyright (c) 2026 Tzune85 and contributors.

Floppy Console is free software licensed under the [GNU General Public License, version 3](LICENSE) (GPL-3.0-only). You may use, modify and redistribute it under the terms of that license. The program is provided without warranty, as described in the license. Third-party components retain their own licenses.

For each GPL-licensed binary release, the corresponding Floppy Console source code and build scripts are available at the matching version tag in [GitHub Releases](https://github.com/Tzune85/floppy-console/releases), without charge. The Windows ZIP includes the license.

## Support the project

Floppy Console is a free, open-source passion project. If you enjoy bringing physical media back to modern gaming, consider [buying me a coffee](https://buymeacoffee.com/tzune85). Donations are entirely optional; they do not unlock features or give preferential access. Contributions, bug reports and feedback are equally welcome.

Floppy Console is an independent project and is not affiliated with Steam or Valve.
