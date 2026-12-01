using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VoxType.Services;

namespace VoxType.UI.Pages;

/// <summary>
/// Model Center: storage summary and per-model download cards with live
/// progress, pause/resume/cancel/retry and SHA-256 verification. Only real
/// model states are shown.
/// </summary>
public partial class ModelCenterPage : UserControl
{
    /// <summary>Binds one model's named controls to a ModelKind.</summary>
    private sealed class ModelCard
    {
        public ModelKind Kind { get; }
        public ModelMetadata Meta { get; }
        public TextBlock Status { get; }
        public TextBlock Size { get; }
        public ProgressBar Progress { get; }
        public Button DownloadBtn { get; }
        public Button PauseBtn { get; }
        public Button CancelBtn { get; }
        public Button RetryBtn { get; }
        public Button VerifyBtn { get; }
        public TextBlock FileText { get; }
        public TextBlock UrlText { get; }
        public TextBlock ShaText { get; }

        public ModelCard(ModelKind kind, ModelMetadata meta,
            TextBlock status, TextBlock size, ProgressBar progress,
            Button downloadBtn, Button pauseBtn, Button cancelBtn, Button retryBtn, Button verifyBtn,
            TextBlock fileText, TextBlock urlText, TextBlock shaText)
        {
            Kind = kind; Meta = meta; Status = status; Size = size; Progress = progress;
            DownloadBtn = downloadBtn; PauseBtn = pauseBtn; CancelBtn = cancelBtn;
            RetryBtn = retryBtn; VerifyBtn = verifyBtn;
            FileText = fileText; UrlText = urlText; ShaText = shaText;
        }
    }

    private readonly List<ModelCard> _cards = new();
    private ModelManagerService? _models;
    private bool _unloaded = true;

    public ModelCenterPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _unloaded = false;
        _models = (Application.Current as App)?.ModelManagerService;
        BuildCards();

        if (_models is { } models)
        {
            models.StateChanged += Models_StateChanged;
        }

        RefreshStorage();
        RefreshCards();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _unloaded = true;
        if (_models is { } models)
        {
            models.StateChanged -= Models_StateChanged;
        }
    }

    private void BuildCards()
    {
        if (_models is null) return;
        if (_cards.Count > 0) return;

        var en = ModelManagerService.EnglishModel;
        var bn = ModelManagerService.BengaliModel;

        _cards.Add(new ModelCard(en.Kind, en, EnStatus, EnSize, EnProgress,
            EnDownloadBtn, EnPauseBtn, EnCancelBtn, EnRetryBtn, EnVerifyBtn,
            EnFileText, EnUrlText, EnShaText));
        _cards.Add(new ModelCard(bn.Kind, bn, BnStatus, BnSize, BnProgress,
            BnDownloadBtn, BnPauseBtn, BnCancelBtn, BnRetryBtn, BnVerifyBtn,
            BnFileText, BnUrlText, BnShaText));

        foreach (ModelCard card in _cards)
        {
            card.FileText.Text = $"File: {card.Meta.FileName}";
            card.UrlText.Text = $"Source: {card.Meta.Url}";
            card.ShaText.Text = "SHA-256: not verified yet";
        }
    }

    private void Models_StateChanged()
    {
        if (_unloaded) return;
        try
        {
            Dispatcher.Invoke(() =>
            {
                RefreshStorage();
                RefreshCards();
            });
        }
        catch
        {
            // Dispatcher may be shutting down.
        }
    }

    private void RefreshStorage()
    {
        if (_models is null) return;

        long used = _models.Models.Sum(m => _models.GetLocalBytes(m.Kind));
        long required = _models.TotalRequiredBytes;

        StorageUsedText.Text = FormatBytes(used);
        StorageRequiredText.Text = FormatBytes(required);

        try
        {
            string dir = ModelManagerService.ModelDirectory;
            var drive = new DriveInfo(Path.GetPathRoot(dir) ?? "C:\\");
            StorageAvailableText.Text = FormatBytes(drive.AvailableFreeSpace);
        }
        catch
        {
            StorageAvailableText.Text = "—";
        }

        ModelDirText.Text = ModelManagerService.ModelDirectory;
    }

    private void RefreshCards()
    {
        if (_models is null) return;
        foreach (ModelCard card in _cards)
        {
            ApplyState(card, _models.GetState(card.Kind));
        }
    }

    private void ApplyState(ModelCard card, ModelDownloadState state)
    {
        (string label, string brush) = state switch
        {
            ModelDownloadState.Installed => ("Installed", "AccentEmerald"),
            ModelDownloadState.Missing => ("Missing", "TextMuted"),
            ModelDownloadState.Downloading => ("Downloading", "AccentCyan"),
            ModelDownloadState.Paused => ("Paused", "AccentAmber"),
            ModelDownloadState.Verifying => ("Verifying", "AccentAmber"),
            ModelDownloadState.Corrupted => ("Corrupted", "AccentCrimson"),
            ModelDownloadState.DownloadFailed => ("Download failed", "AccentCrimson"),
            _ => ("Unknown", "TextMuted")
        };

        card.Status.Text = label;
        card.Status.Foreground = (Brush)FindResource(brush);

        bool downloading = state == ModelDownloadState.Downloading;
        bool paused = state == ModelDownloadState.Paused;
        bool verifying = state == ModelDownloadState.Verifying;

        card.Progress.Visibility = downloading || paused || verifying
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (verifying) card.Progress.Value = 100;

        card.DownloadBtn.Visibility = state == ModelDownloadState.Missing ? Visibility.Visible : Visibility.Collapsed;
        card.PauseBtn.Visibility = downloading || paused ? Visibility.Visible : Visibility.Collapsed;
        card.PauseBtn.Content = paused ? "Resume" : "Pause";
        card.CancelBtn.Visibility = downloading || paused ? Visibility.Visible : Visibility.Collapsed;
        card.RetryBtn.Visibility = state == ModelDownloadState.DownloadFailed || state == ModelDownloadState.Corrupted
            ? Visibility.Visible
            : Visibility.Collapsed;
        card.VerifyBtn.Visibility = state == ModelDownloadState.Installed ? Visibility.Visible : Visibility.Collapsed;

        long local = _models?.GetLocalBytes(card.Kind) ?? 0;
        long expected = card.Meta.ExpectedBytes;
        card.Size.Text = local > 0
            ? $"{FormatBytes(local)} on disk · {FormatBytes(expected)} required"
            : $"{FormatBytes(expected)} required";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        double mb = bytes / (1024.0 * 1024.0);
        if (mb >= 1024) return $"{mb / 1024:F2} GB";
        if (mb < 1) return $"{bytes / 1024.0:F0} KB";
        return $"{mb:F1} MB";
    }

    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        if (_models is not { } models || sender is not Button { Tag: string tag }) return;
        ModelCard? card = FindCard(tag);
        if (card is null) return;

        try
        {
            await models.StartDownloadAsync(card.Kind, p =>
            {
                if (_unloaded) return;
                try
                {
                    Dispatcher.Invoke(() =>
                    {
                        card.Progress.Visibility = Visibility.Visible;
                        card.Progress.Value = p.Percent;
                        card.Size.Text = $"{FormatBytes(p.BytesDone)} / {FormatBytes(p.TotalBytes)} · {p.SpeedText}";
                    });
                }
                catch
                {
                    // Dispatcher may be shutting down.
                }
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "VoxType — Download", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (_models is not { } models) return;
        if (models.GetState(models.Models[0].Kind) is ModelDownloadState.Downloading or ModelDownloadState.Paused)
        {
            // Determine which card is active by checking the active state.
            ModelKind active = models.Models.First(m =>
                models.GetState(m.Kind) is ModelDownloadState.Downloading or ModelDownloadState.Paused).Kind;
            if (models.GetState(active) == ModelDownloadState.Paused)
            {
                models.ResumeDownload();
            }
            else
            {
                models.PauseDownload();
            }
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _models?.CancelDownload();
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (_models is not { } models || sender is not Button { Tag: string tag }) return;
        ModelCard? card = FindCard(tag);
        if (card is null) return;

        try
        {
            _ = models.StartDownloadAsync(card.Kind, p =>
            {
                if (_unloaded) return;
                try
                {
                    Dispatcher.Invoke(() =>
                    {
                        card.Progress.Visibility = Visibility.Visible;
                        card.Progress.Value = p.Percent;
                        card.Size.Text = $"{FormatBytes(p.BytesDone)} / {FormatBytes(p.TotalBytes)} · {p.SpeedText}";
                    });
                }
                catch { }
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "VoxType — Download", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        if (_models is not { } models || sender is not Button { Tag: string tag }) return;
        ModelCard? card = FindCard(tag);
        if (card is null) return;

        card.ShaText.Text = "SHA-256: computing…";
        string hash = await models.VerifyAsync(card.Kind);
        card.ShaText.Text = string.IsNullOrEmpty(hash) ? "SHA-256: verification failed" : $"SHA-256: {hash}";
    }

    private void Details_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } btn) return;

        bool en = tag == "EnDetails";
        StackPanel panel = en ? EnDetails : BnDetails;
        panel.Visibility = panel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        btn.Content = panel.Visibility == Visibility.Visible ? "Details ▾" : "Details ▸";
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(ModelManagerService.ModelDirectory);
        }
        catch
        {
            // Clipboard may be busy.
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = ModelManagerService.ModelDirectory;
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore explorer launch failures.
        }
    }

    private ModelCard? FindCard(string tag) =>
        _cards.Find(c => string.Equals(c.Kind.ToString(), tag, StringComparison.OrdinalIgnoreCase));
}