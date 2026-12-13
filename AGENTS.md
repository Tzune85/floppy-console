# Project instructions

Floppy Console is a Windows 11 desktop project. The goal is to start locally installed games by inserting physical 3.5-inch floppy disks containing a tiny declarative manifest.

- Use C# .NET 10, WPF, and minimal dependencies unless the user approves changes.
- Keep hardware access off the UI thread; support a simulated folder for hardware-free testing.
- Never execute arbitrary commands, scripts, executables, or URLs provided by removable media. Resolve game launch actions locally or build a fixed Steam URI from a validated positive AppID.
- Dry run by default. Launch once per observed insertion; no automatic game termination on removal.
- Avoid frequent mechanical disk reads. The initial readiness polling is experimental until tested on the actual USB drive.
- Before new features, build the existing project and verify simulation, then physical detection when possible. Report what was tested and what remains uncertain.
- Do not claim hardware compatibility before testing. Do not format, overwrite or write to a physical disk without explicit user action.
