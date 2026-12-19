using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FloppyConsole;

internal static class DriveMedia
{
    // Current medium, not the list of formats the drive supports (winioctl.h).
    private const uint IoctlDiskGetDriveGeometry = 0x00070000;

    [StructLayout(LayoutKind.Sequential)]
    private struct DiskGeometry
    {
        public long Cylinders;
        public uint MediaType;
        public uint TracksPerCylinder;
        public uint SectorsPerTrack;
        public uint BytesPerSector;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        nint security, FileMode disposition, uint flags, nint template);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, nint input, uint inputSize,
        out DiskGeometry geometry, int outputSize, out uint bytesReturned, nint overlapped);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool GetVolumeInformationW(string root, nint volumeName, uint nameLength,
        out uint serial, nint maxComponentLength, nint flags, nint fileSystemName, uint fileSystemNameLength);

    // Only the configured drive root is eligible. A volume serial helps detect
    // media changes between the confirmation and the write, including blank disks.
    internal static uint RemovableSerial(string root)
    {
        if (root.Length != 3 || !char.IsAsciiLetter(root[0]) || root[1] != ':' || root[2] != '\\')
            throw new InvalidDataException(UiText.Get("NotRemovable"));
        var drive = new DriveInfo(root);
        if (drive.DriveType != DriveType.Removable)
            throw new InvalidDataException(UiText.Get("NotRemovable"));
        if (!drive.IsReady || !GetVolumeInformationW(root, 0, 0, out var serial, 0, 0, 0, 0))
            throw new InvalidDataException(UiText.Get("MediaNotReady"));
        return serial;
    }

    public static string? ReadDescription(string root)
    {
        // Zero desired access is sufficient for a geometry query. Open only the selected volume.
        using var device = CreateFileW(@"\\.\" + root.TrimEnd('\\'), 0, FileShare.ReadWrite, 0, FileMode.Open, 0, 0);
        int size = Marshal.SizeOf<DiskGeometry>();
        if (!device.IsInvalid && DeviceIoControl(device, IoctlDiskGetDriveGeometry, 0, 0,
            out var geometry, size, out var returned, 0) && returned >= size &&
            DescribeMediaType(geometry.MediaType) is { } description)
            return description;

        // Generic USB drivers may expose only the mounted filesystem capacity.
        try
        {
            long bytes = new DriveInfo(root).TotalSize;
            return bytes > 0 ? FormattableString.Invariant($"VOLUME {bytes / 1048576d:0.##} MiB") : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    // MEDIA_TYPE values identify both the form factor and the nominal formatted size.
    internal static string? DescribeMediaType(uint mediaType) => mediaType switch
    {
        1 => "5.25\" HD  │  1.2 MB",
        2 => "3.5\" HD  │  1.44 MB",
        3 => "3.5\" ED  │  2.88 MB",
        4 => "3.5\"  │  20.8 MB",
        5 => "3.5\" DD  │  720 KB",
        6 => "5.25\"  │  360 KB",
        7 or 8 => "5.25\"  │  320 KB",
        9 => "5.25\"  │  180 KB",
        10 => "5.25\"  │  160 KB",
        13 => "3.5\"  │  120 MB",
        14 => "3.5\"  │  640 KB",
        15 => "5.25\"  │  640 KB",
        16 => "5.25\"  │  720 KB",
        17 => "3.5\"  │  1.2 MB",
        18 => "3.5\"  │  1.23 MB",
        19 => "5.25\"  │  1.23 MB",
        20 => "3.5\"  │  128 MB",
        21 => "3.5\"  │  230 MB",
        22 => "8\"  │  256 KB",
        23 => "3.5\"  │  200 MB",
        24 => "3.5\"  │  240 MB",
        25 => "3.5\"  │  32 MB",
        _ => null
    };
}
