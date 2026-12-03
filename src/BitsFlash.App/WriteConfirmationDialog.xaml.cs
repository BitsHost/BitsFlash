using System.Windows;
using System.Windows.Controls;
using BitsFlash.Core;

namespace BitsFlash.App;

public partial class WriteConfirmationDialog : Window
{
    private const string RequiredConfirmationText = "ERASE";

    public WriteConfirmationDialog(UsbDriveInfo drive, string imagePath)
    {
        InitializeComponent();
        DriveDetailsTextBlock.Text = drive.DisplayName;
        ImageDetailsTextBlock.Text = $"Target: {drive.DevicePath}{Environment.NewLine}Image: {imagePath}";
        ConfirmationTextBox.TextChanged += ConfirmationTextBox_TextChanged;
    }

    public bool Confirmed { get; private set; }

    private void ConfirmationTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ConfirmButton.IsEnabled = string.Equals(
            ConfirmationTextBox.Text.Trim(),
            RequiredConfirmationText,
            StringComparison.OrdinalIgnoreCase);
    }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        DialogResult = false;
        Close();
    }
}
