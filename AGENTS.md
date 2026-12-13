# AGENTS.md — Floppy Console

## Product vision

**Modern games. Retro rituals.**

Floppy Console turns physical 3.5-inch floppy disks into game cartridges for modern Windows PC gaming. The floppy stores a declarative game identifier, not the game itself. Preserve the tactile ritual: insert, identify, confirm, animate, play.

## Architecture and conventions

- Use C#, .NET 10, WPF and minimal dependencies. Obtain maintainer approval before changing the stack or adding external packages.
- Keep the existing separation between cartridge validation (`Cartridge.cs`), media monitoring (`CartridgeMonitor.cs`), media descriptions (`DriveMedia`), command-line options (`MonitorOptions.cs`) and desktop UI (`MainWindow.xaml` and code-behind).
- Keep disk access and potentially blocking work off the UI thread; marshal UI updates through the dispatcher. Respect cancellation and dispose resources.
- Preserve the folder simulation and dry-run mode so development does not require a physical reader or actual game launches.
- Keep changes focused. Do not rewrite working components unnecessarily or commit unrelated changes, build output or personal configuration.

## UI identity and interaction

- Preserve the established DOS-inspired visual identity: navy backgrounds, aqua accents, amber cartridge title, cream pixel-art wordmark, Consolas text and square borders.
- Keep the custom dark title bar, application/tray icon, tagline and keyboard shortcut footer. Preserve window dragging, resizing, maximize/restore, keyboard access and DPI behavior.
- Start in the notification area; show the launch prompt on a valid insertion. Respect Windows focus restrictions. Closing the window hides it; F10 exits.
- Enter confirms launch, F2 pauses/resumes monitoring. Preserve explicit confirmation, short block animation, launch chime and distinct disk-error feedback.
- Avoid cosmetic effects that compromise readability or responsiveness. Keep artwork crisp. Preserve the existing visual hierarchy instead of duplicating the wordmark in the title bar.
- The current UI is Italian; English/Italian localization is planned. Keep new user-visible strings amenable to localization.

## Cartridge contract and safety

- Read only the root `cartridge.json` manifest for launch identification. Version 1 accepts a non-blank title of at most 100 characters, platform steam (case-insensitive), a positive unsigned 32-bit AppID and a maximum manifest size of 4 KiB.
- Never execute arbitrary commands, scripts, executables or URLs provided by removable media. Construct the fixed Steam URI from the validated AppID. Future platforms must resolve through locally configured, validated launch targets.
- Keep dry run as the default. Actual launch requires explicit `--live` and user confirmation. Re-read and validate the cartridge immediately before requesting launch; do not launch from a stale prompt.
- Offer at most one launch attempt per observed insertion. Do not rearm on pause/resume alone. Never terminate a running game automatically when its disk is removed.
- Do not format, overwrite or write to a physical disk without explicit user action. A future writer must show the destination, confirm destructive changes and verify the resulting manifest by reading it back.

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
dotnet run --project .\tests\Simulation
dotnet run --project .\tests\Simulation -- --window
```

- Run the build and simulation checks before and after relevant changes. The window check requires a Windows desktop.
- Cover valid and invalid manifests, duplicate suppression, ejection/reinsertion, quick swaps, cancellation and dry-run behavior when modifying monitoring or launch logic.
- Test visual changes at different window sizes and DPI scales when possible.
- Report exactly what was run and what passed or failed. Do not claim physical compatibility, real launch success or audible playback from simulation alone.
- Keep README.md synchronized with actual behavior, commands, limitations and roadmap.

## Priorities

1. Validate real USB floppy insertion/ejection, motor activity and live Steam launching.
2. Build Cartridge Manager: Steam library discovery, safe manifest writing and read-back verification.
3. Add persistent settings, startup opt-in and English/Italian localization.
4. Add per-cartridge artwork and printable labels.
5. Consider other launchers through local allowlisted targets and an optional 3D-printable reader enclosure once hardware dimensions are available.

These are proposed priorities, not authorization to implement unrelated features in the current task. Preserve the small, reliable MVP and follow the maintainer's explicit requests first.
