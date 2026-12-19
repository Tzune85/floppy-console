# AGENTS.md — Floppy Console

## Product vision

**Modern games. Retro rituals.**

Floppy Console turns physical 3.5-inch floppy disks into game cartridges for modern Windows PC gaming. The floppy stores a declarative game identifier, not the game itself. Preserve the tactile ritual: insert, identify, confirm, animate, play.

## Architecture and conventions

- Use C#, .NET 10, WPF and minimal dependencies. Obtain maintainer approval before changing the stack or adding external packages.
- Keep the existing separation between cartridge validation (`Cartridge.cs`), media monitoring (`CartridgeMonitor.cs`), media descriptions (`DriveMedia`), command-line options (`MonitorOptions.cs`) and desktop UI (`MainWindow.xaml` and code-behind).
- Keep disk access and potentially blocking work off the UI thread; marshal UI updates through the dispatcher. Respect cancellation and dispose resources.
- Preserve the single-instance mutex per Windows session (including live and dry-run modes). Route monitoring and launch revalidation through the shared `DriveAccess` gate with `IDriveProbe`; bound each device wait to ten seconds without assuming that native I/O has been canceled. Do not start overlapping device operations while an abandoned read is still running.
- Keep Steam and GOG dispatch in `LaunchService` through `ILauncher`. Honor cancellation before dispatch; do not erase a successful request because cancellation arrives afterward. Deduplicate reader errors, preserve valid pending offers on transient errors, and ignore reports from stopped monitor generations. Geometry is optional and best-effort.
- Preserve the folder simulation and dry-run mode so development does not require a physical reader or actual game launches.
- Keep changes focused. Do not rewrite working components unnecessarily or commit unrelated changes, build output or personal configuration.

## UI identity and interaction

- Preserve the established DOS-inspired visual identity: navy backgrounds, aqua accents, amber cartridge title, cream pixel-art wordmark, Consolas text and square borders.
- Display the application assembly version, not a hardcoded UI label. Development builds use the project baseline; packaging overrides it with the semantic-release version.
- Keep the custom dark title bar, application/tray icon, tagline and keyboard shortcut footer. Preserve window dragging, resizing, maximize/restore, keyboard access and DPI behavior.
- Manual startup opens the launcher after the optional silent, non-activating two-second splash. Explicit Windows sign-in registration passes `--tray` to keep it hidden. Start monitoring immediately and dismiss the splash if the launcher opens. Show the launch prompt on a valid insertion by default. Respect Windows focus restrictions. Closing the launcher hides it. F10 exits. Windows session ending uses the same idempotent cancellation/tray cleanup without waiting for native I/O. Never block logoff or terminate games.
- Enter confirms manual launch, F2 pauses/resumes monitoring. Preserve the short block animation, launch chime and distinct disk-error feedback.
- Show the `DRY RUN` badge only when real launching is disabled. Normal live mode has no badge; do not make a status label look like a clickable control.
- Avoid cosmetic effects that compromise readability or responsiveness. Keep artwork crisp. Preserve the existing visual hierarchy instead of duplicating the wordmark in the title bar.
- The launcher supports Italian (default) and English with `--language it|en`; choose the culture once before creating windows/workers. Keep app-owned UI and error strings in both `UiStrings.resx` and `UiStrings.en.resx`. DOS technical labels, the brand and manifest values remain language-neutral. F1 and the tray open per-user settings. CLI drive and language overrides apply only to the current process. Keep launch modes and simulation paths out of settings, and never register Windows startup from the settings file.

## Cartridge contract and safety

- Read only the root `cartridge.json` manifest for launch identification. Version 1 accepts a non-blank title of at most 100 characters, platform steam or gog (case-insensitive), a positive unsigned 32-bit appId and a maximum manifest size of 4 KiB.
- Accept UTF-8 manifests with or without a BOM; count all bytes, including the BOM, toward the 4 KiB limit. Preserve the original title and record equality for revalidation. Use `DisplayTitle` in the UI and tray to collapse control/whitespace and remove invisible formatting, without changing ordinary Unicode letters. Show the platform and game ID before confirmation, including the fixed URI in the Steam tooltip. Clear stale target information on ejection, pause, error or a completed attempt. The manifest title is not verified against the installed game.
- Never execute arbitrary commands, scripts, executables or URLs provided by removable media. Construct the fixed Steam URI from the validated AppID. Resolve GOG IDs from machine-wide GOG installer registrations on every launch and F9 verification. Only use registered executables and working directories within the local game folder on a fixed drive without reparse points. Future platforms must resolve through locally configured, validated launch targets.
- Physical drive mode is live by default (including double-clicking the published EXE). `--dry-run` disables actual launches. `--test-folder` defaults to dry run unless explicitly overridden by `--live`. Reject conflicting launch flags. Re-read and validate the cartridge immediately before every request, manual or automatic.
- Require confirmation by default. The F1 automatic launch preference is off by default and only applies to a new empty-to-ready transition observed during monitoring. Keep disks already present at startup (including sign-in), pending offers, insertions detected with Cartridge Manager open and tray replays manual.
- Offer at most one prompt or automatic attempt per observed insertion. After a successful request, reopening from the tray allows another manual confirmation and revalidation of the original cartridge. Do not rearm on pause/resume alone. Never terminate a running game automatically when its disk is removed.
- Never format a disk. Physical writing requires an explicit action on the configured removable drive. Show the destination, confirm any overwrite and verify the resulting manifest by reading it back.

## Physical reader constraints

- Physical USB floppy behavior is experimental until tested on actual hardware.
- The current monitor checks removable-drive readiness every five seconds (one second for simulation) and requires two consecutive absent probes before rearming. Preserve duplicate suppression and document any change to these semantics.
- Do not introduce frequent mechanical reads, aggressive retries or fixed/network-drive probing. Prefer reliable media-change notifications if hardware testing demonstrates support; retain a conservative fallback.
- Quick swaps may be missed. Do not assume a readiness error proves physical ejection. Treat driver media descriptions as optional; never invent format or capacity.
- A detected invalid disk should produce one clear error per observed insertion. Keep the application responsive during slow or failed disk access.

## Validation

From the repository root on Windows with .NET 10 SDK:

```powershell
dotnet build .\src\FloppyConsole
dotnet test .\tests\UnitTests
dotnet run --project .\tests\Simulation
dotnet run --project .\tests\Simulation -- --window
dotnet run --project .\tests\Simulation -- --window --english
powershell -NoProfile -File .\tests\Simulation\Test-SteamExporter.ps1
```

- Run the build and simulation checks before and after relevant changes. The window check requires a Windows desktop; do not interact with the window while the automated check runs. Use its failure diagnostics to distinguish visibility problems from launch-count failures.
- Cover valid and invalid manifests, duplicate suppression, ejection/reinsertion, quick swaps, cancellation and dry-run behavior when modifying monitoring or launch logic. Automated integration and desktop tests must explicitly pass `--dry-run`; unit tests must verify the live physical default and dry-run override without launching Steam.
- Test visual changes at different window sizes and DPI scales when possible.
- Report exactly what was run and what passed or failed. Do not claim physical compatibility, real launch success or audible playback from simulation alone.
- Keep README.md synchronized with actual behavior, commands, limitations and roadmap.

## Licensing and funding

- Project-owned code is licensed under GNU GPL version 3 only; retain copyright and license notices and respect third-party licenses. Do not silently relicense code or third-party components.
- Every GPL-licensed binary package must include the exact project LICENSE. Keep corresponding source code and build scripts available without charge via the matching release tag; check applicable third-party notices for self-contained runtime components before publication.
- Funding is voluntary: GitHub Sponsor via `.github/FUNDING.yml` and the README link to https://buymeacoffee.com/tzune85. A discreet About link may be added when that UI exists; no paid features, advertising, telemetry, or donation prompts.

## CI and release policy

- CI runs automatically for pushes and pull requests targeting main on a Windows runner: build, MSTest unit tests, monitor simulation, isolated Steam exporter fixtures on Windows PowerShell 5.1, package smoke check, locked release-tool installation and TRX report. Pin actions to verified commit SHAs; use the stable .NET 10 SDK policy in `global.json` and Node.js 24. Superseded push/PR CI may be canceled, manual release CI must not be canceled. Unit test dependencies are allowed only in the test project. The WPF desktop check remains a separate local test.
- **Never publish releases automatically on push, pull request or tag.** Only the maintainer may initiate the Release workflow manually on main using workflow_dispatch. The workflow defaults to a semantic-release dry run; disable dry_run deliberately to publish.
- Re-run CI before releasing. A failed test or packaging failure must block publication. CI packages a disposable version `0.0.1`; the semantic-release prepare hook separately packages the calculated release version. Both verify the extracted ZIP and run the self-contained EXE with `--package-check <version>`, including both language resources, with no monitoring, UI, sound playback or Steam requests. Preserve that explicit diagnostic mode and keep ordinary startup defaults unchanged. Use full Git history and tags to calculate the next version.
- Follow Conventional Commits: feat for functionality, fix for bug fixes, BREAKING CHANGE for breaking changes, docs/test/ci/chore for non-release changes.
- The published EXE must start in live physical-drive mode without command-line arguments. Dry-run application tests and the semantic-release dry_run input are separate concepts. Do not change runtime defaults based on build configuration.
- semantic-release handles version selection, tags and GitHub release notes; no npm package is published. Pin semantic-release and commit its npm lockfile; install with `npm ci` rather than `npx` fetching dependencies on every release. Do not fabricate a lockfile; regenerate using npm when changing the tooling. Use `npm run release:check` to assert declared, locked and installed versions agree. Use `npm run release:preview` (with the dry-run flag embedded in the script), never forward the publication safety flag through PowerShell. The prepare hook builds a self-contained win-x64 package with the calculated version and the exporter script.
- Do not create a release or version tag on the maintainer's behalf without an explicit request. Without an existing release tag, semantic-release normally starts at 1.0.0; discuss any desired 0.x baseline with the maintainer.
- Keep generated packages and test results out of Git. Do not claim CI or publication has passed until the corresponding workflow result has been checked.

## Development roadmap and pending backlog

Use this backlog to retain the product discussions across coding sessions. The existing v0.1 launcher, custom chrome, icon, tagline, launch animation, chiptune, error feedback and folder simulation are the baseline, not tasks to recreate. All unchecked items below are pending work or proposals; inspect the current code and tests before starting a task. Do not mark an item complete until its acceptance criteria are met.

### Phase 1 — Hardware validation and first live release

- [x] DOS startup splash with assembly version and animated blocks. Local Italian and English WPF dry-run checks passed for automatic dismissal and early dismissal on disk error.

- [x] P0/P1 stability and testability review fixes merged in PR #1: single instance, bounded/serialized I/O, cancellation and reader-error handling, injectable probe/launcher and regression tests.
- [x] Validation of P0/P1: PR CI passed; maintainer passed the Windows desktop simulation before the diagnostic-only follow-up, built a local standalone EXE, verified folder dry-run with a single logged request and duplicate-instance rejection.
- [x] Initial empty-reader check: Windows 11 recognized A:; live physical monitoring was responsive, an audible click occurred roughly every five seconds, and F2 pause stopped it. The front LED was off with no disk inserted. No physical media or real game launch was tested.
- [ ] Investigate whether the reader/driver reports actual insertion and ejection via `WM_DEVICECHANGE` or another media-change notification before replacing polling. Test with physical media, measure click/LED behavior and record the exact reader model; retain a conservative fallback. Consider a configurable poll interval in settings if notifications are unreliable.
- [x] P2 compatibility (PR #2): UTF-8 BOM with size limit preserved, safe title display and AppID preview implemented with regression tests. Windows CI and maintainer's local WPF dry-run check passed, including stale cartridge rejection. Optional media description failure handling was already implemented in P0/P1. Physical media validation remains pending.
- [x] P3 release/CI (PR #3): assembly-derived displayed version, extracted-package smoke check, verified action SHA pins, stable SDK policy, CI concurrency and npm lockfile implemented. Maintainer passed local desktop simulation, package smoke check (0.0.1), npm ci and explicit release-tool version check. CI passed at 55a28b6.
- [x] Updated manual release preview on main passed (run 49616518087, semantic-release 25.0.9 predicted 0.1.1; tag and publication skipped). Node 20 action-runtime and punycode deprecation warnings are non-blocking; review later. No publication until explicitly requested by the maintainer.
- [x] P4 maintainability (PR #4): IT/EN resource localization, Windows session-ending cleanup, exporter edge cases and `.editorconfig`. CI passed at 2dbc4b6 (run 49632699604), including the exact GPL LICENSE package check. Maintainer passed local Italian and English WPF simulations, PowerShell exporter fixtures, real discovery across C:, D: and E: (21 manifests, zero failures), and standalone launcher logoff/login with the app in the tray: session ended promptly and the app was closed after login. Logoff during active native I/O or launch remains untested.
- [x] Maintainer selected GNU GPL v3.0 (GPL-3.0-only); add verbatim LICENSE and optional Buy Me a Coffee funding at https://buymeacoffee.com/tzune85.

- [x] The maintainer confirmed writing a physical cartridge on A:, ejection, reinsertion and manual replay from the tray with the same floppy still inserted.
- [ ] Test swaps, blank disks, unreadable disks and malformed manifests using the actual USB floppy reader.
- [ ] Complete motor/LED and readiness checks with real media, including blank/unformatted disks. Do not assume the empty-reader click identifies a specific mechanical part or proves media compatibility.
- [x] Validate an actual Steam launch on Windows 11 with explicit confirmation using `--test-folder ... --live`: the maintainer successfully launched No Man's Sky (AppID 275850) and confirmed that closing the game leaves the consumed cartridge state intact.
- [ ] Validate the full physical live-launch workflow, tray return and that physical ejection does not affect a running game.
- [ ] Verify keyboard shortcuts, focus behavior, tray lifecycle and custom window chrome at different DPI scales and window sizes.
- [ ] Validate the Windows single-file release package and manual semantic-release workflow end to end. Unit test/CI/release configuration exists; verify the workflow results before marking it complete.
- [ ] Update README with verified hardware/live behavior and a screenshot of the live version. The maintainer explicitly wants to add the public screenshot only once the live version is ready.

Physical tests require the maintainer's hardware. Do not block hardware-independent development on these tests, and do not claim they passed based on folder simulation.

### Standalone cartridge generator — bridge to Cartridge Manager

- The interactive PowerShell helper `scripts/Export-SteamCartridges.ps1` exports version 1 manifests from local Steam libraries. It detects Steam's registered libraries and allows manual paths and library selection, including across multiple fixed drives.
- [x] Improved helper validated on Windows PowerShell: isolated fixtures passed in CI and locally for scoped VDF, escaped/Unicode titles, duplicate AppIDs, invalid/uninstalled manifests, existing exports and empty libraries. Maintainer repeated discovery on three real Steam libraries with 21 manifests created and zero failures. Output remains UTF-8 without BOM. Explicit `-LibraryPath` bypasses discovery; output must stay on a local fixed drive and must not traverse existing directory reparse points (junctions/symlinks). Preserve no-overwrite semantics and stage new files before renaming.
- Keep generated personal game manifests under the root `cartridges/` directory, excluded by `.gitignore`. Never commit personal library inventories or generated files; do not overwrite existing output silently.
- Do not scan entire disks recursively, download game data or write floppies from this helper. The current manifest-based export can include non-game Steam apps; document this limitation.
- The public `samples/` directory is intended for removal by the maintainer. Automated simulation uses its own fixture in `tests/Simulation/Fixtures/`; keep tests and instructions independent of the public samples and personal exports.

### Phase 2 — Settings, localization and interaction polish

- [x] Persistent per-user preferences with a DOS settings window accessible via F1, the launcher footer and the tray menu.
- [x] Select the reader letter for the next start. Preserve CLI overrides and dry-run testing.
- [x] The maintainer verified opt-in Windows startup with the development build and the standalone EXE extracted from the local 0.4.0 ZIP. After reboot, one responsive instance matched the registered EXE. Desktop simulations use a fake registration.
- [x] Independent sound, launch animation and splash toggles, all enabled by default.
- [x] Persist language selection for the next start and localize settings in Italian and English. Desktop simulations passed in both languages. Keep future manager UI bilingual.
- [ ] Add a visual drive-status LED reflecting real reading activity and a subtle blinking cursor after the latest event. Avoid misleading activity indicators.
- [ ] Consider optional fullscreen mode (F11), gamepad-friendly navigation and Steam Big Picture integration. Preserve normal window and keyboard behavior.

### Phase 3 — Cartridge Manager

Build a separate management view/window using the same DOS-inspired visual language. Keep the insertion/launch prompt small and focused.

- [x] Discover installed Steam apps across local fixed-drive libraries, with manual title/AppID entry. Tested with isolated VDF/ACF fixtures and local discovery.
- [x] F3 and the tray open a separate bilingual manager with search by title/AppID, a version 1 cartridge preview and explicit JSON copy.
- [x] Ctrl+E exports the current preview or the entire Steam library without overwriting existing files.
- [x] F6 reads, F7 writes with explicit confirmation and read-back, and F9 dry-runs a folder cartridge. Simulation and export use fixed local subfolders only. The monitored destination shares DriveAccess and preserves pause state. Suppress the insertion only after a successful Move or Replace, before read-back and before releasing the gate, even if the UI stopped waiting.
- [x] Add a physical destination restricted to the configured removable drive. Volume checks and manual replay are covered with simulated devices.
- [ ] Read Cartridge: inspect the inserted disk and display its manifest, game title, platform, AppID and validation status.
- [x] Create a version 1 manifest on a physical floppy with destination confirmation and automatic read-back. The maintainer confirmed successful writing.
- [ ] Verify cancellation and confirmed replacement of an existing manifest on a physical floppy, including read-back. Never format a disk.
- [ ] Test Cartridge: verify manifest readability and validity, with an explicit dry-run launch check. Distinguish a valid manifest from a comprehensive physical-media health test.
- [ ] Coordinate the manager with the background monitor so writing or testing a disk does not unexpectedly trigger a game or competing mechanical reads.

Acceptance: a user can select an installed Steam game, create its cartridge, verify it, eject it and insert it again to obtain the correct launch prompt without manually editing JSON. Support folder simulation for the same workflow where practical.

### Phase 4 — Physical collection and presentation

- [ ] Allow optional per-game pixel artwork to replace the generic diskette in the launch prompt; preserve the generic image as a fallback.
- [ ] Evaluate storing small artwork on the floppy versus caching it locally. Keep the manifest backward compatible, disk reads limited and the 1.44 MB capacity in mind. Validate image size and format before decoding.
- [ ] Add a Label Maker to the Cartridge Manager: preview and export printable 3.5-inch floppy labels with game title and artwork. Exact label dimensions and print layout should be confirmed before finalizing. Use user-provided or appropriately licensed artwork for distribution.
- [ ] Design an optional 3D-printable removable reader support/enclosure once the actual reader dimensions, cable exit, eject button, LED position and mounting location are supplied. Keep the reader accessible and avoid permanent case modifications. This is a separate hardware deliverable, not a software dependency.

### Phase 5 — Additional platforms and optional features

- [x] Add GOG to the DOS manager, cartridge format, verification and launch flow. Local discovery detected three registered GOG games and verified their executable paths. WPF dry runs cover mixed libraries, GOG writing, reading, verification, automatic launch and replay.
- [x] The maintainer verified a live GOG launch with a physical floppy.
- [ ] Verify GOG automatic launch on insertion and replay from the tray separately on physical media.
- [ ] Evaluate locally configured launch targets for Epic, standalone games (including Star Citizen) and emulators/ROMs. Do not accept arbitrary executable paths, commands or URLs from a floppy; resolve declarative identifiers through a local allowlist.
- [ ] Consider local launch history and support for multiple readers, with independent insertion state and no duplicate launches.
- [x] Maintainer-approved automatic game launch for new insertions only, opt-in through F1 with independent animation and sound preferences. The maintainer verified automatic launch with a physical floppy. WPF dry-run tests cover manual confirmation for a disk already present at startup.
- [ ] Consider optional CRT/scanline styling only if explicitly requested; keep the clean current design as default.
- [ ] The previously discussed exit-on-ejection idea is deferred and not approved. The current policy remains: never automatically terminate a running game on disk removal.

## Working through the backlog

- Prefer small, independently testable changes. Hardware-independent features may be developed while awaiting the reader.
- Start with the requested task; do not implement the whole roadmap automatically. Proposed features and phase ordering are not authorization to change scope, safety defaults or architecture.
- Update the relevant checklist and README when a feature is actually implemented and verified; leave uncertain items unchecked and record blockers in the handoff.
- Keep the first live release focused on reliable cartridge identification and launching; management, labels and broader integrations can follow incrementally.
