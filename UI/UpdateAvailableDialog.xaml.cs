using System;
using System.Diagnostics;
using System.Windows;
using VoxType.Services;

namespace VoxType.UI;

/// <summary>
/// Themed "Update Available" modal shown by the startup auto-check and by the
/// manual "Check for Updates" buttons on the Settings and About pages when
/// GitHub has published a newer release than the running build.
/// </summary>
public partial class UpdateAvailableDialog : Window
{
    private readonly UpdateCheckResult _update;

    public UpdateAvailableDialog(UpdateCheckResult update)
    {
        _update = update;
        InitializeComponent();

        CurrentVersionText.Text = $"v{update.CurrentVersion}";
        LatestVersionText.Text = update.LatestVersion is { } latest ? $"v{latest}" : string.Empty;

        ReleaseNotesText.Text = string.IsNullOrWhiteSpace(update.ReleaseNotes)
            ? "No release notes were published for this release."
            : update.ReleaseNotes!.Trim();
    }

    /// <summary>
    /// Installer asset when the release ships one, otherwise the release page.
    /// </summary>
    private string DownloadUrl
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_update.InstallerDownloadUrl))
            {
                return _update.InstallerDownloadUrl!;
            }

            return string.IsNullOrWhiteSpace(_update.ReleaseUrl)
                ? "https://github.com/plastid000/VoxType/releases"
                : _update.ReleaseUrl!;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // The dashboard is hidden to the tray between sessions - centering on a
        // hidden owner would put the dialog off-screen, so fall back to the
        // desktop centre.
        if (Owner is null || !Owner.IsVisible)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }

    private void Download_Click(object sender, RoutedEventArgs e)
    {
        ShellOpen(DownloadUrl);
        DialogResult = true;
    }

    private void Later_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private static void ShellOpen(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[VoxType] Failed to open {url}: {ex.Message}");
        }
    }
}