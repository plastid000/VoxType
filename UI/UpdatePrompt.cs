using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VoxType.Services;

namespace VoxType.UI;

/// <summary>
/// Shared flow behind the manual "Check for Updates" buttons (Settings, About)
/// and the startup auto-check: runs the GitHub check off the UI thread, opens
/// <see cref="UpdateAvailableDialog"/> when a newer release exists, and
/// otherwise reports an inline status. Never throws - UpdateService already
/// absorbs network failures, and this keeps the UI responsive either way.
/// </summary>
internal static class UpdatePrompt
{
    // Guards against double-clicks queuing several checks at once.
    private static bool _running;

    /// <summary>Silent startup-style check: only the dialog is shown.</summary>
    public static async Task RunForStartup(Window? owner)
    {
        if (_running) return;
        _running = true;
        try
        {
            UpdateCheckResult result = await UpdateService.Instance.CheckForUpdatesAsync();
            if (!result.IsUpdateAvailable) return;

            // The check resumes on a thread-pool thread - marshal the modal back
            // onto the UI thread.
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                var dlg = new UpdateAvailableDialog(result)
                {
                    Owner = owner ?? Application.Current?.MainWindow
                };
                dlg.ShowDialog();
            }));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[VoxType] Startup update check failed: {ex.Message}");
        }
        finally
        {
            _running = false;
        }
    }

    /// <summary>Button-style check: reports the outcome on a feedback label.</summary>
    public static async Task RunForPage(UserControl host, TextBlock feedback)
    {
        if (_running) return;
        _running = true;
        try
        {
            feedback.Text = "Checking for updates…";
            feedback.Foreground = (Brush?)TryBrush(host, "TextMuted");

            UpdateCheckResult result = await UpdateService.Instance.CheckForUpdatesAsync();

            if (result.IsUpdateAvailable)
            {
                feedback.Text = "A new version of VoxType is ready.";
                feedback.Foreground = (Brush?)TryBrush(host, "AccentEmerald");
                new UpdateAvailableDialog(result) { Owner = Window.GetWindow(host) }.ShowDialog();
            }
            else if (result.Error is null)
            {
                feedback.Text = $"You're on the latest version (v{result.CurrentVersion}).";
                feedback.Foreground = (Brush?)TryBrush(host, "AccentEmerald");
            }
            else
            {
                feedback.Text = result.Error;
                feedback.Foreground = (Brush?)TryBrush(host, "AccentAmber");
            }
        }
        catch (Exception ex)
        {
            feedback.Text = "Could not check for updates. Please try again later.";
            feedback.Foreground = (Brush?)TryBrush(host, "AccentCrimson");
            Debug.WriteLine($"[VoxType] Update check UI failed: {ex.Message}");
        }
        finally
        {
            _running = false;
        }
    }

    private static object? TryBrush(FrameworkElement host, string key)
    {
        try
        {
            return host.FindResource(key);
        }
        catch
        {
            return null;
        }
    }
}