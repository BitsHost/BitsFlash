using System.IO;
using System.Net.Http;
using System.Security.Principal;
using System.Windows;
using BitsFlash.Core;
using BitsFlash.Windows;

namespace BitsFlash.App;

public partial class MainWindow : Window
{
    private const string RemoteCatalogUrl = "https://raw.githubusercontent.com/BitsHost/BitsFlash/master/catalog/os-catalog.json";

    private readonly HashVerifier _hashVerifier = new();
    private readonly HttpClient _httpClient = new();
    private readonly CatalogRefreshService _catalogRefreshService;
    private readonly IsoDownloadService _downloadService;
    private readonly IUsbDriveScanner _driveScanner = new WindowsUsbDriveScanner();
    private readonly IImageWriter _imageWriter = new WindowsRawImageWriter();

    private string? _downloadedImagePath;
    private string DownloadDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BitsFlash",
        "downloads");

    public MainWindow()
    {
        _catalogRefreshService = new CatalogRefreshService(_httpClient);
        _downloadService = new IsoDownloadService(_httpClient);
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
        SetBusy(true);
        try
        {
            var bundledCatalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "os-catalog.json");
            var cacheCatalogPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BitsFlash",
                "catalog",
                "os-catalog.json");

            var result = await _catalogRefreshService.LoadBestCatalogAsync(
                bundledCatalogPath,
                cacheCatalogPath,
                RemoteCatalogUrl);

            DisplayCatalog(result.Catalog);
            CatalogStatusTextBlock.Text = $"{result.Source}: {CountImages(result.Catalog)} images";
            Log(result.Message);
        }
        finally
        {
            SetBusy(false);
        }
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

    private async void RefreshCatalogButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await LoadCatalogAsync();
        }
        catch (Exception ex)
        {
            Log($"Catalog refresh failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Catalog refresh failed", MessageBoxButton.OK, MessageBoxImage.Error);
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
            var imagePath = _downloadService.GetDownloadPath(image, DownloadDirectory);

            if (File.Exists(imagePath))
            {
                Log($"Found cached ISO: {imagePath}");
                Log("Verifying cached SHA256 before reuse...");
            }
            else
            {
                Log($"Downloading {image.Name} from {image.Url}");
                var downloadProgress = new Progress<double>(value => DownloadProgressBar.Value = value * 100);
                imagePath = await _downloadService.DownloadAsync(image, DownloadDirectory, downloadProgress);
                Log("Download complete. Verifying SHA256...");
            }

            var verifyProgress = new Progress<double>(value => DownloadProgressBar.Value = value * 100);
            try
            {
                await _hashVerifier.VerifySha256Async(imagePath, image.Sha256, verifyProgress);
            }
            catch
            {
                if (File.Exists(imagePath))
                {
                    File.Delete(imagePath);
                    Log("Cached ISO failed verification and was deleted.");
                }

                throw;
            }

            _downloadedImagePath = imagePath;
            DownloadProgressBar.Value = 100;
            Log($"ISO ready: {imagePath}");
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
        RefreshCatalogButton.IsEnabled = !isBusy;
        RefreshDrivesButton.IsEnabled = !isBusy;
        WriteButton.IsEnabled = !isBusy;
    }

    private void DisplayCatalog(IsoCatalog catalog)
    {
        OsComboBox.ItemsSource = catalog.OperatingSystems;
        OsComboBox.SelectedIndex = catalog.OperatingSystems.Count > 0 ? 0 : -1;
        Log($"Loaded catalog with {catalog.OperatingSystems.Count} operating systems and {CountImages(catalog)} images.");
    }

    private static int CountImages(IsoCatalog catalog)
    {
        return catalog.OperatingSystems.Sum(os => os.Images.Count);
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
