namespace BitsFlash.Core;

public interface IImageWriter
{
    Task WriteImageAsync(
        string imagePath,
        UsbDriveInfo targetDrive,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
