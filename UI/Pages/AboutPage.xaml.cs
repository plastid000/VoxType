using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using VoxType.Services;
using VoxType.UI;

namespace VoxType.UI.Pages;

/// <summary>
/// About page: brand card, developer credits (MR Tech BD - Facebook page plus
/// GitHub repository), technology-stack badges, an in-app update check and a
/// modal MIT license viewer with a Copy button.
/// </summary>
public partial class AboutPage : UserControl
{
    private const string FacebookPage = "https://www.facebook.com/tech.mr.bd";
    private const string GitHubRepo = "https://github.com/plastid000/VoxType";

    public AboutPage()
    {
        InitializeComponent();

        // Single source of truth for the displayed version (UpdateService also
        // compares the GitHub release tag against this same value).
        VersionPill.Text = $"v{UpdateService.CurrentVersion}";
    }

    private static void ShellOpen(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch { }
    }

    private void OpenFacebook_Click(object sender, RoutedEventArgs e) =>
        ShellOpen(FacebookPage);

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) =>
        ShellOpen(GitHubRepo);

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) =>
        await UpdatePrompt.RunForPage(this, UpdatesFeedback);

    private void ViewLicense_Click(object sender, RoutedEventArgs e)
    {
        new LicenseDialog
        {
            Owner = Window.GetWindow(this)
        }.ShowDialog();
    }
}