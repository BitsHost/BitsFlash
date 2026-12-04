using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using BitsFlash.Core;
using Microsoft.Win32.SafeHandles;

namespace BitsFlash.Windows;

/// <summary>
/// Hardened raw PhysicalDrive writer: unbuffered I/O, GUID volume locks,
/// exact disk length, partition-table clear, early canary + full verify.
/// </summary>
public sealed class WindowsRawImageWriter : IImageWriter
{
    public static readonly string EngineId = "raw-hardened-20261204";

    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint FileFlagNoBuffering = 0x20000000;
    private const uint FileFlagWriteThrough = 0x80000000;
    private const uint FileFlagsUnbuffered = FileFlagNoBuffering | FileFlagWriteThrough;

    private const uint FsctlLockVolume = 0x00090018;
    private const uint FsctlDismountVolume = 0x00090020;
    private const uint FsctlAllowExtendedDasdIo = 0x00090083;
    private const uint IoctlDiskUpdateProperties = 0x00070140;
    private const uint IoctlDiskGetLengthInfo = 0x0007405C;
    private const uint IoctlDiskDeleteDriveLayout = 0x0007C100;
    private const uint IoctlVolumeGetVolumeDiskExtents = 0x00560000;

    private const int SectorAlign = 4096;
    private const int TransferSize = 1024 * 1024;
    private const int TrailingWipeBytes = 2 * 1024 * 1024;
    private const int CanaryBytes = 8 * 1024 * 1024;
    private const uint VolumeNameBufferChars = 260; // MAX_PATH; GUID volume names fit with margin

    public Task WriteImageAsync(
        string imagePath,
        UsbDriveInfo targetDrive,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        // Keep WPF responsive; Progress<T> captured on the UI thread still marshals reports.
        return Task.Run(
            () => WriteImageCore(imagePath, targetDrive, progress, cancellationToken),
            cancellationToken);
    }

    private static void WriteImageCore(
        string imagePath,
        UsbDriveInfo targetDrive,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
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
            FileFlagsUnbuffered,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not open the target physical drive. Run BitsFlash as administrator.");
        }

        var diskSizeBytes = GetDiskLength(handle);
        if (imageInfo.Length > diskSizeBytes)
        {
            throw new InvalidOperationException(
                $"The selected image ({imageInfo.Length} bytes) is larger than the drive's reported length ({diskSizeBytes} bytes).");
        }

        if (!DeviceIoControl(handle, IoctlDiskDeleteDriveLayout, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            var error = Marshal.GetLastWin32Error();
            // Not supported / invalid on some devices — trailing wipe still clears backup GPT.
            if (error is not (1 or 50 or 87))
            {
                throw new Win32Exception(error, "Could not clear the existing partition table on the target USB.");
            }
        }

        using var source = File.OpenRead(imagePath);
        var writeBuffer = AllocAligned(TransferSize);
        var verifyImageBuffer = AllocAligned(TransferSize);
        var verifyDeviceBuffer = AllocAligned(TransferSize);

        try
        {
            var totalWritten = WriteImageBytes(
                handle,
                source,
                imageInfo.Length,
                writeBuffer,
                verifyImageBuffer,
                verifyDeviceBuffer,
                progress,
                cancellationToken);

            try
            {
                WipeTrailingRegion(handle, diskSizeBytes, imageInfo.Length, writeBuffer);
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

            source.Position = 0;
            SeekAbsolute(handle, 0);
            VerifyStream(handle, source, imageInfo.Length, verifyImageBuffer, verifyDeviceBuffer, progress, cancellationToken);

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
        finally
        {
            FreeAligned(writeBuffer);
            FreeAligned(verifyImageBuffer);
            FreeAligned(verifyDeviceBuffer);
        }
    }

    private static long WriteImageBytes(
        SafeFileHandle handle,
        FileStream source,
        long imageLength,
        IntPtr writeBuffer,
        IntPtr verifyImageBuffer,
        IntPtr verifyDeviceBuffer,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var totalWritten = 0L;
        var canaryDone = false;
        var filled = 0;
        var managed = CreateSpan(writeBuffer, TransferSize);

        while (totalWritten + filled < imageLength)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var space = TransferSize - filled;
            var toRead = (int)Math.Min(space, imageLength - totalWritten - filled);
            var slice = managed.Slice(filled, toRead);
            source.ReadExactly(slice);
            filled += toRead;

            if (filled < TransferSize && totalWritten + filled < imageLength)
            {
                continue;
            }

            var imageBytesInChunk = filled;
            var writeSize = AlignUp(filled, SectorAlign);
            if (writeSize > filled)
            {
                managed.Slice(filled, writeSize - filled).Clear();
            }

            WriteExact(handle, writeBuffer, writeSize);
            totalWritten += imageBytesInChunk;
            filled = 0;
            progress?.Report((double)totalWritten / imageLength * 0.45);

            if (!canaryDone && totalWritten >= CanaryBytes)
            {
                FlushFileBuffers(handle);
                VerifyPrefix(handle, source, CanaryBytes, verifyImageBuffer, verifyDeviceBuffer, cancellationToken);
                canaryDone = true;
            }
        }

        FlushFileBuffers(handle);
        return totalWritten;
    }

    private static void WipeTrailingRegion(SafeFileHandle handle, long diskSizeBytes, long imageLength, IntPtr buffer)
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

        CreateSpan(buffer, TransferSize).Clear();
        SeekAbsolute(handle, wipeStart);
        var position = wipeStart;
        while (position < diskSizeBytes)
        {
            var remaining = diskSizeBytes - position;
            var chunk = (int)Math.Min(TransferSize, AlignDown(remaining, SectorAlign));
            if (chunk < SectorAlign)
            {
                break;
            }

            WriteExact(handle, buffer, chunk);
            position += chunk;
        }
    }

    private static void VerifyPrefix(
        SafeFileHandle handle,
        FileStream image,
        long prefixLength,
        IntPtr imageBuffer,
        IntPtr deviceBuffer,
        CancellationToken cancellationToken)
    {
        var imagePos = image.Position;
        var devicePos = GetFilePointer(handle);

        image.Position = 0;
        SeekAbsolute(handle, 0);

        try
        {
            CompareStreams(
                handle,
                image,
                prefixLength,
                imageBuffer,
                deviceBuffer,
                progress: null,
                baseProgress: 0,
                progressSpan: 0,
                cancellationToken,
                earlyCanary: true);
        }
        finally
        {
            image.Position = imagePos;
            SeekAbsolute(handle, devicePos);
        }
    }

    private static void VerifyStream(
        SafeFileHandle handle,
        FileStream image,
        long imageLength,
        IntPtr imageBuffer,
        IntPtr deviceBuffer,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        CompareStreams(
            handle,
            image,
            imageLength,
            imageBuffer,
            deviceBuffer,
            progress,
            baseProgress: 0.5,
            progressSpan: 0.5,
            cancellationToken,
            earlyCanary: false);
    }

    private static void CompareStreams(
        SafeFileHandle handle,
        FileStream image,
        long length,
        IntPtr imageBuffer,
        IntPtr deviceBuffer,
        IProgress<double>? progress,
        double baseProgress,
        double progressSpan,
        CancellationToken cancellationToken,
        bool earlyCanary)
    {
        var imageSpan = CreateSpan(imageBuffer, TransferSize);
        var deviceSpan = CreateSpan(deviceBuffer, TransferSize);
        var verified = 0L;

        while (verified < length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var remaining = length - verified;
            var logicalRead = (int)Math.Min(TransferSize, remaining);
            var deviceRead = AlignUp(logicalRead, SectorAlign);

            try
            {
                image.ReadExactly(imageSpan[..logicalRead]);
            }
            catch (EndOfStreamException ex)
            {
                var label = earlyCanary ? "Early write canary" : "Post-write verification";
                throw new EndOfStreamException(
                    $"{label} failed at offset {verified}: image stream ended before {logicalRead} bytes were read.",
                    ex);
            }

            ReadExact(handle, deviceBuffer, deviceRead);

            if (!imageSpan[..logicalRead].SequenceEqual(deviceSpan[..logicalRead]))
            {
                var mismatch = FindFirstMismatch(imageSpan[..logicalRead], deviceSpan[..logicalRead]);
                var label = earlyCanary ? "Early write canary" : "Post-write verification";
                throw new InvalidDataException(
                    $"{label} failed at byte offset {verified + mismatch}. " +
                    "The USB did not retain the written data (fake-capacity, failing media, or write not reaching the device). " +
                    "Try another USB stick or test this one with H2testw/F3.");
            }

            verified += logicalRead;
            if (progressSpan > 0)
            {
                progress?.Report(baseProgress + ((double)verified / length * progressSpan));
            }
        }
    }

    private static int FindFirstMismatch(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
    {
        var n = Math.Min(expected.Length, actual.Length);
        for (var i = 0; i < n; i++)
        {
            if (expected[i] != actual[i])
            {
                return i;
            }
        }

        return n;
    }

    private static VolumeLockCollection LockAndDismountVolumes(UsbDriveInfo targetDrive)
    {
        var handles = new List<SafeFileHandle>();
        var requiredPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var optionalPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var failures = new List<string>();

        // Prefer GUID volumes so multi-partition Linux sticks are locked without
        // double-counting the same volume as both \\.\X: and \\?\Volume{guid}.
        foreach (var volumePath in GetVolumePathsForDisk(targetDrive.PhysicalDriveNumber))
        {
            requiredPaths.Add(volumePath);
        }

        if (requiredPaths.Count == 0)
        {
            foreach (var driveLetter in GetDriveLetters(targetDrive))
            {
                requiredPaths.Add($@"\\.\{driveLetter}:");
            }
        }
        else
        {
            foreach (var driveLetter in GetDriveLetters(targetDrive))
            {
                optionalPaths.Add($@"\\.\{driveLetter}:");
            }
        }

        foreach (var partitionPath in EnumerateOpenablePartitionPaths(targetDrive.PhysicalDriveNumber))
        {
            optionalPaths.Add(partitionPath);
        }

        var allPaths = new HashSet<string>(requiredPaths, StringComparer.OrdinalIgnoreCase);
        foreach (var path in optionalPaths)
        {
            allPaths.Add(path);
        }

        try
        {
            var requiredOpened = 0;
            var requiredLocked = 0;
            var requiredLockFailures = new List<string>();

            foreach (var path in allPaths)
            {
                var isRequired = requiredPaths.Contains(path);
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
                    var error = Marshal.GetLastWin32Error();
                    if (isRequired && error is not (2 or 3))
                    {
                        failures.Add($"{path}: open failed (Win32 {error})");
                    }

                    continue;
                }

                if (isRequired)
                {
                    requiredOpened++;
                }

                DeviceIoControl(handle, FsctlAllowExtendedDasdIo, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);

                if (!DeviceIoControl(handle, FsctlLockVolume, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (isRequired)
                    {
                        requiredLockFailures.Add($"{path}: lock failed (Win32 {error})");
                        failures.Add($"{path}: lock failed (Win32 {error})");
                    }

                    handle.Dispose();
                    continue;
                }

                DeviceIoControl(handle, FsctlDismountVolume, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);
                handles.Add(handle);
                if (isRequired)
                {
                    requiredLocked++;
                }
            }

            // Every required volume that opened must lock (covers multi-partition re-flash).
            if (requiredLockFailures.Count > 0 || (requiredOpened > 0 && requiredLocked < requiredOpened))
            {
                throw new InvalidOperationException(
                    "Could not lock all mounted volumes on the target USB before writing. " +
                    "Close Explorer windows / other apps using the stick, then retry as Administrator. " +
                    (failures.Count > 0 ? "Details: " + string.Join("; ", failures) : string.Empty));
            }

            if (requiredPaths.Count > 0 && requiredLocked == 0)
            {
                throw new InvalidOperationException(
                    "Could not lock any mounted volume on the target USB before writing. " +
                    "Close Explorer windows / other apps using the stick, then retry as Administrator. " +
                    (failures.Count > 0 ? "Details: " + string.Join("; ", failures) : string.Empty));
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

    private static IEnumerable<string> EnumerateOpenablePartitionPaths(int physicalDriveNumber)
    {
        for (var partitionNumber = 1; partitionNumber <= 16; partitionNumber++)
        {
            var path = $@"\\.\Harddisk{physicalDriveNumber}Partition{partitionNumber}";
            using var handle = CreateFile(
                path,
                GenericRead,
                FileShareRead | FileShareWrite,
                IntPtr.Zero,
                OpenExisting,
                0,
                IntPtr.Zero);

            if (!handle.IsInvalid)
            {
                yield return path;
            }
        }
    }

    private static IEnumerable<string> GetVolumePathsForDisk(int physicalDriveNumber)
    {
        var buffer = new char[VolumeNameBufferChars];
        var find = FindFirstVolume(buffer, VolumeNameBufferChars);
        if (find == InvalidHandleValue)
        {
            yield break;
        }

        try
        {
            do
            {
                var name = ReadNullTerminated(buffer);
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var openPath = name.TrimEnd('\\');
                if (!VolumeBelongsToDisk(openPath, physicalDriveNumber))
                {
                    continue;
                }

                yield return openPath;
            }
            while (FindNextVolume(find, buffer, VolumeNameBufferChars));
        }
        finally
        {
            FindVolumeClose(find);
        }
    }

    private static string ReadNullTerminated(char[] buffer)
    {
        var nullIdx = Array.IndexOf(buffer, '\0');
        return nullIdx >= 0 ? new string(buffer, 0, nullIdx) : new string(buffer);
    }

    private static bool VolumeBelongsToDisk(string volumePath, int physicalDriveNumber)
    {
        using var handle = CreateFile(
            volumePath,
            0,
            FileShareRead | FileShareWrite,
            IntPtr.Zero,
            OpenExisting,
            0,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            return false;
        }

        const int maxExtents = 8;
        var size = 8 + (Marshal.SizeOf<DiskExtent>() * maxExtents);
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            if (!DeviceIoControl(handle, IoctlVolumeGetVolumeDiskExtents, IntPtr.Zero, 0, ptr, (uint)size, out _, IntPtr.Zero))
            {
                return false;
            }

            var count = Math.Min(Marshal.ReadInt32(ptr), maxExtents);
            var extentPtr = IntPtr.Add(ptr, 8);
            for (var i = 0; i < count; i++)
            {
                var extent = Marshal.PtrToStructure<DiskExtent>(IntPtr.Add(extentPtr, i * Marshal.SizeOf<DiskExtent>()));
                if (extent.DiskNumber == physicalDriveNumber)
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static long GetDiskLength(SafeFileHandle handle)
    {
        var size = Marshal.SizeOf<GetLengthInformation>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            if (!DeviceIoControl(handle, IoctlDiskGetLengthInfo, IntPtr.Zero, 0, ptr, (uint)size, out _, IntPtr.Zero))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not query the target disk length.");
            }

            return Marshal.PtrToStructure<GetLengthInformation>(ptr).Length;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static IntPtr AllocAligned(int size)
    {
        unsafe
        {
            return (IntPtr)NativeMemory.AlignedAlloc((nuint)size, (nuint)SectorAlign);
        }
    }

    private static void FreeAligned(IntPtr buffer)
    {
        unsafe
        {
            NativeMemory.AlignedFree((void*)buffer);
        }
    }

    private static Span<byte> CreateSpan(IntPtr buffer, int length)
    {
        unsafe
        {
            return new Span<byte>((void*)buffer, length);
        }
    }

    private static Win32Exception CreateRawIoException(int error, string message)
    {
        // ERROR_NOT_READY (21): common on budget USB 2.0 controllers plugged into USB 3.x ports.
        if (error == 21)
        {
            return new Win32Exception(
                error,
                message +
                " The device is not ready. Some older/budget USB sticks fail on USB 3.x ports — " +
                "try a USB 2.0 port for both flashing and booting.");
        }

        return new Win32Exception(error, message);
    }

    private static void WriteExact(SafeFileHandle handle, IntPtr buffer, int count)
    {
        var offset = 0;
        while (offset < count)
        {
            if (!WriteFile(handle, IntPtr.Add(buffer, offset), count - offset, out var written, IntPtr.Zero))
            {
                throw CreateRawIoException(
                    Marshal.GetLastWin32Error(),
                    $"Raw disk write failed at transfer offset {offset}.");
            }

            if (written <= 0)
            {
                throw new IOException($"Raw disk write returned {written} bytes.");
            }

            offset += written;
        }
    }

    private static void ReadExact(SafeFileHandle handle, IntPtr buffer, int count)
    {
        var offset = 0;
        while (offset < count)
        {
            if (!ReadFile(handle, IntPtr.Add(buffer, offset), count - offset, out var read, IntPtr.Zero))
            {
                throw CreateRawIoException(
                    Marshal.GetLastWin32Error(),
                    $"Raw disk read failed at transfer offset {offset}.");
            }

            if (read <= 0)
            {
                throw new IOException($"Raw disk read returned {read} bytes.");
            }

            offset += read;
        }
    }

    private static void SeekAbsolute(SafeFileHandle handle, long position)
    {
        if (!SetFilePointerEx(handle, position, out _, 0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not seek to offset {position} on the target disk.");
        }
    }

    private static long GetFilePointer(SafeFileHandle handle)
    {
        if (!SetFilePointerEx(handle, 0, out var current, 1))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read the current disk file pointer.");
        }

        return current;
    }

    private static void UpdateDiskProperties(SafeFileHandle handle) =>
        DeviceIoControl(handle, IoctlDiskUpdateProperties, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);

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

    [StructLayout(LayoutKind.Sequential)]
    private struct GetLengthInformation
    {
        public long Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DiskExtent
    {
        public int DiskNumber;
        private readonly int _padding;
        public long StartingOffset;
        public long ExtentLength;
    }

    private static readonly IntPtr InvalidHandleValue = new(-1);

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

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(
        SafeFileHandle hFile,
        IntPtr lpBuffer,
        int nNumberOfBytesToWrite,
        out int lpNumberOfBytesWritten,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(
        SafeFileHandle hFile,
        IntPtr lpBuffer,
        int nNumberOfBytesToRead,
        out int lpNumberOfBytesRead,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFilePointerEx(
        SafeFileHandle hFile,
        long liDistanceToMove,
        out long lpNewFilePointer,
        uint dwMoveMethod);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "FindFirstVolumeW")]
    private static extern IntPtr FindFirstVolume(char[] lpszVolumeName, uint cchBufferLength);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "FindNextVolumeW")]
    private static extern bool FindNextVolume(IntPtr hFindVolume, char[] lpszVolumeName, uint cchBufferLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FindVolumeClose(IntPtr hFindVolume);
}
