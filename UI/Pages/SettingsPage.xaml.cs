using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VoxType.Services;

namespace VoxType.UI.Pages;

/// <summary>
/// Expanded Settings. All controls are wired to <see cref="SettingsService"/>
/// via a <c>_syncing</c> guard so programmatic updates never re-write settings.
/// </summary>
public partial class SettingsPage : UserControl
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "VoxType";

    private bool _syncing = true;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Re-arm the guard on EVERY visit: _syncing stays true for the
        // duration of the load so programmatically assigning IsChecked /
        // SelectedIndex never fires event handlers that would write settings
        // (and hit the registry) again. Leaving it false caused those
        // handlers to run on every re-navigation.
        _syncing = true;
        try
        {
            LoadPaths();
            LoadFromSettings();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[VoxType] Settings load failed: {ex.Message}");
        }
        finally
        {
            _syncing = false;
        }
    }

    private void LoadFromSettings()
    {
        var settings = SettingsService.Instance;

        ToggleStartWithWindows.IsChecked = settings.StartWithWindows;
        ToggleLaunchMinimized.IsChecked = settings.LaunchMinimized;
        ToggleStartInTray.IsChecked = settings.StartInTray;

        ToggleKeepInTray.IsChecked = settings.KeepRunningInTrayOnClose;
        ToggleMinimizeToTray.IsChecked = settings.MinimizeToTray;
        ToggleShowStartup.IsChecked = settings.ShowStartupNotification;

        AccentToneCombo.SelectedIndex = settings.AccentTone switch
        {
            "Muted Pine" => 1,
            _ => 0
        };

        ToggleReduceAnimations.IsChecked = settings.ReduceAnimations;
        ToggleSaveHistory.IsChecked = settings.SaveHistoryLocally;

        // Same single source of truth the update check compares against.
        VersionText.Text = $"v{UpdateService.CurrentVersion}";
    }

    private void LoadPaths()
    {
        try
        {
            AppDataPathText.Text = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxType");
            DbPathText.Text = Path.Combine(AppDataPathText.Text, "history.db");
        }
        catch
        {
            AppDataPathText.Text = "(unavailable)";
            DbPathText.Text = "(unavailable)";
        }

        try
        {
            ModelPathText.Text = ModelsFolder();
        }
        catch
        {
            ModelPathText.Text = "(resolved at runtime)";
        }
    }

    private static string ModelsFolder() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "VoxType",
            "models_bin");

    private void Toggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        var settings = SettingsService.Instance;

        settings.LaunchMinimized = ToggleLaunchMinimized.IsChecked == true;
        settings.StartInTray = ToggleStartInTray.IsChecked == true;
        settings.KeepRunningInTrayOnClose = ToggleKeepInTray.IsChecked == true;
        settings.MinimizeToTray = ToggleMinimizeToTray.IsChecked == true;
        settings.ShowStartupNotification = ToggleShowStartup.IsChecked == true;
        settings.ReduceAnimations = ToggleReduceAnimations.IsChecked == true;
        settings.SaveHistoryLocally = ToggleSaveHistory.IsChecked == true;

        bool startWithWindows = ToggleStartWithWindows.IsChecked == true;
        setStartWithWindows(startWithWindows);
        settings.StartWithWindows = startWithWindows;
    }

    private void setStartWithWindows(bool enable)
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (runKey is null) return;

            if (enable)
            {
                string exe = Environment.ProcessPath ?? string.Empty;
                if (exe.Length > 0)
                {
                    runKey.SetValue(RunValueName, $"\"{exe}\"");
                }
            }
            else
            {
                runKey.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[VoxType] Failed to toggle registry key: {ex.Message}");
        }
    }
    private void AccentTone_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || AccentToneCombo.SelectedIndex < 0) return;
        SettingsService.Instance.AccentTone =
            AccentToneCombo.SelectedIndex == 1 ? "Muted Pine" : "Emerald Green";
    }

    private static void CopyText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        try { Clipboard.SetText(text); } catch { }
    }

    private void CopyAppData_Click(object sender, RoutedEventArgs e) =>
        CopyText(AppDataPathText.Text);

    private void CopyDbPath_Click(object sender, RoutedEventArgs e) =>
        CopyText(DbPathText.Text);

    private void CopyModelFolder_Click(object sender, RoutedEventArgs e) =>
        CopyText(ModelPathText.Text);

    private static void ShellOpenPath(string path) =>
        Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });

    private void OpenPath(string path)
    {
        try
        {
            if (Directory.Exists(path)) { ShellOpenPath(path); return; }
            if (File.Exists(path)) { ShellOpenPath(path); return; }
            Directory.CreateDirectory(path);
            ShellOpenPath(path);
        }
        catch { }
    }

    private void OpenAppData_Click(object sender, RoutedEventArgs e) =>
        OpenPath(AppDataPathText.Text);

    private void OpenModelFolder_Click(object sender, RoutedEventArgs e) =>
        OpenPath(ModelPathText.Text);

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        bool ok = ConfirmationDialog.Confirm(
            Window.GetWindow(this), "Clear History",
            "This permanently deletes every saved transcription on this device. Continue?",
            "Delete All", "Cancel");
        if (ok)
        {
            (Application.Current as App)?.HistoryService.ClearAll();
        }
    }

    /// <summary>
    /// Re-opens the 6-step Setup Wizard so users can re-check the system,
    /// models, Gemini keys and microphone at any time.
    /// </summary>
    private void RerunSetupWizard_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            new SetupWizardWindow
            {
                Owner = Window.GetWindow(this)
            }.ShowDialog();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[VoxType] Failed to open the Setup Wizard: {ex.Message}");
            UpdatesFeedback.Text = "The Setup Wizard could not be opened.";
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) =>
        await UpdatePrompt.RunForPage(this, UpdatesFeedback);

    private void ResetPrefs_Click(object sender, RoutedEventArgs e)
    {
        bool ok = ConfirmationDialog.Confirm(
            Window.GetWindow(this), "Reset Preferences",
            "Restore all settings to defaults? This will not delete transcription history.",
            "Reset", "Cancel");
        if (!ok) return;

        setStartWithWindows(false);

        var settings = SettingsService.Instance;
        settings.AccentTone = "Emerald Green";
        settings.ReduceAnimations = false;
        settings.SaveHistoryLocally = true;
        settings.LaunchMinimized = false;
        settings.StartInTray = false;
        settings.KeepRunningInTrayOnClose = true;
        settings.MinimizeToTray = false;
        settings.ShowStartupNotification = true;

        UpdatesFeedback.Text = "Preferences restored to defaults.";
    }
}