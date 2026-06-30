using System.IO;
using System.Net.Http;
using System.Security.Principal;
using System.Windows;
using BitsFlash.Core;
using BitsFlash.Windows;

namespace BitsFlash.App;

public partial class MainWindow : Window
{
    private readonly CatalogLoader _catalogLoader = new();
    private readonly HashVerifier _hashVerifier = new();
    private readonly IsoDownloadService _downloadService = new(new HttpClient());
    private readonly IUsbDriveScanner _driveScanner = new WindowsUsbDriveScanner();
    private readonly IImageWriter _imageWriter = new WindowsRawImageWriter();

    private string? _downloadedImagePath;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await LoadCatalogAsync();
            await RefreshDrivesAsync();

            if (!IsRunningAsAdministrator())
            {
                Log("BitsFlash is not running as administrator. Download and verification work, but USB writing will be blocked.");
            }
        }
        catch (Exception ex)
        {
            Log($"Startup failed: {ex.Message}");
        }
    }

    private async Task LoadCatalogAsync()
    {
        var catalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "os-catalog.json");
        var catalog = await _catalogLoader.LoadAsync(catalogPath);

        OsComboBox.ItemsSource = catalog.OperatingSystems;
        OsComboBox.SelectedIndex = catalog.OperatingSystems.Count > 0 ? 0 : -1;
        Log($"Loaded catalog with {catalog.OperatingSystems.Count} operating systems.");
    }

    private async Task RefreshDrivesAsync()
    {
        SetBusy(true);
        try
        {
            var drives = await _driveScanner.GetRemovableDrivesAsync();
            DriveComboBox.ItemsSource = drives;
            DriveComboBox.SelectedIndex = drives.Count > 0 ? 0 : -1;
            Log($"Detected {drives.Count} removable drive candidate(s).");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OsComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (OsComboBox.SelectedItem is OperatingSystemEntry selectedOs)
        {
            ImageComboBox.ItemsSource = selectedOs.Images;
            ImageComboBox.SelectedIndex = selectedOs.Images.Count > 0 ? 0 : -1;
        }
    }

    private async void RefreshDrivesButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await RefreshDrivesAsync();
        }
        catch (Exception ex)
        {
            Log($"Drive refresh failed: {ex.Message}");
        }
    }

    private async void DownloadButton_Click(object sender, RoutedEventArgs e)
    {
        if (ImageComboBox.SelectedItem is not IsoImageEntry image)
        {
            MessageBox.Show(this, "Choose an ISO image first.", "BitsFlash", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SetBusy(true);
        DownloadProgressBar.Value = 0;

        try
        {
            var downloadDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BitsFlash",
                "downloads");

            Log($"Downloading {image.Name} from {image.Url}");
            var downloadProgress = new Progress<double>(value => DownloadProgressBar.Value = value * 100);
            var imagePath = await _downloadService.DownloadAsync(image, downloadDirectory, downloadProgress);

            Log("Download complete. Verifying SHA256...");
            var verifyProgress = new Progress<double>(value => DownloadProgressBar.Value = value * 100);
            await _hashVerifier.VerifySha256Async(imagePath, image.Sha256, verifyProgress);

            _downloadedImagePath = imagePath;
            DownloadProgressBar.Value = 100;
            Log($"Verified image: {imagePath}");
        }
        catch (Exception ex)
        {
            Log($"Download or verification failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Download failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void WriteButton_Click(object sender, RoutedEventArgs e)
    {
        if (!IsRunningAsAdministrator())
        {
            const string message = "USB writing needs administrator permission. Close BitsFlash and run it as administrator before writing.";
            Log(message);
            MessageBox.Show(this, message, "Administrator required", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_downloadedImagePath is null)
        {
            MessageBox.Show(this, "Download and verify an ISO before writing.", "BitsFlash", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (DriveComboBox.SelectedItem is not UsbDriveInfo drive)
        {
            MessageBox.Show(this, "Choose a USB drive first.", "BitsFlash", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirmation = MessageBox.Show(
            this,
            $"This will erase {drive.DisplayName}.\n\nTarget: {drive.DevicePath}\n\nContinue?",
            "Confirm destructive USB write",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (confirmation != MessageBoxResult.Yes)
        {
            Log("USB write cancelled by user.");
            return;
        }

        SetBusy(true);
        WriteProgressBar.Value = 0;

        try
        {
            Log($"Writing and verifying {_downloadedImagePath} to {drive.DevicePath}");
            var writeProgress = new Progress<double>(value => WriteProgressBar.Value = value * 100);
            await _imageWriter.WriteImageAsync(_downloadedImagePath, drive, writeProgress);
            WriteProgressBar.Value = 100;
            Log("USB write and verification complete.");
        }
        catch (Exception ex)
        {
            Log($"USB write failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Write failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool isBusy)
    {
        DownloadButton.IsEnabled = !isBusy;
        RefreshDrivesButton.IsEnabled = !isBusy;
        WriteButton.IsEnabled = !isBusy;
    }

    private void Log(string message)
    {
        StatusTextBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        StatusTextBox.ScrollToEnd();
    }

    private static bool IsRunningAsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }
}
