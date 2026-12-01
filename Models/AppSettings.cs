using System;
using System.IO;
using System.Text.Json;
using VoxType.Services;

namespace VoxType.Models;

/// <summary>
/// Application settings stored in %AppData%\VoxType\settings.json
/// </summary>
public class AppSettings
{
    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiApiKey2 { get; set; } = string.Empty;
    public bool UseGeminiForBangla { get; set; } = true;
    public bool UseGeminiForEnglish { get; set; } = true;
    public int SelectedMicDeviceIndex { get; set; } = 0;
    public bool StartWithWindows { get; set; } = false;
    public bool KeepRunningInTrayOnClose { get; set; } = true;

    // --- AI / bilingual ---
    public bool AutoOfflineFallback { get; set; } = true;
    public string RefinementPreset { get; set; } = "Balanced Bilingual";

    // --- Behaviour ---
    public bool LaunchMinimized { get; set; } = false;
    public bool StartInTray { get; set; } = false;
    public bool MinimizeToTray { get; set; } = false;
    public bool ShowStartupNotification { get; set; } = true;

    // --- Appearance ---
    public string AccentTone { get; set; } = "Emerald";
    public bool ReduceAnimations { get; set; } = false;

    // --- History / onboarding ---
    public bool SaveHistoryLocally { get; set; } = true;
    public bool FirstRunCompleted { get; set; } = false;
    public string EnglishPrompt { get; set; } = "Hello, I am Rahat from MR Tech BD, Rangpur. I use Google Gemini, VoxType, Cline, VS Code, GitHub, C#, WPF, Python, and Whisper.";
    public string BengaliPrompt { get; set; } = "আসসাজামু আজাইকুম, আমি রাহাত, র্ংপুর থেকে দেখাছি। এমআর টেক বিডি, ভক্সটাইপ, জেমিনি এবং কোডিং নিয়ে কোথা বজিচই।";

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "VoxType",
        "settings.json"
    );

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();

                // One-time migration: any legacy plaintext API key is encrypted
                // with DPAPI (CurrentUser) and no longer persisted in the clear.
                if (settings.TryMigrateLegacyApiKey() || settings.TryMigrateLegacyApiKey2())
                {
                    settings.Save();
                }
                return settings;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Failed to load settings: {ex.Message}");
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            string directory = Path.GetDirectoryName(SettingsPath) ?? "";
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Failed to save settings: {ex.Message}");
        }
    }

    /// <summary>True when the persisted API key is DPAPI-wrapped ("DPAPI:...").</summary>
    public bool IsApiKeyProtected() => DpapiHelper.LooksEncrypted(GeminiApiKey);

    /// <summary>Returns the trimmed decrypted / effective API key (null when unset).</summary>
    public string? GetDecryptedApiKey()
    {
        if (string.IsNullOrWhiteSpace(GeminiApiKey)) return null;
        if (DpapiHelper.LooksEncrypted(GeminiApiKey))
        {
            string? decrypted = DpapiHelper.Decrypt(GeminiApiKey["DPAPI:".Length..]);
            return string.IsNullOrWhiteSpace(decrypted) ? null : decrypted.Trim();
        }
        return GeminiApiKey.Trim(); // legacy plaintext fallback
    }

    /// <summary>Encrypts and stores the key (DPAPI); empty clears it. Falls back to plaintext if DPAPI is unavailable.</summary>
    public void SetApiKey(string? key)
    {
        key = key?.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            GeminiApiKey = string.Empty;
            return;
        }
        string? enc = DpapiHelper.Encrypt(key);
        GeminiApiKey = enc is null ? key : "DPAPI:" + enc;
    }

    /// <summary>True when the persisted secondary API key is DPAPI-wrapped ("DPAPI:...").</summary>
    public bool IsApiKey2Protected() => DpapiHelper.LooksEncrypted(GeminiApiKey2);

    /// <summary>Returns the trimmed decrypted / effective secondary key (null when unset).</summary>
    public string? GetDecryptedApiKey2()
    {
        if (string.IsNullOrWhiteSpace(GeminiApiKey2)) return null;
        if (DpapiHelper.LooksEncrypted(GeminiApiKey2))
        {
            string? decrypted = DpapiHelper.Decrypt(GeminiApiKey2["DPAPI:".Length..]);
            return string.IsNullOrWhiteSpace(decrypted) ? null : decrypted.Trim();
        }
        return GeminiApiKey2.Trim(); // legacy plaintext fallback
    }

    /// <summary>Encrypts and stores the secondary key (DPAPI); empty clears it.</summary>
    public void SetApiKey2(string? key)
    {
        key = key?.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            GeminiApiKey2 = string.Empty;
            return;
        }
        string? enc = DpapiHelper.Encrypt(key);
        GeminiApiKey2 = enc is null ? key : "DPAPI:" + enc;
    }

    private bool TryMigrateLegacyApiKey2()
    {
        if (string.IsNullOrWhiteSpace(GeminiApiKey2)) return false;
        if (DpapiHelper.LooksEncrypted(GeminiApiKey2)) return false;
        string? enc = DpapiHelper.Encrypt(GeminiApiKey2);
        if (enc is null) return false;
        GeminiApiKey2 = "DPAPI:" + enc;
        return true;
    }

    private bool TryMigrateLegacyApiKey()
    {
        if (string.IsNullOrWhiteSpace(GeminiApiKey)) return false;
        if (DpapiHelper.LooksEncrypted(GeminiApiKey)) return false;
        string? enc = DpapiHelper.Encrypt(GeminiApiKey);
        if (enc is null) return false;
        GeminiApiKey = "DPAPI:" + enc;
        return true;
    }
}