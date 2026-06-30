using System.ComponentModel;
using System.Runtime.InteropServices;
using BitsFlash.Core;
using Microsoft.Win32.SafeHandles;

namespace BitsFlash.Windows;

public sealed class WindowsRawImageWriter : IImageWriter
{
    private const uint GenericWrite = 0x40000000;
    private const uint GenericRead = 0x80000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint FileFlagWriteThrough = 0x80000000;
    private const uint FsctlLockVolume = 0x00090018;
    private const uint FsctlDismountVolume = 0x00090020;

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

        {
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

            using var target = new FileStream(handle, FileAccess.Write, bufferSize: 1024 * 1024, isAsync: false);
            await using var source = File.OpenRead(imagePath);

            var buffer = new byte[1024 * 1024];
            var totalWritten = 0L;
            int read;

            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                target.Write(buffer, 0, read);
                totalWritten += read;
                progress?.Report((double)totalWritten / imageInfo.Length * 0.5);
            }

            target.Flush();
        }

        await VerifyWrittenImageAsync(imagePath, targetDrive, imageInfo.Length, progress, cancellationToken);
    }

    private static VolumeLockCollection LockAndDismountVolumes(UsbDriveInfo targetDrive)
    {
        var handles = new List<SafeFileHandle>();

        try
        {
            foreach (var driveLetter in GetDriveLetters(targetDrive))
            {
                var handle = CreateFile(
                    $@"\\.\{driveLetter}:",
                    GenericRead | GenericWrite,
                    FileShareRead | FileShareWrite,
                    IntPtr.Zero,
                    OpenExisting,
                    FileFlagWriteThrough,
                    IntPtr.Zero);

                if (handle.IsInvalid)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not open volume {driveLetter}: for locking.");
                }

                if (!DeviceIoControl(handle, FsctlLockVolume, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not lock volume {driveLetter}:.");
                }

                if (!DeviceIoControl(handle, FsctlDismountVolume, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not dismount volume {driveLetter}:.");
                }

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

    private static async Task VerifyWrittenImageAsync(
        string imagePath,
        UsbDriveInfo targetDrive,
        long imageLength,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        using var handle = CreateFile(
            targetDrive.DevicePath,
            GenericRead,
            FileShareRead | FileShareWrite,
            IntPtr.Zero,
            OpenExisting,
            FileFlagWriteThrough,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not reopen the target physical drive for verification.");
        }

        await using var image = File.OpenRead(imagePath);
        using var device = new FileStream(handle, FileAccess.Read, bufferSize: 1024 * 1024, isAsync: false);

        var imageBuffer = new byte[1024 * 1024];
        var deviceBuffer = new byte[1024 * 1024];
        var totalVerified = 0L;

        while (totalVerified < imageLength)
        {
            var expectedRead = await image.ReadAsync(imageBuffer, cancellationToken);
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
                throw new InvalidDataException($"Post-write verification failed at byte offset {totalVerified}.");
            }

            totalVerified += expectedRead;
            progress?.Report(0.5 + ((double)totalVerified / imageLength * 0.5));
        }
    }

    private sealed class VolumeLockCollection : IDisposable
    {
        private readonly IReadOnlyList<SafeFileHandle> _handles;

        public VolumeLockCollection(IReadOnlyList<SafeFileHandle> handles)
        {
            _handles = handles;
        }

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
}
