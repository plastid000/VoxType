using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VoxType.Services;
using VoxType.UI.Pages;

namespace VoxType.UI;

/// <summary>
/// Modern dark-mode dashboard shell with an 8-page sidebar (Home, Voice Studio,
/// Language & AI, Microphone, Model Center, History, Settings, About). Each
/// page is a separate <see cref="UserControl"/> hosted in a
/// <see cref="ContentControl"/> so the codebase stays modular; full page
/// implementations ship across Phases 2–4.
/// </summary>
public partial class MainWindow : Window
{
    // Lazily-created, cached page instances — switching pages is cheap and the
    // per-page state (e.g. selected mic) is preserved.
    private readonly Dictionary<string, UserControl> _pages = new();

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object? sender, RoutedEventArgs e)
    {
        UpdateHeaderStatus();
        NavigateTo("Home");
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        var app = Application.Current as App;
        if (SettingsService.Instance.KeepRunningInTrayOnClose && app?.IsExiting != true)
        {
            // Default desktop behaviour: hide to the tray instead of closing.
            // PTT, the tray icon and the pill keep working while hidden.
            e.Cancel = true;
            Hide();
        }
        else
        {
            // Explicit quit (toggle disabled or tray "Exit").
            app?.BeginExit();
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        // Guard: InitializeComponent() fires Checked for the initially checked
        // item BEFORE the window is Loaded, so navigation must be a no-op until
        // the visual tree exists (prevents a NullReferenceException on PageHost).
        if (!IsLoaded) return;
        if (sender is not RadioButton { Tag: string tag }) return;
        NavigateTo(tag);
    }

    public void NavigateTo(string tag)
    {
        PageHost.Content = GetPage(tag);
        PageTitle.Text = PageTitleFor(tag);
        UpdateHeaderStatus();
    }

    private UserControl GetPage(string tag)
    {
        if (_pages.TryGetValue(tag, out UserControl? page)) return page;

        page = tag switch
        {
            "VoiceStudio" => new VoiceStudioPage(),
            "LanguageAI" => new LanguageAiPage(),
            "Microphone" => new MicrophonePage(),
            "ModelCenter" => new ModelCenterPage(),
            "History" => new HistoryPage(),
            "Settings" => new SettingsPage(),
            "About" => new AboutPage(),
            _ => new HomePage()
        };
        _pages[tag] = page;
        return page;
    }

    private static string PageTitleFor(string tag) => tag switch
    {
        "VoiceStudio" => "Voice Studio",
        "LanguageAI" => "Language & AI",
        "Microphone" => "Microphone",
        "ModelCenter" => "Model Center",
        "History" => "History",
        "Settings" => "Settings",
        "About" => "About",
        _ => "Home"
    };

    private void UpdateHeaderStatus()
    {
        var app = Application.Current as App;
        bool ready = app?.WhisperReady == true;
        EngineStatusText.Text = ready ? "Ready" : "Starting…";
        EngineStatusDot.Fill = (Brush)(ready
            ? FindResource("AccentEmerald")
            : FindResource("AccentAmber"));
    }
}