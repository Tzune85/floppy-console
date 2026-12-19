using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FloppyConsole;

if (args.Contains("--window"))
{
    WindowChecks.Run(args.Contains("--english"));
    return;
}

if (DriveMedia.DescribeMediaType(2) != "3.5\" HD  │  1.44 MB" ||
    DriveMedia.DescribeMediaType(5) != "3.5\" DD  │  720 KB" ||
    DriveMedia.DescribeMediaType(11) is not null)
    throw new InvalidOperationException("Unexpected description for a Windows media type.");

var workspace = Directory.CreateTempSubdirectory("floppy-simulation-");
var slot = Path.Combine(workspace.FullName, "drive");
var sample = Path.Combine(AppContext.BaseDirectory, "sample.json");
var first = Prepare("first", File.ReadAllText(sample));
var second = Prepare("second", """{"version":1,"title":"Portal","platform":"steam","appId":400}""");
var invalid = Prepare("invalid", """{"version":1,"title":"Invalid","platform":"steam","appId":0}""");
var reports = new ConcurrentQueue<DriveUpdate>();
var options = MonitorOptions.Parse(["--test-folder", slot, "--dry-run"]);
if (!options.IsSimulation || options.Live) throw new InvalidOperationException("Expected a dry-run simulation.");
using var stop = new CancellationTokenSource();
var monitor = new CartridgeMonitor(options, reports.Enqueue);
var worker = monitor.RunAsync(stop.Token);

try
{
    await WaitFor(DriveState.Waiting);
    Directory.Move(first, slot);
    await WaitFor(DriveState.Ready, appId: 1091500);
    Directory.Move(slot, first);
    await WaitFor(DriveState.Ejected);
    Directory.Move(second, slot);
    await WaitFor(DriveState.Ready, appId: 400);
    await Task.Delay(TimeSpan.FromSeconds(2.5));
    VerifyOffer("Portal", "400", 1);

    Directory.Move(slot, second);
    await WaitFor(DriveState.Ejected, 2);
    Directory.Move(invalid, slot);
    await WaitFor(DriveState.DiskError);
    await Task.Delay(TimeSpan.FromSeconds(2.5));
    if (reports.Count(r => r.IsDiskReadError && r.Ready is null) != 1)
        throw new InvalidOperationException("Expected one read error for the invalid disk.");
    Directory.Move(slot, invalid);
    await WaitFor(DriveState.Ejected, 3);
    Directory.Move(first, slot);
    await WaitFor(DriveState.Ready, 2, 1091500);
    VerifyOffer("Cyberpunk 2077", "1091500", 2);
    if (reports.Any(r => r.MediaDescription is not null))
        throw new InvalidOperationException("Physical media details appeared in folder simulation.");
    if (reports.Count(r => r.Ready is not null) != 3)
        throw new InvalidOperationException("Unexpected cartridge offer count.");
    Console.WriteLine("Passed: sample and second game, no duplicate, invalid manifest, eject and reinsert.");

    Directory.Move(slot, first);
    Directory.Move(second, slot);
    await Task.Delay(TimeSpan.FromSeconds(3));
    int quickOffers = Count(DriveState.Ready, 400) - 1;
    Console.WriteLine($"Quick swap to Portal: {quickOffers} cartridge offer(s) observed.");
    if (quickOffers > 1) throw new InvalidOperationException("Duplicate offer on quick swap.");
}
finally
{
    stop.Cancel();
    try { await worker; }
    catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    workspace.Delete(recursive: true);
}

string Prepare(string name, string json)
{
    var directory = workspace.CreateSubdirectory(name);
    File.WriteAllText(Path.Combine(directory.FullName, "cartridge.json"), json);
    return directory.FullName;
}

int Count(DriveState state, uint? appId = null) => reports.Count(r => r.State == state && (appId is null || r.Ready?.AppId == appId));

async Task WaitFor(DriveState state, int count = 1, uint? appId = null)
{
    var elapsed = Stopwatch.StartNew();
    while (Count(state, appId) < count)
    {
        if (worker.IsCompleted) throw new InvalidOperationException("Monitor stopped.", worker.Exception);
        if (elapsed.Elapsed > TimeSpan.FromSeconds(8))
            throw new TimeoutException($"Waiting for {state}/{appId} ({count}). Log: {string.Join(", ", reports)}");
        await Task.Delay(25);
    }
}

void VerifyOffer(string title, string appId, int count)
{
    if (reports.Count(r => r.Ready?.LaunchTarget == "steam://rungameid/" + appId && r.Ready?.Title == title) != count)
        throw new InvalidOperationException($"Unexpected offer for {title}.");
}
