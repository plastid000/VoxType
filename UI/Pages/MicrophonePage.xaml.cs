using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NAudio.Wave;
using VoxType.Services;

namespace VoxType.UI.Pages;

/// <summary>
/// Microphone: device picker with availability detection, a live 24-segment
/// LED input level meter and a subtle waveform, all driven by the shared
/// <see cref="AudioService.AudioLevelChanged"/> event. Unsubscribes on Unloaded.
/// </summary>
public partial class MicrophonePage : UserControl
{
    private enum MicState { NotTesting, Listening, AudioDetected, NoAudio, Unavailable }

    private readonly List<Border> _segments = new();
    private readonly List<Brush> _segmentColors = new();
    private readonly List<Rectangle> _waveBars = new();
    private readonly DispatcherTimer _levelTimer;
    private readonly Stopwatch _testSw = new();

    private float _currentLevel;
    private bool _micTesting;
    private bool _sawAudio;
    private bool _unloaded = true;

    public MicrophonePage()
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
        BuildMeter();
        BuildWaveform();
        PopulateDevices();
        SubscribeAudio();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _unloaded = true;
        UnsubscribeAudio();
        if (_micTesting)
        {
            _micTesting = false;
            if (Application.Current is App { AudioService: { } audio })
            {
                _ = audio.StopRecordingAndGetAudioAsync();
            }
        }
    }

    private void BuildMeter()
    {
        MicMeterGrid.Children.Clear();
        _segments.Clear();
        _segmentColors.Clear();
        for (int i = 0; i < 24; i++)
        {
            Brush color = i < 14
                ? (Brush)FindResource("AccentEmerald")
                : i < 20
                    ? (Brush)FindResource("AccentAmber")
                    : (Brush)FindResource("AccentCrimson");
            _segmentColors.Add(color);

            var seg = new Border
            {
                Background = (Brush)FindResource("BgHover"),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(1, 0, 1, 0)
            };
            _segments.Add(seg);
            MicMeterGrid.Children.Add(seg);
        }
    }

    private void BuildWaveform()
    {
        MicWaveform.Children.Clear();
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
            MicWaveform.Children.Add(bar);
        }
    }

    private void PopulateDevices()
    {
        int selected = SettingsService.Instance.SelectedMicDeviceIndex;
        MicCombo.Items.Clear();

        int count = WaveIn.DeviceCount;
        if (count == 0)
        {
            MicCombo.Items.Add("No microphone detected");
            MicCombo.SelectedIndex = 0;
            NoMicBanner.Visibility = Visibility.Visible;
            DeviceStatusText.Text = "Unavailable";
            DeviceStatusText.Foreground = (Brush)FindResource("AccentCrimson");
            SpecStatus.Text = "No capture devices";
            MicTestBtn.IsEnabled = false;
            SetMicState(MicState.Unavailable);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            var caps = WaveIn.GetCapabilities(i);
            string label = i == 0 ? $"{caps.ProductName} (default)" : caps.ProductName;
            MicCombo.Items.Add(label);
        }

        MicCombo.SelectedIndex = Math.Clamp(selected, 0, count - 1);
        NoMicBanner.Visibility = Visibility.Collapsed;
        DeviceStatusText.Text = "Detected";
        DeviceStatusText.Foreground = (Brush)FindResource("AccentEmerald");
        SpecStatus.Text = "Available";
        MicTestBtn.IsEnabled = true;
        SetMicState(MicState.NotTesting);
        UpdateSpecs();
    }

    private void UpdateSpecs()
    {
        if (MicCombo.SelectedIndex >= 0 && MicCombo.SelectedIndex < MicCombo.Items.Count)
        {
            SpecDevice.Text = MicCombo.SelectedItem?.ToString() ?? "Unknown";
        }
        else
        {
            SpecDevice.Text = "None";
        }
    }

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
        if (level > 0.02f) _sawAudio = true;
    }

    private void LevelTimer_Tick(object? sender, EventArgs e)
    {
        _currentLevel *= 0.86f;
        if (_currentLevel < 0.01f) _currentLevel = 0f;

        UpdateMeter(_currentLevel);
        UpdateWaveform(_currentLevel);

        if (_micTesting)
        {
            if (_sawAudio)
            {
                SetMicState(MicState.AudioDetected);
            }
            else if (_testSw.Elapsed.TotalSeconds > 2.5)
            {
                SetMicState(MicState.NoAudio);
            }
        }
    }

    private void UpdateMeter(float level)
    {
        for (int i = 0; i < _segments.Count; i++)
        {
            float threshold = (i + 1) / 24f;
            bool lit = level >= threshold;
            _segments[i].Background = lit ? _segmentColors[i] : (Brush)FindResource("BgHover");
        }
    }

    private void UpdateWaveform(float level)
    {
        for (int i = 0; i < _waveBars.Count; i++)
        {
            double factor = 0.35 + 0.65 * Math.Abs(Math.Sin((i + 1) * 0.72));
            _waveBars[i].Height = 2 + level * 30 * factor;
        }
    }

    private void SetMicState(MicState state)
    {
        switch (state)
        {
            case MicState.NotTesting:
                MicStateDot.Fill = (Brush)FindResource("TextFaint");
                MicStateText.Text = "Not testing";
                MicStateText.Foreground = (Brush)FindResource("TextMuted");
                break;
            case MicState.Listening:
                MicStateDot.Fill = (Brush)FindResource("AccentCyan");
                MicStateText.Text = "Listening…";
                MicStateText.Foreground = (Brush)FindResource("AccentCyan");
                break;
            case MicState.AudioDetected:
                MicStateDot.Fill = (Brush)FindResource("AccentEmerald");
                MicStateText.Text = "Audio detected";
                MicStateText.Foreground = (Brush)FindResource("AccentEmerald");
                break;
            case MicState.NoAudio:
                MicStateDot.Fill = (Brush)FindResource("AccentAmber");
                MicStateText.Text = "No audio detected (check input volume)";
                MicStateText.Foreground = (Brush)FindResource("AccentAmber");
                break;
            case MicState.Unavailable:
                MicStateDot.Fill = (Brush)FindResource("AccentCrimson");
                MicStateText.Text = "Microphone unavailable";
                MicStateText.Foreground = (Brush)FindResource("AccentCrimson");
                break;
        }
    }

    private void MicTestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is not App { AudioService: { } audio }) return;

        if (_micTesting)
        {
            _micTesting = false;
            _ = audio.StopRecordingAndGetAudioAsync(); // discard — mic check only
            MicTestBtn.Content = "Start Live Test";
            MicTestBtn.Background = (Brush)FindResource("AccentEmerald");
            MicTestStatus.Text = "Ready";
            SetMicState(MicState.NotTesting);
        }
        else
        {
            _micTesting = true;
            _sawAudio = false;
            _testSw.Restart();
            audio.StartRecording();
            MicTestBtn.Content = "Stop Test";
            MicTestBtn.Background = (Brush)FindResource("AccentCrimson");
            MicTestStatus.Text = "Listening…";
            SetMicState(MicState.Listening);
        }
    }

    private void MicCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_unloaded || MicCombo.SelectedIndex < 0) return;
        SettingsService.Instance.SelectedMicDeviceIndex = MicCombo.SelectedIndex;
        UpdateSpecs();
    }

    private void RefreshDevices_Click(object sender, RoutedEventArgs e)
    {
        PopulateDevices();
        MicTestStatus.Text = "Devices refreshed";
    }
}