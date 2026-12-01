using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace VoxType.UI;

/// <summary>
/// Interaction logic for FloatingPillWindow.
/// A sleek, dark-mode, frameless, always-on-top floating pill window.
/// Language modes: EN, BN (clicks toggle).
/// </summary>
public partial class FloatingPillWindow : Window
{
    // Win32 API for WS_EX_NOACTIVATE
    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private const int GWL_EX_STYLE = -16;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    // Window state
    private bool _isListening = false;
    private string _currentLanguage = "EN";
    private string _currentStatus = "Idle";
    private readonly string[] _languages = { "EN", "BN" };

    public FloatingPillWindow()
    {
        InitializeComponent();
        InitializeWindow();
        Loaded += OnPillLoaded;
        Closed += OnPillClosed;
    }

    // ─── Live telemetry: mini waveform + elapsed session timer ───

    private readonly Border?[] _waveBars = new Border[12];
    private readonly Random _rng = new();
    private float _level;
    private System.Windows.Threading.DispatcherTimer? _waveTimer;
    private System.Windows.Threading.DispatcherTimer? _elapsedTimer;
    private DateTime _sessionStart;

    private void OnPillLoaded(object sender, RoutedEventArgs e)
    {
        for (int i = 0; i < 12; i++)
        {
            _waveBars[i] = FindName($"MiniWave{i}") as Border;
        }

        if (Application.Current is App app && app.AudioService is { } audio)
        {
            audio.AudioLevelChanged += OnPillAudioLevelChanged;
        }

        _waveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _waveTimer.Tick += (_, _) => AnimateWave();
        _waveTimer.Start();

        _elapsedTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _elapsedTimer.Tick += (_, _) => UpdateElapsed();
    }

    private void OnPillClosed(object? sender, EventArgs e)
    {
        TeardownTelemetry();
    }

    private void TeardownTelemetry()
    {
        if (Application.Current is App app && app.AudioService is { } audio)
        {
            audio.AudioLevelChanged -= OnPillAudioLevelChanged;
        }
        _waveTimer?.Stop();
        _elapsedTimer?.Stop();
    }

    private void OnPillAudioLevelChanged(float level)
    {
        _level = Math.Clamp(level, 0f, 1f);
    }

    private void AnimateWave()
    {
        double baseHeight = 3 + _level * 11;
        for (int i = 0; i < _waveBars.Length; i++)
        {
            if (_waveBars[i] is not { } bar) continue;
            double jitter = _rng.NextDouble() * 3.5;
            double target = 3 + Math.Max(0, baseHeight - 3) * (0.55 + 0.45 * Math.Sin(i * 1.1 + _rng.NextDouble())) + jitter;
            bar.Height = Math.Clamp(target, 3, 15);
        }
    }

    private void UpdateElapsed()
    {
        TimeSpan elapsed = DateTime.Now - _sessionStart;
        TimerText.Text = $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
    }

    private void InitializeWindow()
    {
        double screenWidth = SystemParameters.PrimaryScreenWidth;
        double screenHeight = SystemParameters.PrimaryScreenHeight;
        double pillWidth = 304;
        double pillHeight = 76;

        double left = (screenWidth - pillWidth) / 2;
        double top = screenHeight - pillHeight - 40;

        this.Left = left;
        this.Top = top;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLong(hwnd, GWL_EX_STYLE);
        exStyle |= WS_EX_NOACTIVATE;
        exStyle |= WS_EX_TOOLWINDOW;
        SetWindowLong(hwnd, GWL_EX_STYLE, exStyle);
    }

    // Drag from the root container. Buttons and the language toggle mark their
    // own MouseLeftButtonDown as handled, so only clicks on the pill chrome
    // reach here and start the modal drag.
    private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            this.DragMove();
        }
    }

    private void StartStopButton_Click(object sender, RoutedEventArgs e)
    {
        // Toggling goes through SetListening so the status transition rules
        // (never clobber "Transcribing...") live in exactly one place.
        SetListening(!_isListening);
        StartStopButtonClick?.Invoke();
    }

    // Cycle EN <-> BN
    // Cycle EN <-> BN
    private void LanguageToggle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        int currentIndex = Array.IndexOf(_languages, _currentLanguage);
        int nextIndex = (currentIndex + 1) % _languages.Length;
        _currentLanguage = _languages[nextIndex];
        LanguageToggle.Text = _currentLanguage;
        UpdateLanguageBadge();
        LanguageToggleClicked?.Invoke();

        // Consume the event so the pill does not start dragging.
        e.Handled = true;
    }

    /// <summary>BN = electric cyan badge, EN = emerald badge.</summary>
    private void UpdateLanguageBadge()
    {
        // BN = electric cyan badge, EN = emerald badge. The monochrome green
        // identity keeps both states readable; BN uses a slightly lighter
        // emerald so the badge still reads as "the other language".
        bool bn = string.Equals(_currentLanguage, "BN", StringComparison.Ordinal);
        Color color = bn
            ? Color.FromRgb(0x37, 0xC2, 0x8A)   // lighter emerald
            : Color.FromRgb(0x20, 0xA8, 0x75);  // VxAccent

        LanguageBadge.Background = new System.Windows.Media.SolidColorBrush(color)
        {
            Opacity = 0.1
        };
        LanguageBadge.BorderBrush = new System.Windows.Media.SolidColorBrush(color)
        {
            Opacity = 0.2
        };
        LanguageToggle.Foreground = new System.Windows.Media.SolidColorBrush(color);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        this.Hide();
        PillHidden?.Invoke();
    }

    /// <summary>
    /// Sets the pill status text + indicator dot. Safe from any thread: the
    /// update is marshaled to the WPF dispatcher. All processing-family
    /// statuses ("Processing", "Processing...", "Transcribing...") are
    /// normalized to the clear "Transcribing..." label so a string mismatch
    /// can never silently fall back to Idle.
    /// </summary>
    public void SetStatus(string status)
    {
        string normalized = NormalizeStatus(status);
        RunOnUi(() =>
        {
            _currentStatus = normalized;
            StatusText.Text = normalized;
            UpdateIndicator(normalized);
        });
    }

    private static string NormalizeStatus(string status) => status switch
    {
        "Processing" => "Transcribing...",
        "Processing..." => "Transcribing...",
        "Transcribing" => "Transcribing...",
        "Transcribing..." => "Transcribing...",
        _ => status
    };

    /// <summary>
    /// Runs the action on the WPF dispatcher thread: inline when already on
    /// it, Dispatcher.InvokeAsync otherwise.
    /// </summary>
    private void RunOnUi(Action action)
    {
        if (Dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.InvokeAsync(action);
        }
    }

    public void SetListening(bool listening)
    {
        RunOnUi(() =>
        {
            _isListening = listening;
            StartStopButton.Content = listening ? "■" : "▶";

            if (listening)
            {
                _sessionStart = DateTime.Now;
                TimerText.Text = "00:00";
                _elapsedTimer?.Start();
                SetStatus("Listening");
            }
            else
            {
                _elapsedTimer?.Stop();
                if (_currentStatus == "Listening")
                {
                    // Capture stopped and nothing else owns the status yet -> fall
                    // back to Idle. When the caller has already moved us to
                    // "Transcribing..." (PTT stop), the session owner returns the
                    // pill to Idle only after transcription + paste finish, so this
                    // must NOT clobber the processing status.
                    SetStatus("Idle");
                }
            }
        });
    }

    public void SetLanguage(string language)
    {
        RunOnUi(() =>
        {
            if (language is not null && language != _currentLanguage)
            {
                _currentLanguage = language;
                LanguageToggle.Text = language;
            }
            UpdateLanguageBadge();
        });
    }

    private void UpdateIndicator(string status)
    {
        System.Windows.Media.Brush brush;
        switch (status)
        {
            case "Listening":
                // Emerald — capturing
                brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x20, 0xA8, 0x75));
                break;
            case "Transcribing...":
            case "Processing":
            case "Processing...":
                // Emerald — working
                brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x20, 0xA8, 0x75));
                break;
            case "Inserted":
                brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x20, 0xA8, 0x75));
                break;
            case "Error":
            case "BN model missing":
            case "EN model missing":
            case "Model Missing":
                // Crimson
                brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD9, 0x53, 0x5F));
                break;
            case "Idle":
            default:
                brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xA1, 0xAC, 0xA5));
                break;
        }
        StatusIndicator.Fill = brush;
    }

    public string CurrentLanguage => _currentLanguage;

    // Events for external handlers
    public event Action? StartStopButtonClick;
    public event Action? LanguageToggleClicked;
    public event Action? PillHidden;
}