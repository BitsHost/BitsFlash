using System.Management;
using BitsFlash.Core;

namespace BitsFlash.Windows;

public sealed class WindowsUsbDriveScanner : IUsbDriveScanner
{
    public Task<IReadOnlyList<UsbDriveInfo>> GetRemovableDrivesAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<UsbDriveInfo>>(() =>
        {
            var drives = new List<UsbDriveInfo>();

            using var searcher = new ManagementObjectSearcher(
                "SELECT DeviceID, Model, SerialNumber, Size, InterfaceType, MediaType FROM Win32_DiskDrive");

            foreach (ManagementObject disk in searcher.Get().Cast<ManagementObject>())
            {
                cancellationToken.ThrowIfCancellationRequested();

                var deviceId = disk["DeviceID"]?.ToString();
                if (string.IsNullOrWhiteSpace(deviceId))
                {
                    continue;
                }

                var interfaceType = disk["InterfaceType"]?.ToString() ?? string.Empty;
                var mediaType = disk["MediaType"]?.ToString() ?? string.Empty;
                var isUsb = string.Equals(interfaceType, "USB", StringComparison.OrdinalIgnoreCase);
                var isRemovable = mediaType.Contains("Removable", StringComparison.OrdinalIgnoreCase);

                if (!isUsb && !isRemovable)
                {
                    continue;
                }

                if (!TryGetPhysicalDriveNumber(deviceId, out var physicalDriveNumber))
                {
                    continue;
                }

                var size = disk["Size"] is null ? 0L : Convert.ToInt64(disk["Size"]);
                var model = disk["Model"]?.ToString() ?? "Unknown USB drive";
                var serial = disk["SerialNumber"]?.ToString()?.Trim();
                var driveLetters = GetDriveLetters(disk);

                drives.Add(new UsbDriveInfo(
                    physicalDriveNumber,
                    deviceId,
                    model,
                    serial,
                    driveLetters,
                    size,
                    interfaceType,
                    isUsb || isRemovable));
            }

            return drives
                .OrderBy(drive => drive.PhysicalDriveNumber)
                .ToList();
        }, cancellationToken);
    }

    private static bool TryGetPhysicalDriveNumber(string deviceId, out int physicalDriveNumber)
    {
        physicalDriveNumber = -1;
        const string prefix = @"\\.\PHYSICALDRIVE";

        if (!deviceId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return int.TryParse(deviceId[prefix.Length..], out physicalDriveNumber);
    }

    private static string? GetDriveLetters(ManagementObject disk)
    {
        var letters = new List<string>();

        foreach (ManagementObject partition in disk.GetRelated("Win32_DiskPartition"))
        {
            foreach (ManagementObject logicalDisk in partition.GetRelated("Win32_LogicalDisk"))
            {
                var name = logicalDisk["Name"]?.ToString();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    letters.Add(name);
                }
            }
        }

        return letters.Count == 0 ? null : string.Join(", ", letters.OrderBy(letter => letter));
    }
}
