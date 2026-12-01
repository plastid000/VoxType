using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NAudio.Wave;
using VoxType.Services;

namespace VoxType.UI.Pages;

/// <summary>
/// Home command center: live dictation hero card with a real-time waveform,
/// quick mic/engine controls, global shortcuts, usage stats, recent activity
/// and quick navigation. All live subscriptions stop on Unloaded so nothing
/// leaks while the page is swapped out of the navigation host.
/// </summary>
public partial class HomePage : UserControl
{
    private readonly List<Rectangle> _waveBars = new();
    private readonly DispatcherTimer _levelTimer;
    private readonly List<HistoryEntry> _recent = new();
    private float _currentLevel;
    private bool _isTestMicActive;
    private bool _unloaded = true;
    private string _filter = "All";

    public HomePage()
    {
        InitializeComponent();
        _levelTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _levelTimer.Tick += LevelTimer_Tick;
        _levelTimer.Start();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _unloaded = false;
        BuildWaveform();
        PopulateMics();
        SyncEngineCombo();
        SubscribeAudio();
        RefreshStats();
        RefreshRecent();
        SyncHeroFromRecording();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _unloaded = true;
        UnsubscribeAudio();

        // Auto-stop a running mic check so the capture device is never leaked.
        if (_isTestMicActive)
        {
            _isTestMicActive = false;
            if (Application.Current is App { AudioService: { } audio })
            {
                _ = audio.StopRecordingAndGetAudioAsync();
            }
        }
    }

    private void BuildWaveform()
    {
        WaveformGrid.Children.Clear();
        _waveBars.Clear();
        for (int i = 0; i < 24; i++)
        {
            var bar = new Rectangle
            {
                Fill = (Brush)FindResource("AccentCyan"),
                Height = 2,
                VerticalAlignment = VerticalAlignment.Bottom,
                RadiusX = 1.5,
                RadiusY = 1.5
            };
            _waveBars.Add(bar);
            WaveformGrid.Children.Add(bar);
        }
    }

    private void PopulateMics()
    {
        int selected = SettingsService.Instance.SelectedMicDeviceIndex;
        MicCombo.Items.Clear();
        for (int i = 0; i < WaveIn.DeviceCount; i++)
        {
            var caps = WaveIn.GetCapabilities(i);
            MicCombo.Items.Add($"{caps.ProductName} (device {i})");
        }
        if (MicCombo.Items.Count == 0)
        {
            MicCombo.Items.Add("No microphone detected");
        }
        MicCombo.SelectedIndex = Math.Clamp(selected, 0, Math.Max(0, MicCombo.Items.Count - 1));
    }

    private void SyncEngineCombo() =>
        EngineCombo.SelectedIndex = SettingsService.Instance.UseGeminiForBangla ? 1 : 0;

    private void SubscribeAudio()
    {
        if (Application.Current is App { AudioService: { } audio })
        {
            audio.AudioLevelChanged += OnAudioLevel;
        }
    }

    private void UnsubscribeAudio()
    {
        if (Application.Current is App { AudioService: { } audio })
        {
            audio.AudioLevelChanged -= OnAudioLevel;
        }
    }

    private void OnAudioLevel(float level)
    {
        if (_unloaded) return;
        _currentLevel = Math.Max(_currentLevel, level);
    }

    private void LevelTimer_Tick(object? sender, EventArgs e)
    {
        _currentLevel *= 0.86f;
        if (_currentLevel < 0.01f) _currentLevel = 0f;

        for (int i = 0; i < _waveBars.Count; i++)
        {
            double factor = 0.35 + 0.65 * Math.Abs(Math.Sin((i + 1) * 0.72));
            _waveBars[i].Height = 3 + _currentLevel * 54 * factor;
        }

        SyncHeroFromRecording();
    }

    private void SyncHeroFromRecording()
    {
        bool recording = Application.Current is App { IsRecording: true };
        if (recording)
        {
            DictateBtn.Content = "Stop Dictation";
            DictateBtn.Background = (Brush)FindResource("AccentCrimson");
            HeroStatusDot.Fill = (Brush)FindResource("AccentCyan");
            HeroStatusText.Text = "Listening…";
            HeroStatusText.Foreground = (Brush)FindResource("AccentCyan");
        }
        else
        {
            DictateBtn.Content = "Start Dictation";
            DictateBtn.Background = (Brush)FindResource("AccentEmerald");
            bool ready = Application.Current is App { WhisperReady: true };
            HeroStatusDot.Fill = (Brush)(ready ? FindResource("AccentEmerald") : FindResource("AccentAmber"));
            HeroStatusText.Text = ready ? "Ready" : "Starting…";
            HeroStatusText.Foreground = (Brush)FindResource("TextPrimary");
        }
    }

    private void Dictate_Click(object sender, RoutedEventArgs e)
    {
        var app = Application.Current as App;
        if (app is null) return;
        app.ToggleDashboardDictation(LangCombo.SelectedIndex == 1 ? "BN" : "EN");
        SyncHeroFromRecording();
    }

    private void TestShortcutBn_Click(object sender, RoutedEventArgs e) =>
        (Application.Current as App)?.ToggleDashboardDictation("BN");

    private void TestShortcutEn_Click(object sender, RoutedEventArgs e) =>
        (Application.Current as App)?.ToggleDashboardDictation("EN");

    private void TestMic_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is not App { AudioService: { } audio }) return;

        if (_isTestMicActive)
        {
            _isTestMicActive = false;
            TestMicBtn.Content = "Test Mic";
            _ = audio.StopRecordingAndGetAudioAsync(); // discard — mic check only
        }
        else
        {
            _isTestMicActive = true;
            TestMicBtn.Content = "Stop Test";
            audio.StartRecording();
        }
    }

    private void MicCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_unloaded || MicCombo.SelectedIndex < 0) return;
        SettingsService.Instance.SelectedMicDeviceIndex = MicCombo.SelectedIndex;
    }

    private void EngineCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_unloaded || EngineCombo.SelectedIndex < 0) return;
        SettingsService.Instance.UseGeminiForBangla = EngineCombo.SelectedIndex == 1;
    }

    private void RefreshStats()
    {
        if (Application.Current is not App app) return;
        TotalTranscriptions.Text = app.HistoryService.GetTotalCount().ToString("N0");
        TotalWords.Text = app.HistoryService.GetTotalWordCount().ToString("N0");
        ActiveEngineValue.Text = app.WhisperReady ? "Ready" : "Starting…";
        ActiveEngineValue.Foreground = (Brush)(app.WhisperReady
            ? FindResource("AccentEmerald")
            : FindResource("AccentAmber"));
    }

    private void RefreshRecent()
    {
        if (Application.Current is App app)
        {
            _recent.Clear();
            _recent.AddRange(app.HistoryService.GetRecentEntries(100));
        }
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        IEnumerable<HistoryEntry> items = _filter switch
        {
            "BN" => _recent.Where(x => string.Equals(x.Language, "BN", StringComparison.OrdinalIgnoreCase)),
            "EN" => _recent.Where(x => string.Equals(x.Language, "EN", StringComparison.OrdinalIgnoreCase)),
            _ => _recent
        };
        RecentList.ItemsSource = items.ToList();
    }

    private void FilterTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        _filter = tag;
        ApplyFilter();
    }

    private void CopyEntry_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HistoryEntry entry } btn) return;
        Clipboard.SetText(entry.Text);
        ShowCopied(btn);
    }

    private void Goto_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Window.GetWindow(this) is MainWindow mw)
        {
            mw.NavigateTo(tag);
        }
    }

    private static void ShowCopied(Button btn)
    {
        btn.Content = "Copied!";
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        timer.Tick += (_, _) => { btn.Content = "Copy"; timer.Stop(); };
        timer.Start();
    }
}