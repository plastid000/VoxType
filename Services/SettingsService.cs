using System;
using System.IO;
using System.Text.Json;
using VoxType.Models;

namespace VoxType.Services;

/// <summary>
/// Singleton service for managing app settings in JSON format.
/// </summary>
public class SettingsService
{
    private static readonly Lazy<SettingsService> _instance = new(() => new SettingsService());
    
    public AppSettings Settings { get; private set; }
    
    private SettingsService()
    {
        Settings = AppSettings.Load();
    }

    public static SettingsService Instance => _instance.Value;

    public string GeminiApiKey 
    { 
        get => Settings.GetDecryptedApiKey() ?? string.Empty; 
        set 
        { 
            Settings.SetApiKey(value); 
            Settings.Save(); 
        } 
    }

    public bool UseGeminiForBangla 
    { 
        get => Settings.UseGeminiForBangla; 
        set 
        { 
            Settings.UseGeminiForBangla = value; 
            Settings.Save(); 
        } 
    }

    public int SelectedMicDeviceIndex 
    { 
        get => Settings.SelectedMicDeviceIndex; 
        set 
        { 
            Settings.SelectedMicDeviceIndex = value; 
            Settings.Save(); 
        } 
    }

    public bool StartWithWindows 
    { 
        get => Settings.StartWithWindows; 
        set 
        { 
            Settings.StartWithWindows = value; 
            Settings.Save(); 
        } 
    }

    public bool KeepRunningInTrayOnClose 
    { 
        get => Settings.KeepRunningInTrayOnClose; 
        set 
        { 
            Settings.KeepRunningInTrayOnClose = value; 
            Settings.Save(); 
        } 
    }

    public string EnglishPrompt 
    { 
        get => Settings.EnglishPrompt; 
        set 
        { 
            Settings.EnglishPrompt = value ?? string.Empty; 
            Settings.Save(); 
        } 
    }

    public string BengaliPrompt 
    { 
        get => Settings.BengaliPrompt; 
        set 
        { 
            Settings.BengaliPrompt = value ?? string.Empty; 
            Settings.Save(); 
        } 
    }

    /// <summary>Effective (decrypted) primary Gemini key, or null when not configured.</summary>
    public string? EffectiveGeminiApiKey => Settings.GetDecryptedApiKey();

    public bool UseGeminiForEnglish
    {
        get => Settings.UseGeminiForEnglish;
        set
        {
            Settings.UseGeminiForEnglish = value;
            Settings.Save();
        }
    }

    public string GeminiApiKey2
    {
        get => Settings.GetDecryptedApiKey2() ?? string.Empty;
        set
        {
            Settings.SetApiKey2(value);
            Settings.Save();
        }
    }

    public bool IsApiKey2Protected => Settings.IsApiKey2Protected();

    public string? EffectiveGeminiApiKey2 => Settings.GetDecryptedApiKey2();

    /// <summary>
    /// Routes a Gemini key to a language (dual-key support):
    /// Key 1 → English, Key 2 → Bangla. When only one key exists it is used
    /// for both languages, so a single-key setup keeps working unchanged.
    /// The returned key is trimmed and non-empty (null when nothing usable).
    /// </summary>
    public string? GetRoutedApiKey(VoxLanguage language)
    {
        string? key1 = Settings.GetDecryptedApiKey();
        string? key2 = Settings.GetDecryptedApiKey2();

        string? routed = language == VoxLanguage.BN
            ? (string.IsNullOrWhiteSpace(key2) ? key1 : key2)
            : (string.IsNullOrWhiteSpace(key1) ? key2 : key1);

        return string.IsNullOrWhiteSpace(routed) ? null : routed!.Trim();
    }

    /// <summary>
    /// Human-readable description of which key slot serves a language
    /// ("Key 1", "Key 2" or "none") — diagnostics only, never logged in full.
    /// </summary>
    public string GetRoutedApiKeySource(VoxLanguage language)
    {
        bool has1 = !string.IsNullOrWhiteSpace(Settings.GetDecryptedApiKey());
        bool has2 = !string.IsNullOrWhiteSpace(Settings.GetDecryptedApiKey2());

        if (language == VoxLanguage.BN) return has2 ? "Key 2" : has1 ? "Key 1" : "none";
        return has1 ? "Key 1" : has2 ? "Key 2" : "none";
    }

    /// <summary>True when at least one Gemini key (primary or secondary) is configured.</summary>
    public bool HasAnyGeminiKey =>
        !string.IsNullOrWhiteSpace(Settings.GetDecryptedApiKey())
        || !string.IsNullOrWhiteSpace(Settings.GetDecryptedApiKey2());

    /// <summary>True when the persisted key is DPAPI-encrypted (not plaintext).</summary>
    public bool IsApiKeyProtected => Settings.IsApiKeyProtected();

    public bool AutoOfflineFallback
    {
        get => Settings.AutoOfflineFallback;
        set { Settings.AutoOfflineFallback = value; Settings.Save(); }
    }

    public string RefinementPreset
    {
        get => Settings.RefinementPreset;
        set { Settings.RefinementPreset = value ?? "Balanced Bilingual"; Settings.Save(); }
    }

    public bool LaunchMinimized
    {
        get => Settings.LaunchMinimized;
        set { Settings.LaunchMinimized = value; Settings.Save(); }
    }

    public bool StartInTray
    {
        get => Settings.StartInTray;
        set { Settings.StartInTray = value; Settings.Save(); }
    }

    public bool MinimizeToTray
    {
        get => Settings.MinimizeToTray;
        set { Settings.MinimizeToTray = value; Settings.Save(); }
    }

    public bool ShowStartupNotification
    {
        get => Settings.ShowStartupNotification;
        set { Settings.ShowStartupNotification = value; Settings.Save(); }
    }

    public string AccentTone
    {
        get => Settings.AccentTone;
        set { Settings.AccentTone = value ?? "Emerald"; Settings.Save(); }
    }

    public bool ReduceAnimations
    {
        get => Settings.ReduceAnimations;
        set { Settings.ReduceAnimations = value; Settings.Save(); }
    }

    public bool SaveHistoryLocally
    {
        get => Settings.SaveHistoryLocally;
        set { Settings.SaveHistoryLocally = value; Settings.Save(); }
    }

    public bool FirstRunCompleted
    {
        get => Settings.FirstRunCompleted;
        set { Settings.FirstRunCompleted = value; Settings.Save(); }
    }

    public void Initialize()
    {
        if (Settings is null)
        {
            Settings = AppSettings.Load();
        }
    }

    public void Reload()
    {
        Settings = AppSettings.Load();
    }

    public void Save()
    {
        Settings.Save();
    }
}