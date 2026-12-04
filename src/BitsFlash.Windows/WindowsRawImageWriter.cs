using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using BitsFlash.Core;
using Microsoft.Win32.SafeHandles;

namespace BitsFlash.Windows;

/// <summary>
/// Arch-proven write path + harddisk-partition lock + early canary verify.
/// A ~3s "write" of a multi-GB ISO means the media is not accepting data (often fake-capacity USB).
/// </summary>
public sealed class WindowsRawImageWriter : IImageWriter
{
    // readonly (not const) so App logs the linked Windows DLL id, not a stale inlined compile-time value.
    public static readonly string EngineId = "raw-arch-canary-20261204";

    private const uint GenericWrite = 0x40000000;
    private const uint GenericRead = 0x80000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint FileFlagWriteThrough = 0x80000000;
    private const uint FsctlLockVolume = 0x00090018;
    private const uint FsctlDismountVolume = 0x00090020;
    private const uint IoctlDiskUpdateProperties = 0x00070140;

    private const int SectorAlign = 4096;
    private const int TrailingWipeBytes = 2 * 1024 * 1024;
    private const int CanaryBytes = 8 * 1024 * 1024;

    public async Task WriteImageAsync(
        string imagePath,
        UsbDriveInfo targetDrive,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!targetDrive.IsRemovable)
        {
            throw new InvalidOperationException("Refusing to write to a disk that was not detected as removable.");
        }

        var imageInfo = new FileInfo(imagePath);
        if (!imageInfo.Exists)
        {
            throw new FileNotFoundException("The selected image does not exist.", imagePath);
        }

        if (imageInfo.Length > targetDrive.SizeBytes)
        {
            throw new InvalidOperationException("The selected image is larger than the target USB drive.");
        }

        using var volumeLocks = LockAndDismountVolumes(targetDrive);
        var stopwatch = Stopwatch.StartNew();

        using var handle = CreateFile(
            targetDrive.DevicePath,
            GenericRead | GenericWrite,
            FileShareRead | FileShareWrite,
            IntPtr.Zero,
            OpenExisting,
            FileFlagWriteThrough,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the target physical drive. Run BitsFlash as administrator.");
        }

        using var device = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 1024 * 1024, isAsync: false);
        await using var source = File.OpenRead(imagePath);

        var buffer = new byte[1024 * 1024];
        var totalWritten = 0L;
        var canaryDone = false;
        int read;

        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var atEnd = source.Position >= source.Length;
            WritePayload(device, buffer, read, padToSector: atEnd);
            totalWritten += read;
            progress?.Report((double)totalWritten / imageInfo.Length * 0.45);

            if (!canaryDone && totalWritten >= CanaryBytes)
            {
                device.Flush(flushToDisk: true);
                FlushFileBuffers(handle);
                await VerifyPrefixAsync(source, device, CanaryBytes, cancellationToken);
                canaryDone = true;
            }
        }

        device.Flush(flushToDisk: true);
        FlushFileBuffers(handle);

        try
        {
            WipeTrailingRegion(device, targetDrive.SizeBytes, imageInfo.Length);
            device.Flush(flushToDisk: true);
            FlushFileBuffers(handle);
        }
        catch (Exception ex) when (ex is IOException or Win32Exception)
        {
            throw new InvalidOperationException(
                $"Image was written but trailing GPT wipe failed ({ex.Message}). " +
                "The USB may be failing or reporting a false capacity. Try another stick.",
                ex);
        }

        progress?.Report(0.5);

        // Full verify while write handle + volume locks are still held.
        source.Position = 0;
        device.Position = 0;
        await VerifyStreamAsync(source, device, imageInfo.Length, progress, cancellationToken);

        UpdateDiskProperties(handle);
        progress?.Report(1.0);

        var mbPerSec = totalWritten / Math.Max(1.0, stopwatch.Elapsed.TotalSeconds) / (1024 * 1024);
        if (mbPerSec > 250 && imageInfo.Length > 512L * 1024 * 1024)
        {
            throw new InvalidOperationException(
                $"USB write reported {mbPerSec:0} MB/s for a {imageInfo.Length / (1024 * 1024)} MB image — too fast to be real media. " +
                "This stick is likely fake-capacity or not accepting writes. Test with H2testw/F3 or use another USB.");
        }
    }

    private static void WritePayload(FileStream target, byte[] buffer, int count, bool padToSector)
    {
        if (!padToSector || count % SectorAlign == 0)
        {
            target.Write(buffer, 0, count);
            return;
        }

        var aligned = AlignUp(count, SectorAlign);
        var padded = new byte[aligned];
        Buffer.BlockCopy(buffer, 0, padded, 0, count);
        target.Write(padded, 0, aligned);
    }

    private static void WipeTrailingRegion(FileStream target, long diskSizeBytes, long imageLength)
    {
        if (diskSizeBytes <= imageLength)
        {
            return;
        }

        var wipeStart = Math.Max(imageLength, diskSizeBytes - TrailingWipeBytes);
        wipeStart = AlignDown(wipeStart, SectorAlign);
        if (wipeStart < imageLength)
        {
            wipeStart = AlignUp(imageLength, SectorAlign);
        }

        if (wipeStart >= diskSizeBytes)
        {
            return;
        }

        var zeros = new byte[SectorAlign];
        target.Position = wipeStart;
        while (target.Position + SectorAlign <= diskSizeBytes)
        {
            target.Write(zeros, 0, zeros.Length);
        }
    }

    private static async Task VerifyPrefixAsync(
        FileStream image,
        FileStream device,
        long prefixLength,
        CancellationToken cancellationToken)
    {
        var imagePos = image.Position;
        var devicePos = device.Position;

        image.Position = 0;
        device.Position = 0;

        try
        {
            var imageBuffer = new byte[1024 * 1024];
            var deviceBuffer = new byte[1024 * 1024];
            var verified = 0L;

            while (verified < prefixLength)
            {
                var toRead = (int)Math.Min(imageBuffer.Length, prefixLength - verified);
                var expected = await image.ReadAsync(imageBuffer.AsMemory(0, toRead), cancellationToken);
                var actual = device.Read(deviceBuffer, 0, expected);
                if (expected != actual || expected == 0 ||
                    !imageBuffer.AsSpan(0, expected).SequenceEqual(deviceBuffer.AsSpan(0, actual)))
                {
                    throw new InvalidDataException(
                        $"Early write canary failed at offset {verified}. " +
                        "The USB is not storing data (common with fake-capacity sticks). " +
                        "Arch (~1.3 GB) may still work on this stick; Fedora (~2.9 GB) often will not. Try another USB or run H2testw.");
                }

                verified += expected;
            }
        }
        finally
        {
            image.Position = imagePos;
            device.Position = devicePos;
        }
    }

    private static async Task VerifyStreamAsync(
        FileStream image,
        FileStream device,
        long imageLength,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var imageBuffer = new byte[1024 * 1024];
        var deviceBuffer = new byte[1024 * 1024];
        var totalVerified = 0L;

        while (totalVerified < imageLength)
        {
            var toRead = (int)Math.Min(imageBuffer.Length, imageLength - totalVerified);
            var expectedRead = await image.ReadAsync(imageBuffer.AsMemory(0, toRead), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var actualRead = device.Read(deviceBuffer, 0, expectedRead);

            if (expectedRead != actualRead)
            {
                throw new InvalidDataException("Post-write verification failed because the target drive returned a different byte count.");
            }

            if (expectedRead == 0)
            {
                throw new EndOfStreamException("Post-write verification failed because the image ended unexpectedly.");
            }

            if (!imageBuffer.AsSpan(0, expectedRead).SequenceEqual(deviceBuffer.AsSpan(0, actualRead)))
            {
                throw new InvalidDataException(
                    $"Post-write verification failed at byte offset {totalVerified}. " +
                    "If this happens only for larger ISOs (Fedora) while smaller ones (Arch) work, the USB is likely fake-capacity.");
            }

            totalVerified += expectedRead;
            progress?.Report(0.5 + ((double)totalVerified / imageLength * 0.5));
        }
    }

    private static void UpdateDiskProperties(SafeFileHandle handle) =>
        DeviceIoControl(handle, IoctlDiskUpdateProperties, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);

    private static VolumeLockCollection LockAndDismountVolumes(UsbDriveInfo targetDrive)
    {
        var handles = new List<SafeFileHandle>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var driveLetter in GetDriveLetters(targetDrive))
        {
            paths.Add($@"\\.\{driveLetter}:");
        }

        foreach (var partitionPath in GetHarddiskPartitionPaths(targetDrive.PhysicalDriveNumber))
        {
            paths.Add(partitionPath);
        }

        try
        {
            foreach (var path in paths)
            {
                var handle = CreateFile(
                    path,
                    GenericRead | GenericWrite,
                    FileShareRead | FileShareWrite,
                    IntPtr.Zero,
                    OpenExisting,
                    FileFlagWriteThrough,
                    IntPtr.Zero);

                if (handle.IsInvalid)
                {
                    continue;
                }

                if (!DeviceIoControl(handle, FsctlLockVolume, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
                {
                    handle.Dispose();
                    continue;
                }

                DeviceIoControl(handle, FsctlDismountVolume, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);
                handles.Add(handle);
            }
        }
        catch
        {
            foreach (var handle in handles)
            {
                handle.Dispose();
            }

            throw;
        }

        return new VolumeLockCollection(handles);
    }

    private static IEnumerable<string> GetDriveLetters(UsbDriveInfo targetDrive)
    {
        if (string.IsNullOrWhiteSpace(targetDrive.DriveLetters))
        {
            yield break;
        }

        foreach (var part in targetDrive.DriveLetters.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var driveLetter = part.Trim().TrimEnd(':');
            if (driveLetter.Length == 1 && char.IsLetter(driveLetter[0]))
            {
                yield return driveLetter.ToUpperInvariant();
            }
        }
    }

    private static IEnumerable<string> GetHarddiskPartitionPaths(int physicalDriveNumber)
    {
        using var searcher = new ManagementObjectSearcher(
            $@"ASSOCIATORS OF {{Win32_DiskDrive.DeviceID='\\.\PHYSICALDRIVE{physicalDriveNumber}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");

        foreach (ManagementObject partition in searcher.Get().Cast<ManagementObject>())
        {
            var index = partition["Index"];
            if (index is null)
            {
                continue;
            }

            var partitionNumber = Convert.ToInt32(index) + 1;
            yield return $@"\\.\Harddisk{physicalDriveNumber}Partition{partitionNumber}";
        }
    }

    private static long AlignUp(long value, int alignment) => (value + alignment - 1) / alignment * alignment;

    private static long AlignDown(long value, int alignment) => value / alignment * alignment;

    private static int AlignUp(int value, int alignment) => (int)AlignUp((long)value, alignment);

    private sealed class VolumeLockCollection : IDisposable
    {
        private readonly IReadOnlyList<SafeFileHandle> _handles;

        public VolumeLockCollection(IReadOnlyList<SafeFileHandle> handles) => _handles = handles;

        public void Dispose()
        {
            foreach (var handle in _handles)
            {
                handle.Dispose();
            }
        }
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        IntPtr lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FlushFileBuffers(SafeFileHandle hFile);
}
