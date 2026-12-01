using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using NAudio.Wave;
using VoxType.Models;
using VoxType.Services;

namespace VoxType.UI.Pages;

/// <summary>
/// Voice Studio: a dedicated speech-testing workspace. A recessed OLED-style
/// "YOU SAID" canvas shows live engine telemetry and the transcript, while the
/// recording panel drives real capture + <see cref="App.TranscribeBufferAsync"/>.
/// Nothing is injected into other windows — results stay on this page.
/// </summary>
public partial class VoiceStudioPage : UserControl
{
    private enum StudioState { Empty, Ready, Listening, Processing, Completed, Error }

    /// <summary>One finished studio test shown in the Previous Tests list.</summary>
    private sealed record StudioTestEntry(string Text, string Meta);

    private readonly List<Rectangle> _waveBars = new();
    private readonly List<StudioTestEntry> _tests = new();
    private readonly DispatcherTimer _levelTimer;
    private float _currentLevel;
    private bool _studioRecording;
    private bool _unloaded = true;

    public VoiceStudioPage()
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
        PopulateEngines();
        SubscribeAudio();
        ApplyState(StudioState.Ready, "Ready — press Start Recording");
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _unloaded = true;
        UnsubscribeAudio();

        // Release the capture device if this page started a test recording.
        if (_studioRecording)
        {
            _studioRecording = false;
            if (Application.Current is App { AudioService: { } audio })
            {
                _ = audio.StopRecordingAndGetAudioAsync();
            }
        }
    }

    private void BuildWaveform()
    {
        StudioWaveform.Children.Clear();
        _waveBars.Clear();
        for (int i = 0; i < 24; i++)
        {
            var bar = new Rectangle
            {
                Fill = (Brush)FindResource("AccentEmerald"),
                Height = 2,
                VerticalAlignment = VerticalAlignment.Bottom,
                RadiusX = 1.5,
                RadiusY = 1.5
            };
            _waveBars.Add(bar);
            StudioWaveform.Children.Add(bar);
        }
    }

    private void PopulateMics()
    {
        int selected = SettingsService.Instance.SelectedMicDeviceIndex;
        StudioMicCombo.Items.Clear();
        for (int i = 0; i < WaveIn.DeviceCount; i++)
        {
            var caps = WaveIn.GetCapabilities(i);
            StudioMicCombo.Items.Add($"{caps.ProductName} (device {i})");
        }
        if (StudioMicCombo.Items.Count == 0)
        {
            StudioMicCombo.Items.Add("No microphone detected");
        }
        StudioMicCombo.SelectedIndex = Math.Clamp(selected, 0, Math.Max(0, StudioMicCombo.Items.Count - 1));
    }

    private void PopulateEngines()
    {
        StudioEngineCombo.Items.Clear();
        bool bn = StudioLangCombo.SelectedIndex == 0;
        if (bn)
        {
            StudioEngineCombo.Items.Add(new ComboBoxItem { Content = "Gemini Hybrid" });
            StudioEngineCombo.Items.Add(new ComboBoxItem { Content = "BengaliAI Local" });
            StudioEngineCombo.SelectedIndex = SettingsService.Instance.UseGeminiForBangla ? 0 : 1;
        }
        else
        {
            StudioEngineCombo.Items.Add(new ComboBoxItem { Content = "Gemini Hybrid" });
            StudioEngineCombo.Items.Add(new ComboBoxItem { Content = "Whisper Local" });
            // Default English to the online engine when its hybrid switch is on.
            StudioEngineCombo.SelectedIndex = SettingsService.Instance.UseGeminiForEnglish ? 0 : 1;
        }
        UpdateTelemetry();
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
    }

    private void UpdateTelemetry()
    {
        bool bn = StudioLangCombo.SelectedIndex == 0;
        string lang = bn ? "BN" : "EN";
        // Both languages now offer "Gemini Hybrid" at index 0 and a local
        // engine at index 1, so one mapping covers both. English used to be
        // hard coded to "WHISPER LOCAL", which made the badge lie while the
        // global hybrid switch was silently routing English to Gemini.
        string engine = StudioEngineCombo.SelectedIndex == 0 ? "GEMINI HYBRID" : "WHISPER LOCAL";
        StudioTelemetry.Text = $"{lang} • {engine}";
    }

    /// <summary>
    /// True when the Engine dropdown is set to "Gemini Hybrid" (index 0 in
    /// either language branch). Passed to
    /// <see cref="App.TranscribeBufferAsync"/> so the studio runs the online
    /// Gemini path first, with local Whisper as the fallback.
    /// </summary>
    private bool UseGeminiForStudio =>
        StudioEngineCombo.SelectedIndex == 0;

    private void StudioLang_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_unloaded || StudioLangCombo.SelectedIndex < 0) return;
        PopulateEngines();
        ApplyState(StudioState.Ready, "Ready — press Start Recording");
    }

    private void StudioEngine_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_unloaded) return;
        UpdateTelemetry();
    }

    private void StudioMic_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_unloaded || StudioMicCombo.SelectedIndex < 0) return;
        SettingsService.Instance.SelectedMicDeviceIndex = StudioMicCombo.SelectedIndex;
    }

    private async void StudioRecord_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is not App { AudioService: { } audio } app) return;

        if (_studioRecording)
        {
            // Stop -> transcribe WITHOUT injecting.
            _studioRecording = false;
            StudioRecordBtn.Content = "Start Recording";
            StudioRecordBtn.Background = (Brush)FindResource("AccentEmerald");
            StudioRecordStatus.Text = "Processing…";
            ApplyState(StudioState.Processing, "Transcribing…");

            float[] samples = await audio.StopRecordingAndGetAudioAsync();
            if (samples.Length == 0)
            {
                ApplyState(StudioState.Ready, "No audio captured — try again.");
                StudioRecordStatus.Text = "Ready";
                return;
            }

            VoxLanguage lang = StudioLangCombo.SelectedIndex == 0 ? VoxLanguage.BN : VoxLanguage.EN;
            TranscriptionResult result = await app.TranscribeBufferAsync(samples, lang, UseGeminiForStudio);

            StudioRecordStatus.Text = "Ready";
            StudioRecordBtn.Background = (Brush)FindResource("AccentEmerald");
            StudioRecordBtn.Content = "Start Recording";

            if (result.IsError)
            {
                ApplyState(StudioState.Error, result.Error!);
                return;
            }

            if (string.IsNullOrWhiteSpace(result.Text))
            {
                ApplyState(StudioState.Ready, "Nothing recognized — try again.");
                return;
            }

            ApplyState(StudioState.Completed, result.Text);
            StudioDuration.Text = $"{result.DurationSec:F1} s";

            _tests.Insert(0, new StudioTestEntry(
                result.Text,
                $"{result.Engine} • {result.DurationSec:F1}s • {WordCount(result.Text)} words"));
            StudioTests.ItemsSource = null;
            StudioTests.ItemsSource = _tests.ToList();
        }
        else
        {
            _studioRecording = true;
            StudioRecordBtn.Content = "Stop Recording";
            StudioRecordBtn.Background = (Brush)FindResource("AccentCrimson");
            StudioRecordStatus.Text = "Listening…";
            ApplyState(StudioState.Listening, "Listening…");
            audio.StartRecording();
        }
    }

    private static int WordCount(string text) =>
        string.IsNullOrWhiteSpace(text) ? 0 : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private void ApplyState(StudioState state, string detail)
    {
        StudioStateText.Text = state.ToString().ToUpperInvariant();
        switch (state)
        {
            case StudioState.Empty:
                StateDot.Fill = (Brush)FindResource("TextFaint");
                StudioTranscript.Text = "Awaiting input…";
                StudioTranscript.Foreground = (Brush)FindResource("TextMuted");
                StudioWordCount.Text = "0 words";
                StudioDuration.Text = "0.0 s";
                break;
            case StudioState.Ready:
                StateDot.Fill = (Brush)FindResource("AccentEmerald");
                if (string.IsNullOrEmpty(StudioTranscript.Text) || StudioTranscript.Text == "Awaiting input…")
                {
                    StudioTranscript.Text = detail;
                    StudioTranscript.Foreground = (Brush)FindResource("TextMuted");
                }
                break;
            case StudioState.Listening:
                StateDot.Fill = (Brush)FindResource("AccentEmerald");
                StudioTranscript.Text = "Listening… speak now";
                StudioTranscript.Foreground = (Brush)FindResource("AccentEmerald");
                StudioWordCount.Text = "0 words";
                StudioDuration.Text = "0.0 s";
                break;
            case StudioState.Processing:
                StateDot.Fill = (Brush)FindResource("AccentAmber");
                StudioTranscript.Text = "Transcribing…";
                StudioTranscript.Foreground = (Brush)FindResource("AccentAmber");
                break;
            case StudioState.Completed:
                StateDot.Fill = (Brush)FindResource("AccentEmerald");
                StudioTranscript.Text = detail;
                StudioTranscript.Foreground = (Brush)FindResource("TextPrimary");
                StudioWordCount.Text = $"{WordCount(detail)} words";
                break;
            case StudioState.Error:
                StateDot.Fill = (Brush)FindResource("AccentCrimson");
                StudioTranscript.Text = detail;
                StudioTranscript.Foreground = (Brush)FindResource("AccentCrimson");
                StudioWordCount.Text = "—";
                StudioDuration.Text = "—";
                break;
        }
    }

    private void StudioCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(StudioTranscript.Text))
        {
            Clipboard.SetText(StudioTranscript.Text);
        }
    }

    private void StudioClear_Click(object sender, RoutedEventArgs e)
    {
        ApplyState(StudioState.Empty, "Awaiting input…");
        StudioRecordStatus.Text = "Ready";
    }

    private void ReloadTest_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: StudioTestEntry entry })
        {
            ApplyState(StudioState.Completed, entry.Text);
        }
    }

    private void StudioTestCopy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: StudioTestEntry entry } btn)
        {
            Clipboard.SetText(entry.Text);
            btn.Content = "Copied!";
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            timer.Tick += (_, _) => { btn.Content = "Copy"; timer.Stop(); };
            timer.Start();
        }
    }
}