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

        await using var target = new FileStream(handle, FileAccess.Write, bufferSize: 1024 * 1024, isAsync: true);
        await using var source = File.OpenRead(imagePath);

        var buffer = new byte[1024 * 1024];
        var totalWritten = 0L;
        int read;

        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            totalWritten += read;
            progress?.Report((double)totalWritten / imageInfo.Length);
        }

        await target.FlushAsync(cancellationToken);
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
}
