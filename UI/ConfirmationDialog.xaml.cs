using System.Windows;

namespace VoxType.UI;

/// <summary>
/// Reusable dark-styled modal confirmation dialog (OK / Cancel).
/// </summary>
public partial class ConfirmationDialog : Window
{
    public ConfirmationDialog(string title, string message, string okText = "OK", string cancelText = "Cancel")
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        OkBtn.Content = okText;
        CancelBtn.Content = cancelText;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    public static bool Confirm(Window? owner, string title, string message,
        string okText = "OK", string cancelText = "Cancel")
    {
        var dlg = new ConfirmationDialog(title, message, okText, cancelText) { Owner = owner };
        return dlg.ShowDialog() == true;
    }
}
