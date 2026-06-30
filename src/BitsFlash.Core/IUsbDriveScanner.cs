namespace BitsFlash.Core;

public interface IUsbDriveScanner
{
    Task<IReadOnlyList<UsbDriveInfo>> GetRemovableDrivesAsync(CancellationToken cancellationToken = default);
}
