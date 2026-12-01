using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VoxType.Services;

namespace VoxType.UI;

/// <summary>
/// 6-step first-run onboarding: Welcome → System Check → Models →
/// AI & API Keys → Microphone → Ready. Finishing or skipping sets
/// <see cref="SettingsService.FirstRunCompleted"/>.
/// </summary>
public partial class SetupWizardWindow : Window
{
    private const string SubtitleBase = "Step {0} of 6 — {1}";
    private static readonly string[] StepNames =
        { "Welcome", "System Check", "Models", "AI & API Keys", "Microphone", "Ready" };

    private int _step;
    private bool _syncingDevices;

    // Dedicated microphone-test capture — fully isolated from the dictation
    // pipeline so testing never interferes with an active session.
    private NAudio.Wave.WaveIn? _testCapture;
    private readonly System.Diagnostics.Stopwatch _testWatch = new();
    private System.Windows.Threading.DispatcherTimer? _micDecayTimer;
    private float _micLevel;
    private bool _micHasSignal;

    // Live mic-test tuning: detection threshold and the silence watchdog.
    private const float MicDetectThreshold = 0.04f;
    private const double MicSilentTimeoutSec = 2.5;
    private const float MicLevelDecay = 0.86f;

    private enum MicTestState { NotTesting, Listening, Detected, Silent, Error }
    private bool _showingWizardKey1;
    private bool _showingWizardKey2;

    public SetupWizardWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => ShowStep(0);
        Unloaded += (_, _) => ShutdownMicStep();
        Closed += (_, _) => ShutdownMicStep();
    }

    private void ShowStep(int step)
    {
        _step = Math.Clamp(step, 0, 5);
        ShutdownMicStep();

        StepWelcome.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        StepSystemCheck.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        StepModels.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        StepApiKeys.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        StepMicrophone.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;
        StepReady.Visibility = _step == 5 ? Visibility.Visible : Visibility.Collapsed;

        for (int i = 0; i < 6; i++)
        {
            var dot = (Ellipse)FindName($"Dot{i}");
            dot.Fill = i <= _step
                ? (Brush)FindResource("AccentEmerald")
                : new SolidColorBrush(Color.FromRgb(0x34, 0x3E, 0x38));
        }

        StepSubtitle.Text = string.Format(SubtitleBase, _step + 1, StepNames[_step]);
        BackButton.IsEnabled = _step > 0;
        NextButton.Content = _step == 5 ? "Start Using VoxType" : "Next";
        SkipButton.Visibility = _step == 5 ? Visibility.Collapsed : Visibility.Visible;

        switch (_step)
        {
            case 1: EnterSystemCheck(); break;
            case 2: EnterModels(); break;
            case 3: EnterApiKeys(); break;
            case 4: EnterMicrophone(); break;
        }
    }

    private void EnterSystemCheck()
    {
        OsValue.Text = $"Windows {Environment.OSVersion.Version.Major}.{Environment.OSVersion.Version.Minor}";
        NetValue.Text = $".NET {Environment.Version}";
        try
        {
            var drive = new DriveInfo(System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)) ?? "C:\\");
            DiskValue.Text = $"{drive.AvailableFreeSpace / (1024.0 * 1024 * 1024):F1} GB free";
        }
        catch
        {
            DiskValue.Text = "unknown";
        }
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_step == 5) { Complete(); return; }
        ShowStep(_step + 1);
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 0) ShowStep(_step - 1);
    }

    private void Skip_Click(object sender, RoutedEventArgs e) => Complete();

    private void Complete()
    {
        ShutdownMicStep();
        SettingsService.Instance.FirstRunCompleted = true;
        Close();
    }

    // ─── AI & API Keys step (optional) ───

    private void EnterApiKeys()
    {
        WizardKey1Box.Password = string.Empty;
        WizardKey1Text.Text = string.Empty;
        WizardKey2Box.Password = string.Empty;
        WizardKey2Text.Text = string.Empty;
        _showingWizardKey1 = false;
        _showingWizardKey2 = false;
        WizardKey1ShowBtn.Content = "Show";
        WizardKey2ShowBtn.Content = "Show";

        WizardKeyFeedback.Text = SettingsService.Instance.HasAnyGeminiKey
            ? "A Gemini key is already saved — enter a new one to replace it. Leave empty and press Skip to run 100% offline."
            : "Optional — leave empty and press Skip (or Next) to run 100% offline with local Whisper models.";
        WizardKeyFeedback.Foreground = (Brush)FindResource("TextMuted");
    }

    private void WizardKey1Show_Click(object sender, RoutedEventArgs e)
    {
        _showingWizardKey1 = !_showingWizardKey1;
        if (_showingWizardKey1)
        {
            WizardKey1Text.Text = WizardKey1Box.Password;
            WizardKey1Text.Visibility = Visibility.Visible;
            WizardKey1Box.Visibility = Visibility.Collapsed;
            WizardKey1ShowBtn.Content = "Hide";
        }
        else
        {
            WizardKey1Box.Password = WizardKey1Text.Text;
            WizardKey1Box.Visibility = Visibility.Visible;
            WizardKey1Text.Visibility = Visibility.Collapsed;
            WizardKey1ShowBtn.Content = "Show";
        }
    }

    private void WizardKey2Show_Click(object sender, RoutedEventArgs e)
    {
        _showingWizardKey2 = !_showingWizardKey2;
        if (_showingWizardKey2)
        {
            WizardKey2Text.Text = WizardKey2Box.Password;
            WizardKey2Text.Visibility = Visibility.Visible;
            WizardKey2Box.Visibility = Visibility.Collapsed;
            WizardKey2ShowBtn.Content = "Hide";
        }
        else
        {
            WizardKey2Box.Password = WizardKey2Text.Text;
            WizardKey2Box.Visibility = Visibility.Visible;
            WizardKey2Text.Visibility = Visibility.Collapsed;
            WizardKey2ShowBtn.Content = "Show";
        }
    }

    private async void WizardKeySaveTest_Click(object sender, RoutedEventArgs e)
    {
        string key1 = (_showingWizardKey1 ? WizardKey1Text.Text : WizardKey1Box.Password).Trim();
        string key2 = (_showingWizardKey2 ? WizardKey2Text.Text : WizardKey2Box.Password).Trim();

        WizardKeyFeedback.Text = "Saving…";
        WizardKeyFeedback.Foreground = (Brush)FindResource("TextMuted");

        if (key1.Length > 0)
        {
            SettingsService.Instance.GeminiApiKey = key1;
        }
        if (key2.Length > 0)
        {
            SettingsService.Instance.GeminiApiKey2 = key2;
        }
        SettingsService.Instance.Save();

        if (key1.Length == 0 && key2.Length == 0)
        {
            WizardKeyFeedback.Text = "Both keys were empty — existing keys kept. VoxType will run 100% offline.";
            WizardKeyFeedback.Foreground = (Brush)FindResource("AccentAmber");
            return;
        }

        WizardKeyFeedback.Text = "Testing connection…";
        WizardKeyFeedback.Foreground = (Brush)FindResource("AccentAmber");

        var gemini = (Application.Current as App)?.GeminiService;
        if (gemini is null)
        {
            WizardKeyFeedback.Text = "Keys saved (DPAPI). The Gemini service is not ready — test later in Language & AI.";
            WizardKeyFeedback.Foreground = (Brush)FindResource("AccentAmber");
            return;
        }

        (bool ok, string message) = await gemini.TestConnectionAsync(key1.Length > 0 ? key1 : key2);
        WizardKeyFeedback.Text = ok
            ? $"Connected — Gemini Hybrid is ready. {message}"
            : $"{message} You can still dictate 100% offline.";
        WizardKeyFeedback.Foreground = (Brush)(ok ? FindResource("AccentEmerald") : FindResource("AccentCrimson"));
    }
    private void EnterModels()
    {
        if (Application.Current is not App app || app.ModelManagerService is not { } mm)
        {
            EnModelStatus.Text = "Service unavailable";
            BnModelStatus.Text = "Service unavailable";
            return;
        }
        UpdateModelStatus(mm, ModelKind.English, EnModelStatus, EnDownloadBtn);
        UpdateModelStatus(mm, ModelKind.Bengali, BnModelStatus, BnDownloadBtn);
    }

    private static void UpdateModelStatus(ModelManagerService mm, ModelKind kind,
        TextBlock status, Button download)
    {
        var state = mm.GetState(kind);
        long bytes = mm.GetLocalBytes(kind);
        ModelMetadata meta = kind == ModelKind.English
            ? ModelManagerService.EnglishModel
            : ModelManagerService.BengaliModel;
        string size = bytes > 0
            ? $"{bytes / (1024.0 * 1024):F0} MB"
            : $"{meta.ExpectedBytes / (1024.0 * 1024):F0} MB expected";

        status.Text = state switch
        {
            ModelDownloadState.Installed => $"Installed — {size}",
            ModelDownloadState.Downloading => "Downloading…",
            ModelDownloadState.Paused => "Paused",
            ModelDownloadState.Corrupted => "Corrupted — retry download",
            ModelDownloadState.DownloadFailed => "Download failed — retry",
            _ => $"Missing — {size}"
        };
        status.Foreground = state == ModelDownloadState.Installed
            ? new SolidColorBrush(Color.FromRgb(0x20, 0xA8, 0x75))
            : new SolidColorBrush(Color.FromRgb(0xB8, 0x86, 0x3B));
        download.IsEnabled = state == ModelDownloadState.Missing || state == ModelDownloadState.DownloadFailed;
    }

    private async void StartModelDownload(ModelKind kind, TextBlock status, Button download)
    {
        if (Application.Current is not App app || app.ModelManagerService is not { } mm) return;
        download.IsEnabled = false;
        status.Text = "Downloading…";
        status.Foreground = new SolidColorBrush(Color.FromRgb(0x20, 0xA8, 0x75));
        try
        {
            await mm.StartDownloadAsync(kind, p =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    status.Text = $"{p.Percent:F0}% — {p.SpeedText}";
                    download.IsEnabled = false;
                });
            });
        }
        catch { }
        UpdateModelStatus(mm, kind, status, download);
    }

    private void EnDownload_Click(object sender, RoutedEventArgs e) =>
        StartModelDownload(ModelKind.English, EnModelStatus, EnDownloadBtn);

    private void BnDownload_Click(object sender, RoutedEventArgs e) =>
        StartModelDownload(ModelKind.Bengali, BnModelStatus, BnDownloadBtn);

    // ─── Microphone step ───

    private void EnterMicrophone()
    {
        _syncingDevices = true;
        DeviceCombo.Items.Clear();
        try
        {
            int count = NAudio.Wave.WaveIn.DeviceCount;
            for (int i = 0; i < count; i++)
            {
                var caps = NAudio.Wave.WaveIn.GetCapabilities(i);
                DeviceCombo.Items.Add(i == 0 ? $"{caps.ProductName} (default)" : caps.ProductName);
            }
        }
        catch
        {
            MicStatusText.Text = "No microphone detected";
        }
        DeviceCombo.SelectedIndex = Math.Max(0, Math.Min(SettingsService.Instance.SelectedMicDeviceIndex, DeviceCombo.Items.Count - 1));
        _syncingDevices = false;
        SetMicStatus(MicTestState.NotTesting);
        EnsureMicDecayTimer();
    }

    private void RefreshDevices_Click(object sender, RoutedEventArgs e) => EnterMicrophone();

    private void DeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingDevices || DeviceCombo.SelectedIndex < 0) return;
        SettingsService.Instance.SelectedMicDeviceIndex = DeviceCombo.SelectedIndex;
    }

    /// <summary>
    /// Test Microphone button: starts the dedicated capture on the selected
    /// device, or stops it again when a test is already running.
    /// </summary>
    private void TestMic_Click(object sender, RoutedEventArgs e)
    {
        if (_testCapture is null)
        {
            StartMicTest();
        }
        else
        {
            ShutdownMicStep();
        }
    }

    private void StartMicTest()
    {
        // Persist the device picked in the combo so both the wizard test and
        // real dictation use the same input.
        if (DeviceCombo.SelectedIndex >= 0)
        {
            SettingsService.Instance.SelectedMicDeviceIndex = DeviceCombo.SelectedIndex;
        }
        int deviceIndex = SettingsService.Instance.SelectedMicDeviceIndex;

        _micLevel = 0f;
        _micHasSignal = false;
        _testWatch.Restart();

        var capture = new NAudio.Wave.WaveIn
        {
            WaveFormat = new NAudio.Wave.WaveFormat(16000, 16, 1),
            BufferMilliseconds = 50,
            DeviceNumber = Math.Clamp(deviceIndex, 0, Math.Max(0, NAudio.Wave.WaveIn.DeviceCount - 1))
        };
        capture.DataAvailable += OnTestCaptureDataAvailable;

        try
        {
            capture.StartRecording();
        }
        catch (Exception ex)
        {
            capture.Dispose();
            SetMicStatus(MicTestState.Error, $"Mic test failed: {ex.Message}");
            return;
        }

        _testCapture = capture;
        TestMicBtn.Content = "Stop Test";
        EnsureMicDecayTimer();
        SetMicStatus(MicTestState.Listening);
    }

    /// <summary>
    /// Dedicated capture thread -> live level (peak 0..1). Marshaled onto the
    /// UI thread via Dispatcher.InvokeAsync; the decay timer smooths the bar.
    /// </summary>
    private void OnTestCaptureDataAvailable(object? sender, NAudio.Wave.WaveInEventArgs e)
    {
        float peak = 0f;
        const int bytesPerSample = 2; // 16-bit PCM
        int sampleCount = e.BytesRecorded / bytesPerSample;
        for (int i = 0; i < sampleCount; i++)
        {
            float sample = BitConverter.ToInt16(e.Buffer, i * bytesPerSample) / 32768.0f;
            float abs = sample < 0f ? -sample : sample;
            if (abs > peak) peak = abs;
        }
        float level = peak > 1f ? 1f : peak;

        Dispatcher.InvokeAsync(() =>
        {
            _micLevel = Math.Max(_micLevel, level);
            if (level > MicDetectThreshold)
            {
                _micHasSignal = true;
                SetMicStatus(MicTestState.Detected);
            }
        });
    }

    private void EnsureMicDecayTimer()
    {
        if (_micDecayTimer is not null) return;
        _micDecayTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _micDecayTimer.Tick += MicDecay_Tick;
        _micDecayTimer.Start();
    }

    private void MicDecay_Tick(object? sender, EventArgs e)
    {
        if (_testCapture is null) return;

        // Smooth decay so the bar responds to speech but never jitters.
        _micLevel *= MicLevelDecay;

        double trackWidth = 580.0;
        if (LevelBar.Parent is FrameworkElement track && track.ActualWidth > 0)
        {
            trackWidth = track.ActualWidth;
        }
        LevelBar.Width = Math.Clamp(_micLevel, 0f, 1f) * trackWidth;

        // Silence watchdog: no signal for > 2.5 s -> crimson hint.
        if (!_micHasSignal && _testWatch.Elapsed.TotalSeconds > MicSilentTimeoutSec)
        {
            SetMicStatus(MicTestState.Silent);
        }
    }

    private void SetMicStatus(MicTestState state, string? detail = null)
    {
        switch (state)
        {
            case MicTestState.NotTesting:
                MicStatusDot.Fill = (Brush)FindResource("TextFaint");
                MicStatusText.Text = "Not testing";
                MicStatusText.Foreground = (Brush)FindResource("TextMuted");
                break;
            case MicTestState.Listening:
                MicStatusDot.Fill = (Brush)FindResource("AccentAmber");
                MicStatusText.Text = "Listening... speak into your mic";
                MicStatusText.Foreground = (Brush)FindResource("AccentAmber");
                break;
            case MicTestState.Detected:
                MicStatusDot.Fill = (Brush)FindResource("AccentEmerald");
                MicStatusText.Text = "Audio detected — mic is working!";
                MicStatusText.Foreground = (Brush)FindResource("AccentEmerald");
                break;
            case MicTestState.Silent:
                MicStatusDot.Fill = (Brush)FindResource("AccentCrimson");
                MicStatusText.Text = "No audio detected — check Windows mic input";
                MicStatusText.Foreground = (Brush)FindResource("AccentCrimson");
                break;
            case MicTestState.Error:
                MicStatusDot.Fill = (Brush)FindResource("AccentCrimson");
                MicStatusText.Text = detail ?? "Mic test failed";
                MicStatusText.Foreground = (Brush)FindResource("AccentCrimson");
                break;
        }
    }

    /// <summary>
    /// Stops and disposes the dedicated mic-test capture, resets the level bar
    /// and returns the status to "Not testing". Idempotent — called when
    /// switching steps, closing the wizard, or toggling the test off.
    /// </summary>
    private void ShutdownMicStep()
    {
        if (_testCapture is { } capture)
        {
            _testCapture = null;
            capture.DataAvailable -= OnTestCaptureDataAvailable;
            try { capture.StopRecording(); } catch { /* driver hiccup on stop */ }
            capture.Dispose();
        }
        _micLevel = 0f;
        _micHasSignal = false;
        _testWatch.Reset();

        if (_micDecayTimer is { } timer)
        {
            timer.Stop();
            _micDecayTimer = null;
        }

        if (TestMicBtn is not null) TestMicBtn.Content = "Test Microphone";
        if (LevelBar is not null) LevelBar.Width = 0;
        if (MicStatusDot is not null && MicStatusText is not null)
        {
            SetMicStatus(MicTestState.NotTesting);
        }
    }
}