using System.Windows;
using System.Windows.Controls;
using VoxType.Models;
using VoxType.Services;

namespace VoxType.UI.Pages
{
    /// <summary>
    /// Language & AI: bilingual (Bengali/English) mode switchers, offline
    /// fallback and dual Gemini API keys (Key 1 → English, Key 2 → Bengali).
    /// </summary>
    public partial class LanguageAiPage : UserControl
    {
        // Built-in refinement presets (loaded into the prompt box on click).
        private const string PromptBalanced =
            "আসসাজামু আজাইকুম, আমি রাহাত, র্ংপুর থেকে দেখাছি। এমআর টেক বিডি, ভক্সটাইপ, জেমিনি এবং কোডিং নিয়ে কোথা বজিচই।";
        private const string PromptFormal =
            "আপনি বাংলায় কথা বলছেন। শুদ্ধ, মার্জিত ও যুক্তবর্ণসহ বাংলায় প্রতিলিপি করুন। শুধু প্রতিলিপি পাঠান।";
        private const string PromptTechnical =
            "Transcribe Bengali technical speech accurately, preserving English technical terms, code identifiers and Bangla conjuncts. Return ONLY the transcript.";

        private static string GetPreset(string preset) => preset switch
        {
            "Formal Bangla" => PromptFormal,
            "Technical & Code" => PromptTechnical,
            _ => PromptBalanced
        };

        private bool _keyEdited;
        private bool _key2Edited;
        private bool _showingKey;
        private bool _showingKey2;

        public LanguageAiPage()
        {
            InitializeComponent();
            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // Bengali mode
            bool bnGemini = SettingsService.Instance.UseGeminiForBangla;
            _showingKey = false;
            _showingKey2 = false;
            _keyEdited = false;
            _key2Edited = false;

            if (bnGemini)
            {
                ModeGeminiBtn.Opacity = 1;
                ModeLocalBtn.Opacity = 0.55;
                ModeHintText.Text = "Gemini Hybrid is ON for Bengali: audio is transcribed online via Gemini 2.5 Flash and automatically falls back to the local BengaliAI model when offline or on any API error.";
            }
            else
            {
                ModeLocalBtn.Opacity = 1;
                ModeGeminiBtn.Opacity = 0.55;
                ModeHintText.Text = "BengaliAI Local is ON: Bengali audio is transcribed 100% offline with the local ggml-bn model. No audio leaves this machine.";
            }

            // English mode
            bool enGemini = SettingsService.Instance.UseGeminiForEnglish;
            if (enGemini)
            {
                ModeEnGeminiBtn.Opacity = 1;
                ModeEnLocalBtn.Opacity = 0.55;
                EnModeHintText.Text = "Gemini Hybrid is ON for English: audio is transcribed online via Gemini 2.5 Flash and automatically falls back to the local Whisper ggml-en model when offline or on any API error.";
            }
            else
            {
                ModeEnLocalBtn.Opacity = 1;
                ModeEnGeminiBtn.Opacity = 0.55;
                EnModeHintText.Text = "Whisper Local is ON: English audio is transcribed 100% offline with the local ggml-en model. No audio leaves this machine.";
            }

            // Keys are DPAPI-protected and never loaded back into the boxes.
            ApiKeyText.Password = string.Empty;
            ApiKey2Text.Password = string.Empty;
            bool key1Saved = !string.IsNullOrWhiteSpace(SettingsService.Instance.GeminiApiKey);
            bool key2Saved = !string.IsNullOrWhiteSpace(SettingsService.Instance.GeminiApiKey2);
            KeyFeedback.Text = key1Saved
                ? "A primary key is saved (encrypted). Enter a new key and press Save Key to replace it."
                : "No primary key saved yet.";
            Key2Feedback.Text = key2Saved
                ? "A secondary key is saved (encrypted). Enter a new key and press Save Key to replace it."
                : "No secondary key saved yet. Optional - a dedicated Bengali key doubles your free-tier quota.";

            // Prompt
            PromptBox.Text = SettingsService.Instance.BengaliPrompt;
            PromptFeedback.Text = string.Empty;

            // Offline fallback
            OfflineFallbackToggle.IsChecked = SettingsService.Instance.AutoOfflineFallback;
        }
        // ══════════ Bengali mode ══════════
        private void ModeLocal_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.UseGeminiForBangla = false;
            ModeLocalBtn.Opacity = 1;
            ModeGeminiBtn.Opacity = 0.55;
            ModeHintText.Text = "BengaliAI Local is ON: Bengali audio is transcribed 100% offline with the local ggml-bn model. No audio leaves this machine.";
        }

        private void ModeGemini_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.UseGeminiForBangla = true;
            ModeGeminiBtn.Opacity = 1;
            ModeLocalBtn.Opacity = 0.55;
            ModeHintText.Text = "Gemini Hybrid is ON for Bengali: audio is transcribed online via Gemini 2.5 Flash and automatically falls back to the local BengaliAI model when offline or on any API error.";
        }

        // ══════════ English mode ══════════
        private void ModeEnLocal_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.UseGeminiForEnglish = false;
            ModeEnLocalBtn.Opacity = 1;
            ModeEnGeminiBtn.Opacity = 0.55;
            EnModeHintText.Text = "Whisper Local is ON: English audio is transcribed 100% offline with the local ggml-en model. No audio leaves this machine.";
        }

        private void ModeEnGemini_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.UseGeminiForEnglish = true;
            ModeEnGeminiBtn.Opacity = 1;
            ModeEnLocalBtn.Opacity = 0.55;
            EnModeHintText.Text = "Gemini Hybrid is ON for English: audio is transcribed online via Gemini 2.5 Flash and automatically falls back to the local Whisper ggml-en model when offline or on any API error.";
        }

        // ══════════ Offline fallback ══════════
        private void OfflineFallback_Changed(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.AutoOfflineFallback = OfflineFallbackToggle.IsChecked == true;
        }

        // ══════════ Key editing tracking ══════════
        private void ApiKeyPassword_Changed(object sender, RoutedEventArgs e) => _keyEdited = true;
        private void ApiKey2Password_Changed(object sender, RoutedEventArgs e) => _key2Edited = true;

        // ══════════ Show / Hide ══════════
        private void ToggleKeyVisibility_Click(object sender, RoutedEventArgs e)
        {
            if (!_showingKey)
            {
                ApiKeyBox.Text = ApiKeyText.Password;
                ApiKeyBox.Visibility = Visibility.Visible;
                ApiKeyText.Visibility = Visibility.Collapsed;
            }
            else
            {
                ApiKeyBox.Visibility = Visibility.Collapsed;
                ApiKeyText.Visibility = Visibility.Visible;
            }
            _showingKey = !_showingKey;
        }

        private void ToggleKey2Visibility_Click(object sender, RoutedEventArgs e)
        {
            if (!_showingKey2)
            {
                ApiKey2Box.Text = ApiKey2Text.Password;
                ApiKey2Box.Visibility = Visibility.Visible;
                ApiKey2Text.Visibility = Visibility.Collapsed;
            }
            else
            {
                ApiKey2Box.Visibility = Visibility.Collapsed;
                ApiKey2Text.Visibility = Visibility.Visible;
            }
            _showingKey2 = !_showingKey2;
        }
        // ══════════ Save ══════════
        private void SaveKey_Click(object sender, RoutedEventArgs e)
        {
            string key = (_showingKey ? ApiKeyBox.Text : ApiKeyText.Password).Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                if (_keyEdited)
                {
                    SettingsService.Instance.GeminiApiKey = string.Empty;
                    _keyEdited = false;
                    KeyFeedback.Text = "Primary key cleared.";
                }
                else
                {
                    KeyFeedback.Text = "Enter a key first (or edit the box and press Save Key to clear the saved key).";
                }
                return;
            }

            SettingsService.Instance.GeminiApiKey = key;
            ApiKeyText.Password = string.Empty;
            ApiKeyBox.Text = string.Empty;
            _keyEdited = false;
            KeyFeedback.Text = "Primary key saved (encrypted with DPAPI). Used for English, and Bengali when no secondary key exists.";
        }

        private void SaveKey2_Click(object sender, RoutedEventArgs e)
        {
            string key = (_showingKey2 ? ApiKey2Box.Text : ApiKey2Text.Password).Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                if (_key2Edited)
                {
                    SettingsService.Instance.GeminiApiKey2 = string.Empty;
                    _key2Edited = false;
                    Key2Feedback.Text = "Secondary key cleared. Bengali now uses the primary key.";
                }
                else
                {
                    Key2Feedback.Text = "Enter a key first (or edit the box and press Save Key to clear the saved key).";
                }
                return;
            }

            SettingsService.Instance.GeminiApiKey2 = key;
            ApiKey2Text.Password = string.Empty;
            ApiKey2Box.Text = string.Empty;
            _key2Edited = false;
            Key2Feedback.Text = "Secondary key saved (encrypted with DPAPI). Used for Bengali transcription.";
        }

        // ══════════ Refinement prompt ══════════
        private void PresetChip_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button chip && chip.Tag is string preset)
            {
                PromptBox.Text = GetPreset(preset);
                PromptFeedback.Text = $"{preset} preset loaded. Press Save Prompt to apply.";
            }
        }

        private void SavePrompt_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.BengaliPrompt = PromptBox.Text.Trim();
            PromptFeedback.Text = "Custom refinement prompt saved.";
        }

        // ══════════ Test connection ══════════
        private void TestConnection_Click(object sender, RoutedEventArgs e)
        {
            string key = (_showingKey ? ApiKeyBox.Text : ApiKeyText.Password).Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                key = SettingsService.Instance.GeminiApiKey;
            }
            TestKey(key, KeyFeedback, "primary");
        }

        private void TestConnection2_Click(object sender, RoutedEventArgs e)
        {
            string key = (_showingKey2 ? ApiKey2Box.Text : ApiKey2Text.Password).Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                key = SettingsService.Instance.GeminiApiKey2;
            }
            TestKey(key, Key2Feedback, "secondary");
        }

        private void TestKey(string key, TextBlock feedback, string label)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                feedback.Text = $"No {label} key available to test. Save a key first.";
                return;
            }
            feedback.Text = $"Testing the {label} key...";
            _ = TestKeyAsync(key, feedback, label);
        }

        private async System.Threading.Tasks.Task TestKeyAsync(string key, TextBlock feedback, string label)
        {
            try
            {
                using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(8) };
                string url = $"https://generativelanguage.googleapis.com/v1beta/models?key={key}";
                using var response = await http.GetAsync(url);
                feedback.Text = response.IsSuccessStatusCode
                    ? $"{label} key works - connection to Gemini successful."
                    : $"{label} key rejected by Gemini (HTTP {(int)response.StatusCode}). Check the key and try again.";
            }
            catch (Exception)
            {
                feedback.Text = "Connection failed - the machine appears to be offline. The local model will handle transcription.";
            }
        }
    }
}