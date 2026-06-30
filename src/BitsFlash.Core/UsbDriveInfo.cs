namespace BitsFlash.Core;

public sealed record UsbDriveInfo(
    int PhysicalDriveNumber,
    string DevicePath,
    string Model,
    string? SerialNumber,
    string? DriveLetters,
    long SizeBytes,
    string BusType,
    bool IsRemovable)
{
    public string DisplayName
    {
        get
        {
            var sizeGb = SizeBytes / 1024d / 1024d / 1024d;
            var letters = string.IsNullOrWhiteSpace(DriveLetters) ? "no mounted volume" : DriveLetters;
            return $"PhysicalDrive{PhysicalDriveNumber} - {Model} - {sizeGb:0.##} GB - {letters}";
        }
    }
}
