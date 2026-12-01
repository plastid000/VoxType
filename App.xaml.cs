using System;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using VoxType.Models;
using VoxType.Services;
using VoxType.UI;

namespace VoxType;

/// <summary>
/// Interaction logic for App.xaml.
/// Wires the tray icon, hotkeys, floating pill, audio capture, Whisper
/// inference and text injection together.
/// </summary>
public partial class App : System.Windows.Application
{
    private NotifyIcon? _notifyIcon;
    private ContextMenuStrip? _contextMenu;
    private HotkeyService? _hotkeyService;
    private FloatingPillWindow? _floatingPill;
    private AudioService? _audioService;
    private WhisperService? _whisperService;
    private GeminiTranscriptionService? _geminiService;
    private TextInjectionService? _textInjectionService;
    private ModelManagerService? _modelManagerService;
    private MainWindow? _dashboardWindow;
    private HistoryService _historyService = new();

    private VoxLanguage _activeLanguage = VoxLanguage.EN;
    public VoxLanguage ActiveLanguage => _activeLanguage;
    public bool WhisperReady => _serviceReady;

    /// <summary>Shared audio capture service (live levels, Start/Stop).</summary>
    public AudioService? AudioService => _audioService;

    /// <summary>SQLite history service.</summary>
    public HistoryService HistoryService => _historyService;

    /// <summary>Local Whisper engine (null until async init completes).</summary>
    public WhisperService? WhisperService => _whisperService;

    /// <summary>Gemini hybrid transcription service.</summary>
    public GeminiTranscriptionService? GeminiService => _geminiService;

    /// <summary>Model download / SHA-256 manager (English + Bengali).</summary>
    public ModelManagerService? ModelManagerService => _modelManagerService;

    /// <summary>True while a capture session is actively recording.</summary>
    public bool IsRecording => _audioService?.IsRecording == true;

    // The pill is session-scoped: hidden while Idle, shown when a PTT/manual
    // session starts, and hidden again when StopSessionAsync finishes.
    private bool _isPillVisible = false;
    private volatile bool _serviceReady = false;

    // Set by explicit exit paths (tray "Exit", closing the dashboard with
    // "keep running in tray" disabled) so window Closing handlers do not
    // cancel the close on the way out.
    private volatile bool _isExiting = false;
    public bool IsExiting => _isExiting;

    // True from the moment a PTT/manual stop begins until its finally block
    // has posted the final "Idle". Used to swallow stale "Idle" events from
    // the audio layer (a late RecordingStopped handler racing the 250 ms
    // NAudio flush timeout) while Whisper is still transcribing/pasting.
    private volatile bool _isSessionProcessing = false;

    // One-shot guard: the GitHub update check runs once per process, on the
    // first dashboard load - re-showing the window from the tray must not
    // re-query the releases API.
    private bool _updateCheckStarted;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Dashboard-first app: the 7-page dashboard is shown immediately; the
        // floating pill stays hidden while Idle (it is session-scoped).
        InitializeTrayIcon();
        SettingsService.Instance.Initialize(); // Load settings from JSON
        _historyService.Initialize(); // Initialize SQLite history database
        InitializeServices();
        InitializeFloatingPill();

        // Show the dashboard right away so the user sees it immediately.
        ShowDashboardWindow();

        // First-run onboarding: show the 5-step Setup Wizard over the
        // dashboard and mark onboarding complete once it finishes or is
        // skipped.
        if (!SettingsService.Instance.FirstRunCompleted)
        {
            var wizard = new SetupWizardWindow
            {
                Owner = _dashboardWindow
            };
            wizard.ShowDialog();
            SettingsService.Instance.FirstRunCompleted = true;
        }

        // Start the whisper consumer and preload the default (EN) model
        // asynchronously so startup stays snappy.
        _ = InitializeModelAsync();
    }

    private async Task InitializeModelAsync()
    {
        _whisperService = new WhisperService();
        try
        {
            await _whisperService.InitializeAsync();
            _serviceReady = true;

            // Preload the default model so first dictation is instant and a
            // missing ggml-en.bin is reported up front.
            if (!await _whisperService.PrepareModelAsync(_activeLanguage))
            {
                ShowModelError(_activeLanguage,
                    _whisperService.GetModelError(_activeLanguage)
                        ?? new InvalidOperationException("unknown error"));
            }
        }
        catch (Exception ex)
        {
            _serviceReady = false;
            System.Diagnostics.Debug.WriteLine($"[VoxType] Whisper service failed to start: {ex.Message}");
            ShowModelError(_activeLanguage, ex);
        }
    }

    private void InitializeTrayIcon()
    {
        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Visible = true,
            Text = "VoxType"
        };

        _contextMenu = new ContextMenuStrip();
        _contextMenu.Items.Add("Open Dashboard", null, OnOpenDashboard);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add("Show Pill", null, OnShowPill);
        _contextMenu.Items.Add("Hide Pill", null, OnHidePill);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add("Exit", null, OnExit);

        _notifyIcon.ContextMenuStrip = _contextMenu;
        _notifyIcon.MouseClick += OnTrayIconClicked;
    }

    private void InitializeServices()
    {
        _audioService = new AudioService();
        _audioService.StatusChanged += OnAudioStatusChanged;
        _audioService.ErrorOccurred += OnAudioError;

        _textInjectionService = new TextInjectionService();

        // Online BN transcription (hybrid mode). IsConfigured is false when no
        // key is found; TranscribeAsync also returns null offline/on error, so
        // the local Whisper path is always the safety net.
        _geminiService = new GeminiTranscriptionService();
        _modelManagerService = new ModelManagerService();
    }

    private void InitializeFloatingPill()
    {
        _floatingPill = new FloatingPillWindow();
        _floatingPill.StartStopButtonClick += OnPillStartStopClicked;
        _floatingPill.LanguageToggleClicked += OnPillLanguageToggleClicked;
        _floatingPill.PillHidden += OnPillHidden;

        // Global low-level keyboard hook (Win + Right Alt / Right Ctrl).
        // Installed on the WPF UI thread so the hook is serviced by the dispatcher.
        _hotkeyService = new HotkeyService(_floatingPill.Dispatcher);
        _hotkeyService.PttStarted += OnPttStarted;
        _hotkeyService.PttStopped += OnPttStopped;

        try
        {
            _hotkeyService.Register();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Failed to install keyboard hook: {ex.Message}");
        }

        // Handle window closing - hide instead of close.
        _floatingPill.Closing += (s, e) =>
        {
            e.Cancel = true;
            _floatingPill.Hide();
            _isPillVisible = false;
        };

        // Intentionally NOT shown at startup: the pill appears when a session
        // starts (PTT / manual Start) and is hidden when the session ends.
    }

    /// <summary>
    /// PTT started (Win+Right Alt held = BN, Win+Right Ctrl held = EN).
    /// Shows the pill, syncs the badge, opens the mic IMMEDIATELY (never wait
    /// on the model load, so the user's first words are never clipped), and
    /// kicks the model load off in the background in parallel.
    /// </summary>
    private void OnPttStarted(VoxLanguage lang)
    {
        StartSession(lang);
    }

    /// <summary>
    /// PTT stopped (the held key was released): transcribe the ENTIRE
    /// recorded buffer as a single utterance and paste it.
    /// </summary>
    private async void OnPttStopped(VoxLanguage lang)
    {
        await StopSessionAsync(lang);
    }

    /// <summary>
    /// Shared start path for PTT and the pill's manual Start/Stop button.
    /// </summary>
    private void StartSession(VoxLanguage lang)
    {
        // Switch active language and sync the pill badge.
        _activeLanguage = lang;
        _floatingPill?.SetLanguage(LanguageToString(lang));

        if (!_isPillVisible)
        {
            _floatingPill?.Show();
            _isPillVisible = true;
        }

        _floatingPill?.SetListening(true);
        SetPillStatus("Listening");

        // Open the mic right away - do NOT wait for the model so the first
        // words are never clipped.
        _audioService?.StartRecording();

        // In parallel: load the requested model in the background when the
        // active model differs. StopSessionAsync awaits it before use.
        // Hybrid mode (both languages): when a Gemini key IS configured and
        // the language's hybrid switch is ON, skip the local model preload -
        // the online path handles transcription and the ggml model stays out
        // of RAM. The local model is loaded on demand only if Gemini fails
        // (offline / no key / API error).
        bool hybridEnabled = lang == VoxLanguage.BN
            ? SettingsService.Instance.UseGeminiForBangla
            : SettingsService.Instance.UseGeminiForEnglish;
        bool useLocalModel = !hybridEnabled || _geminiService?.IsConfigured != true;
        if (useLocalModel && _whisperService is { } ws && _serviceReady && ws.LoadedLanguage != lang)
        {
            _ = ws.PrepareModelAsync(lang);
        }
    }

    /// <summary>
    /// Shared stop path for PTT and the pill's manual Start/Stop button:
    /// stop the mic, transcribe the full buffer in one call, inject the text.
    /// The pill shows "Processing" from the very first line until the paste
    /// actually finishes - the ONLY place it returns to Idle is the finally
    /// block below.
    /// </summary>
    private async Task StopSessionAsync(VoxLanguage lang)
    {
        // Set Processing IMMEDIATELY - before stopping the mic, waiting for
        // the model, transcribing, or pasting - so nothing can flash the pill
        // back to Idle while Whisper is still working. The flag marks this
        // window so stale audio-layer "Idle" events (a spontaneous-stop race
        // in RecordingStopped) are ignored until the session truly ends.
        _isSessionProcessing = true;
        SetPillStatus("Processing...");

        try
        {
            // Stop the mic and wait for NAudio to flush the final buffer.
            float[] audio;
            if (_audioService is { } audioSvc)
            {
                audio = await audioSvc.StopRecordingAndGetAudioAsync();
            }
            else
            {
                audio = Array.Empty<float>();
            }

            _floatingPill?.SetListening(false);

            // Empty / too short (accidental tap) -> Idle (via finally).
            if (audio.Length == 0) return;

            WhisperService? ws = _whisperService;
            string? text = null;
            bool usedGemini = false;

            // Hybrid mode: try the online Gemini API FIRST (both languages).
            // The routed key is used (Key 1 → EN, Key 2 → BN; a single key
            // serves both). TranscribeAsync returns null only when no key is
            // configured, the machine is offline, or the request fails/times
            // out - that null is the fallback signal (logged to
            // %AppData%\VoxType\gemini_debug.log).
            bool hybridEnabled = lang == VoxLanguage.BN
                ? SettingsService.Instance.UseGeminiForBangla
                : SettingsService.Instance.UseGeminiForEnglish;
            string? routedKey = SettingsService.Instance.GetRoutedApiKey(lang);
            bool geminiRequested = hybridEnabled && !string.IsNullOrWhiteSpace(routedKey);

            if (geminiRequested && _geminiService is { } gemini)
            {
                text = await gemini.TranscribeAsync(audio, lang);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    usedGemini = true;
                    System.Diagnostics.Debug.WriteLine($"[VoxType] {lang} transcribed online via Gemini.");
                }
                else
                {
                    text = null; // Gemini failed -> fallback decision below
                }
            }

            // Local Whisper path: always for EN, automatic fallback for BN.
            if (text == null)
            {
                // Gemini was the requested engine but the API call failed:
                // fall back to Whisper only when AutoOfflineFallback is on,
                // otherwise surface the failure instead of transcribing
                // locally without the user asking for it.
                if (geminiRequested && !usedGemini && !SettingsService.Instance.AutoOfflineFallback)
                {
                    ShowGeminiError(lang);
                    return;
                }

                // Service not ready -> Idle (via finally).
                if (ws is null || !_serviceReady) return;

                // Wait for any in-flight PrepareModelAsync from StartSession to
                // finish. PrepareModelAsync is a no-op when the model is already
                // loaded and serializes on an internal lock, so awaiting it here
                // both waits for the background load and guarantees the right
                // model before transcription.
                bool ok = await ws.PrepareModelAsync(lang);
                if (!ok)
                {
                    // Error is surfaced via balloon; pill goes Idle via finally.
                    ShowModelError(lang, ws.GetModelError(lang)
                        ?? new InvalidOperationException("unknown error"));
                    return;
                }

                // Transcribe the ENTIRE buffer as a single utterance.
                text = await ws.TranscribeAsync(audio, lang);
            }

            // Ensure Alt/Ctrl is physically released and focus/clipboard are
            // settled before we paste.
            await Task.Delay(50);

            if (!string.IsNullOrWhiteSpace(text))
            {
                // The pill stays "Processing" until this paste completes.
                if (await _textInjectionService!.InjectTextAsync(text!))
                {
                    System.Diagnostics.Debug.WriteLine($"[VoxType] Injected: \"{text}\"");
                    // Save to history
                    try
                    {
                        string engine = usedGemini ? "Gemini" : "Whisper";
                        _historyService.Initialize();
                        // Honor the "Save transcription history locally" privacy toggle.
        if (SettingsService.Instance.SaveHistoryLocally)
        {
            _historyService.AddEntry(text!, lang == VoxLanguage.BN ? "BN" : "EN", engine);
        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[VoxType] Failed to save history: {ex.Message}");
                    }
                }
            }
            else if (ws is not null && ws.GetModelError(lang) is { } error)
            {
                ShowModelError(lang, error);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Session transcription failed: {ex.Message}");
        }
        finally
        {
            // The ONLY Idle transition: reached after the paste completes,
            // after a model error was surfaced, or when there was no audio.
            // Release the flag only AFTER posting Idle so a very late stale
            // "Idle" from the audio layer is still swallowed.
            SetPillStatus("Idle");
            _isSessionProcessing = false;

            // Session fully done (injected, cancelled, or empty) -> hide the
            // pill again. Marshaled to the pill's dispatcher the same way
            // SetPillStatus updates it (a shutting-down dispatcher just drops
            // the queued work).
            _isPillVisible = false;
            if (_floatingPill is { } pill)
            {
                try
                {
                    _ = pill.Dispatcher.InvokeAsync(pill.Hide);
                }
                catch
                {
                    // Dispatcher may be shutting down; ignore.
                }
            }
        }
    }

    private void OnPillStartStopClicked()
    {
        if (_audioService?.IsRecording == true)
        {
            _ = StopSessionAsync(_activeLanguage);
        }
        else
        {
            StartSession(_activeLanguage);
        }
    }

    // Clicking the badge cycles EN <-> BN and sets the language used by the
    // next PTT / manual session (no recording starts on its own anymore).
    private void OnPillLanguageToggleClicked()
    {
        _activeLanguage = WhisperService.MapLanguage(_floatingPill?.CurrentLanguage);
        _floatingPill?.SetLanguage(LanguageToString(_activeLanguage));
    }

    private void OnPillHidden()
    {
        _isPillVisible = false;
        // Stop microphone capture if it is still running and process it.
        if (_audioService?.IsRecording == true)
        {
            _ = StopSessionAsync(_activeLanguage);
        }
    }

    private void OnAudioStatusChanged(string status)
    {
        // While a stop session is in flight, a late RecordingStopped handler
        // (NAudio flush took longer than the 250 ms wait) can still surface
        // "Idle". The session owns the pill status until its finally block, so
        // swallow that stale Idle. "Listening" never arrives mid-session.
        if (_isSessionProcessing && status == "Idle") return;
        SetPillStatus(status);
    }

    private void OnAudioError(string error)
    {
        System.Diagnostics.Debug.WriteLine($"[VoxType] Audio error: {error}");
    }

    private void SetPillStatus(string status)
    {
        if (_floatingPill is { } pill)
        {
            try
            {
                // All pill status updates are marshaled to the pill's dispatcher
                // via InvokeAsync (non-blocking, safe from any thread, and a
                // shutting-down dispatcher simply drops the queued work).
                pill.Dispatcher.InvokeAsync(() => pill.SetStatus(status));
            }
            catch (Exception)
            {
                // Dispatcher may be shutting down; ignore.
            }
        }
    }

    /// <summary>
    /// Shows an error on the pill + a tray balloon. The "model missing"
    /// wording is only used for FileNotFoundException; any other failure
    /// shows the real error (title "VoxType - Error" + actual message).
    /// </summary>
    /// <summary>
    /// Surfaced when the Gemini API (the requested engine) fails and the user
    /// has disabled the automatic offline fallback. Logs to the debug log and
    /// shows a tray balloon; the pill returns to Idle via the caller's finally.
    /// </summary>
    private void ShowGeminiError(VoxLanguage lang)
    {
        string label = LanguageToString(lang);
        string message = "Gemini API request failed. Automatic offline fallback is disabled - " +
                         "check %AppData%\\VoxType\\gemini_debug.log for the exact error.";
        System.Diagnostics.Debug.WriteLine($"[VoxType] {message}");
        try
        {
            _notifyIcon?.ShowBalloonTip(6000, $"VoxType - Gemini {label} error", message, ToolTipIcon.Error);
        }
        catch
        {
            // Ignore balloon failures.
        }
        SetPillStatus("Error");
    }

    private void ShowModelError(VoxLanguage lang, Exception error)
    {
        string label = LanguageToString(lang);
        bool missing = error is FileNotFoundException;
        string title = missing ? $"VoxType - {label} model missing" : "VoxType - Error";
        System.Diagnostics.Debug.WriteLine($"[VoxType] Model error ({label}): {error}");

        try
        {
            _notifyIcon?.ShowBalloonTip(4000, title, error.Message, ToolTipIcon.Error);
        }
        catch
        {
            // Ignore balloon failures.
        }

        SetPillStatus(missing ? $"{label} model missing" : "Error");
    }

    private static string LanguageToString(VoxLanguage lang) => lang == VoxLanguage.BN ? "BN" : "EN";

    public void TogglePill()
    {
        if (_floatingPill is null) return;
        if (_isPillVisible)
        {
            _floatingPill.Hide();
            _isPillVisible = false;
        }
        else
        {
            _floatingPill.Show();
            _isPillVisible = true;
        }
    }

    /// <summary>
    /// Starts or stops a live dictation session from the dashboard (Home hero
    /// card / shortcut tests). Mirrors the pill Start-Stop path: records while
    /// running, then transcribes, injects and saves history on stop.
    /// </summary>
    public void ToggleDashboardDictation(string language)
    {
        VoxLanguage lang = string.Equals(language?.Trim(), "BN", StringComparison.OrdinalIgnoreCase)
            ? VoxLanguage.BN
            : VoxLanguage.EN;

        if (_audioService?.IsRecording == true)
        {
            _ = StopSessionAsync(lang);
        }
        else
        {
            StartSession(lang);
        }
    }

    /// <summary>
    /// Transcribes a captured buffer WITHOUT injecting text (Voice Studio).
    /// Returns the text, the engine that produced it, the audio duration and
    /// any error. The caller's engine choice is passed in: when
    /// <paramref name="useGemini"/> is true the online Gemini path is tried
    /// first and the local Whisper model is the automatic fallback; when it is
    /// false the buffer goes straight to local Whisper.
    /// </summary>
    public async Task<TranscriptionResult> TranscribeBufferAsync(
        float[] audio, VoxLanguage language, bool useGemini)
    {
        double durationSec = audio.Length / 16000.0;

        if (audio.Length == 0)
        {
            return new TranscriptionResult(string.Empty, "None", 0, "No audio captured.");
        }

        string? text = null;
        string engine = "Whisper";

        try
        {
            // Hybrid mode (both languages): try the online Gemini API FIRST
            // (null = fallback signal). The caller's engine choice (the Voice
            // Studio Engine dropdown) now decides for BOTH languages, so
            // English can run Gemini-first or be forced onto local Whisper.
            // BN keeps the app-wide Bangla hybrid switch as an extra gate.
            // The routed key is used: Key 1 → EN, Key 2 → BN, and a single key
            // serves both languages.
            bool hybridEnabled = language == VoxLanguage.BN
                ? (useGemini && SettingsService.Instance.UseGeminiForBangla)
                : useGemini;
            string? routedKey = SettingsService.Instance.GetRoutedApiKey(language);
            bool geminiRequested = hybridEnabled && !string.IsNullOrWhiteSpace(routedKey);

            if (geminiRequested && _geminiService is { } gemini)
            {
                text = await gemini.TranscribeAsync(audio, language);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    engine = "Gemini";
                }
                else
                {
                    text = null; // Gemini failed -> fallback decision below
                }
            }

            // Local Whisper path: always for EN, automatic fallback for BN.
            if (text == null)
            {
                // Gemini was the requested engine but the API call failed:
                // only fall back to Whisper when AutoOfflineFallback is on.
                if (geminiRequested && engine != "Gemini" && !SettingsService.Instance.AutoOfflineFallback)
                {
                    return new TranscriptionResult(string.Empty, "Gemini", durationSec,
                        "Gemini API request failed and automatic offline fallback is disabled. " +
                        "See %AppData%\\VoxType\\gemini_debug.log for details.");
                }

                WhisperService? ws = _whisperService;
                if (ws is null || !_serviceReady)
                {
                    return new TranscriptionResult(string.Empty, engine, durationSec,
                        "Local model engine is still starting.");
                }

                bool ok = await ws.PrepareModelAsync(language);
                if (!ok)
                {
                    Exception? error = ws.GetModelError(language)
                        ?? new InvalidOperationException("Unknown model error.");
                    return new TranscriptionResult(string.Empty, engine, durationSec, error.Message);
                }

                text = await ws.TranscribeAsync(audio, language);
            }

            return new TranscriptionResult(text ?? string.Empty, engine, durationSec, null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Studio transcription failed: {ex.Message}");
            return new TranscriptionResult(string.Empty, engine, durationSec, ex.Message);
        }
    }

    private void OnShowPill(object? sender, EventArgs e)
    {
        _floatingPill?.Show();
        _isPillVisible = true;
    }

    private void OnHidePill(object? sender, EventArgs e)
    {
        _floatingPill?.Hide();
        _isPillVisible = false;
    }

    private void OnTrayIconClicked(object? sender, System.Windows.Forms.MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            // Double-click to open dashboard
            if (e.Clicks == 2)
            {
                OnOpenDashboard(sender, e);
                return;
            }

            // Single-click: toggle pill
            if (_isPillVisible)
            {
                _floatingPill?.Hide();
                _isPillVisible = false;
            }
            else
            {
                _floatingPill?.Show();
                _isPillVisible = true;
            }
        }
    }

    private void OnOpenDashboard(object? sender, EventArgs e)
    {
        ShowDashboardWindow();
    }

    private void ShowDashboardWindow()
    {
        if (_dashboardWindow is null)
        {
            _dashboardWindow = new MainWindow();
            _dashboardWindow.Closed += (s, args) => _dashboardWindow = null;

            // Startup auto-check: once the dashboard is visible, look for a
            // newer GitHub release in the background. Fully async and silent on
            // failure - it never blocks startup and only speaks up (via the
            // themed dialog) when an update actually exists.
            _dashboardWindow.Loaded += OnDashboardLoadedForUpdateCheck;
        }
        _dashboardWindow.Show();
        _dashboardWindow.Activate();
    }

    private async void OnDashboardLoadedForUpdateCheck(object sender, RoutedEventArgs e)
    {
        if (_updateCheckStarted) return;
        _updateCheckStarted = true;
        if (sender is Window w) w.Loaded -= OnDashboardLoadedForUpdateCheck;

        await UpdatePrompt.RunForStartup(sender as Window);
    }

    private void OnExit(object? sender, EventArgs e)
    {
        // Mark the exit FIRST so the dashboard's Closing handler (which hides
        // to the tray by default) does not cancel the shutdown.
        BeginExit();
    }

    /// <summary>
    /// Marks the app as exiting and shuts it down, tearing down hidden
    /// windows, services and the tray icon. Called by the tray "Exit" menu
    /// item and by the dashboard when "keep running in tray" is disabled.
    /// </summary>
    public void BeginExit()
    {
        _isExiting = true;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Dispose all resources: stop audio first so no chunks are queued
        // while the model is being torn down.
        _hotkeyService?.Dispose();
        _audioService?.Dispose();
        _whisperService?.Dispose();
        _geminiService?.Dispose();
        _modelManagerService?.Dispose();
        _historyService.Dispose();

        _notifyIcon?.Dispose();
        _contextMenu?.Dispose();

        base.OnExit(e);
    }
}