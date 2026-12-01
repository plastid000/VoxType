using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace VoxType.Services;

//// <summary>
/// Hybrid transcriber using the Google Gemini API for Bengali (BN) and
/// English (EN), with an optional automatic fallback to local Whisper.
/// Returns null when no API key is configured, the API call fails, or the
/// network is unavailable. Every failure - no key, non-200 status, timeout or
/// exception - is written to %AppData%\VoxType\gemini_debug.log so the fallback
/// can always be diagnosed instead of happening silently.
/// </summary>
public class GeminiTranscriptionService : IDisposable
{
    private readonly HttpClient _httpClient;
    private bool _disposed;

    /// <summary>Dedicated Gemini ASR model - fast and low-latency.</summary>
    private const string TranscribeModel = "gemini-3.5-transcribe";

    /// <summary>Multimodal Gemini flash model used as the fast backup.</summary>
    private const string FastFlashModel = "gemini-3.6-flash";

    /// <summary>
    /// Gemini models tried in order for every transcription request. The
    /// dedicated ASR model is tried first (fast, low-latency, no thinking
    /// tokens); the multimodal flash model is the backup for keys that are not
    /// yet on the transcribe model, with its thinking budget pinned to 0 so it
    /// returns a transcript quickly instead of spending 20+ seconds thinking.
    /// A retired version (HTTP 404), an overloaded one (HTTP 503) or a
    /// per-attempt timeout fails over to the next candidate before the caller
    /// falls back to local Whisper; every attempt and HTTP status is logged in
    /// gemini_debug.log.
    /// </summary>
    private static readonly string[] ModelCandidates = { TranscribeModel, FastFlashModel };

    /// <summary>MIME type of the inline audio payload sent to Gemini.</summary>
    private const string AudioMimeType = "audio/wav";

    /// <summary>
    /// Per-model-attempt timeout. The model candidate list is tried in order
    /// (dedicated ASR first, flash backup second) and each attempt is capped so
    /// a slow or thinking-heavy model fails over to the next candidate instead
    /// of stalling a live push-to-talk. Failures that are real API errors
    /// (404/429/503) return instantly, so the cap only affects genuinely slow -
    /// but working - requests.
    /// </summary>
    private static readonly TimeSpan ModelAttemptTimeout = TimeSpan.FromSeconds(15);

    public GeminiTranscriptionService()
    {
        _httpClient = new HttpClient
        {
            Timeout = ModelAttemptTimeout
        };
    }

    /// <summary>
    /// Diagnostics log file. Every Gemini attempt, HTTP status code and error
    /// message is appended here so a fallback to Whisper is never silent.
    /// </summary>
    private static string DebugLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "VoxType",
        "gemini_debug.log");

    /// <summary>
    /// Writes one diagnostic line to the debug output and to
    /// %AppData%\VoxType\gemini_debug.log. Never throws - diagnostics must not
    /// break transcription.
    /// </summary>
    private static void WriteDebug(string message)
    {
        string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
        System.Diagnostics.Debug.WriteLine($"[VoxType] Gemini: {line}");
        try
        {
            string path = DebugLogPath;
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            // Keep the log bounded: start over once it grows past 1 MB.
            if (File.Exists(path) && new FileInfo(path).Length > 1_048_576)
            {
                File.WriteAllText(path, string.Empty);
            }
            File.AppendAllText(path, line + Environment.NewLine);
        }
        catch
        {
            // Logging must never throw.
        }
    }

    /// <summary>Returns a short, non-reversible hint of the key for diagnostics.</summary>
    private static string MaskKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "(none)";
        string k = key.Trim();
        return k.Length <= 8 ? $"len={k.Length}" : $"len={k.Length}, tail={k[^4..]}";
    }

    /// <summary>
    /// Resolves the Gemini API key for a language (dual-key routing):
    /// Key 1 → English, Key 2 → Bangla; a single configured key is used for
    /// both. Fallbacks: GEMINI_API_KEY env var, then gemini_key.txt next to
    /// the executable. Returns null when nothing is configured.
    /// </summary>
    private static string? LoadApiKey(VoxLanguage language)
    {
        // Trimmed, non-empty keys from the DPAPI-encrypted settings store.
        string? key = SettingsService.Instance.GetRoutedApiKey(language);
        if (!string.IsNullOrWhiteSpace(key))
        {
            WriteDebug($"Key source: settings ({SettingsService.Instance.GetRoutedApiKeySource(language)}) {MaskKey(key)}");
            return key!.Trim();
        }

        // Try environment variable next
        key = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (!string.IsNullOrWhiteSpace(key))
        {
            WriteDebug($"Key source: GEMINI_API_KEY env var {MaskKey(key)}");
            return key.Trim();
        }

        // Try local file next to executable
        string exePath = AppContext.BaseDirectory;
        string filePath = Path.Combine(exePath, "gemini_key.txt");
        if (File.Exists(filePath))
        {
            try
            {
                key = File.ReadAllText(filePath);
                if (!string.IsNullOrWhiteSpace(key))
                {
                    WriteDebug($"Key source: gemini_key.txt {MaskKey(key)}");
                    return key.Trim();
                }
            }
            catch (Exception ex)
            {
                WriteDebug($"Failed to read gemini_key.txt: {ex.GetType().Name}: {ex.Message}");
            }
        }

        WriteDebug($"No Gemini key available for {language} (+ no env var / gemini_key.txt)");
        return null;
    }

    /// <summary>
    /// True when at least one Gemini key is available (primary, secondary,
    /// env var or local file) for either language.
    /// </summary>
    public bool IsConfigured => HasAnyKey();

    private static bool HasAnyKey()
    {
        if (SettingsService.Instance.HasAnyGeminiKey) return true;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY"))) return true;
        try
        {
            string filePath = Path.Combine(AppContext.BaseDirectory, "gemini_key.txt");
            return File.Exists(filePath) && !string.IsNullOrWhiteSpace(File.ReadAllText(filePath));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Lightweight connectivity test for a supplied Gemini API key. Pings the
    /// models endpoint and returns a human-readable outcome without touching
    /// the saved key.
    /// </summary>
    public async Task<(bool Ok, string Message)> TestConnectionAsync(string apiKey)
    {
        apiKey = apiKey?.Trim() ?? string.Empty;
        if (apiKey.Length == 0)
        {
            return (false, "Enter a Gemini API key first.");
        }

        try
        {
            string url = "https://generativelanguage.googleapis.com/v1beta/models?key="
                + Uri.EscapeDataString(apiKey);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using HttpResponseMessage response = await _httpClient.SendAsync(request);

            if (response.IsSuccessStatusCode)
            {
                return (true, "Connected — Gemini API is reachable with this key.");
            }

            string body = await response.Content.ReadAsStringAsync();
            return (false, $"Gemini responded HTTP {(int)response.StatusCode}: {Truncate(body, 140)}");
        }
        catch (Exception ex)
        {
            return (false, $"Connection failed: {ex.Message}");
        }
    }

    private static string Truncate(string text, int max)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= max) return text;
        return text[..max] + "…";
    }

    /// <summary>
    /// Transcribes Bengali audio using Gemini API (backwards-compatible
    /// overload — routes to the bilingual path with the Bengali prompt).
    /// Returns null if API key is missing, request fails, or any network error occurs.
    /// </summary>
    /// <param name="audio">16kHz mono float[] samples in range [-1, 1]</param>
    /// <returns>Transcribed text or null on failure</returns>
    public Task<string?> TranscribeAsync(float[] audio) =>
        TranscribeAsync(audio, VoxLanguage.BN);

    /// <summary>
    /// Transcribes audio in the requested language (Bengali or English) via
    /// Gemini API, routing the correct key (Key 1 → EN, Key 2 → BN). Returns
    /// null if no key is configured for the language, the request fails, or
    /// any network error occurs — the caller falls back to local Whisper.
    /// </summary>
    /// <param name="audio">16kHz mono float[] samples in range [-1, 1]</param>
    /// <param name="language">Language to transcribe (EN or BN)</param>
    /// <returns>Transcribed text or null on failure</returns>
    public async Task<string?> TranscribeAsync(float[] audio, VoxLanguage language)
    {
        // Resolve the routed key at call time so a key saved in the dashboard
        // applies without restarting the app.
        string? apiKey = LoadApiKey(language);
        if (string.IsNullOrEmpty(apiKey))
        {
            return null;
        }

        try
        {
            // Convert float[] to 16-bit PCM WAV bytes, then Base64-encode.
            byte[] wavBytes = ConvertFloatToWavBytes(audio);
            string base64Wav = Convert.ToBase64String(wavBytes);

            string prompt = language == VoxLanguage.BN
                ? "Transcribe this Bengali (or Banglish) audio accurately with proper Bengali spelling, conjuncts (যুক্তবর্ণ), and punctuation. Return ONLY the transcribed text, nothing else."
                : "Transcribe this English audio accurately with correct spelling, punctuation and capitalization. Return ONLY the transcribed text, nothing else.";

            var contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { text = prompt },
                        new { inline_data = new { mime_type = AudioMimeType, data = base64Wav } }
                    }
                }
            };

            // Model candidates: a pinned version can be retired for new keys
            // (HTTP 404), temporarily overloaded (HTTP 503), or too slow for a
            // live push-to-talk (per-attempt timeout) - in each case the next
            // candidate is tried before giving up (and falling back to the local
            // Whisper engine when AutoOfflineFallback allows it).
            string? responseJson = null;
            string lastModel = ModelCandidates[^1];

            foreach (string model in ModelCandidates)
            {
                lastModel = model;
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={apiKey}";

                // Per-model payload. The multimodal flash model defaults to
                // spending time on "thinking" tokens, which inflates latency on
                // short audio - pin its thinking budget to 0 so it returns as
                // soon as it has a transcript. The dedicated ASR model does not
                // accept thinkingConfig, so generationConfig is only added for
                // the flash candidate.
                string json = model == FastFlashModel
                    ? JsonSerializer.Serialize(new
                    {
                        contents,
                        generationConfig = new { thinkingConfig = new { thinkingBudget = 0 } }
                    })
                    : JsonSerializer.Serialize(new { contents });
                using var content = new StringContent(json, Encoding.UTF8, "application/json");

                WriteDebug($"POST {url.Split('?')[0]} model={model} lang={language} " +
                           $"wavBytes={wavBytes.Length} mime={AudioMimeType}");

                HttpResponseMessage response;
                try
                {
                    // POST request (15 s cap per attempt on the HttpClient).
                    response = await _httpClient.PostAsync(url, content);
                }
                catch (TaskCanceledException ex)
                {
                    // The attempt hit the per-model timeout (a slow or
                    // thinking-heavy model): log and fail over to the next
                    // candidate - the flash backup for the primary ASR model.
                    WriteDebug($"TIMEOUT after {ModelAttemptTimeout.TotalSeconds:F0}s for {language} model={model}: {ex.Message}");
                    continue;
                }

                if (response.IsSuccessStatusCode)
                {
                    WriteDebug($"OK HTTP 200 from {model} for {language}");
                    responseJson = await response.Content.ReadAsStringAsync();
                    break;
                }

                string errorBody = string.Empty;
                try { errorBody = await response.Content.ReadAsStringAsync(); } catch { }
                WriteDebug($"HTTP {(int)response.StatusCode} {response.ReasonPhrase} from {model} for {language}: " +
                           $"{Truncate(errorBody, 400)}");

                // Retired model (404) or overloaded (503): try the next
                // candidate. Any other status (quota 429, auth 401/403, bad
                // request 400) would fail for every candidate too - give up
                // immediately so the caller can fall back to Whisper.
                if ((int)response.StatusCode is 404 or 503) continue;
                return null;
            }

            if (responseJson is null)
            {
                WriteDebug($"All model candidates exhausted for {language} (last: {lastModel})");
                return null;
            }

            using JsonDocument doc = JsonDocument.Parse(responseJson);
            JsonElement root = doc.RootElement;

            // candidates[0].content.parts[0].text
            if (root.TryGetProperty("candidates", out JsonElement candidates) &&
                candidates.ValueKind == JsonValueKind.Array &&
                candidates.GetArrayLength() > 0 &&
                candidates[0].TryGetProperty("content", out JsonElement contentElem) &&
                contentElem.TryGetProperty("parts", out JsonElement parts) &&
                parts.ValueKind == JsonValueKind.Array &&
                parts.GetArrayLength() > 0 &&
                parts[0].TryGetProperty("text", out JsonElement textElem))
            {
                string? text = textElem.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    WriteDebug($"OK {language}: {text.Length} chars transcribed");
                    return text;
                }
            }

            WriteDebug($"No text in 200 response for {language}: {Truncate(responseJson, 300)}");
            return null;
        }
        catch (TaskCanceledException ex)
        {
            // Safety net for a timeout that escaped the per-model loop.
            WriteDebug($"TIMEOUT after {ModelAttemptTimeout.TotalSeconds:F0}s for {language}: {ex.Message}");
            return null;
        }
        catch (HttpRequestException ex)
        {
            WriteDebug($"Network error for {language}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
        catch (Exception ex)
        {
            WriteDebug($"Request failed for {language}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }


    /// <summary>
    /// Converts 16kHz mono float[] samples (range -1 to 1) into a complete
    /// 16-bit PCM WAV byte array (RIFF header + data).
    /// </summary>
    private static byte[] ConvertFloatToWavBytes(float[] samples)
    {
        const int sampleRate = 16000;
        const int bitsPerSample = 16;
        const int channels = 1;
        const int byteRate = sampleRate * channels * bitsPerSample / 8;
        const int blockAlign = channels * bitsPerSample / 8;

        int sampleCount = samples.Length;
        int dataSize = sampleCount * 2; // 16-bit = 2 bytes per sample
        int fileSize = 44 + dataSize;   // standard 44-byte WAV header

        byte[] wav = new byte[fileSize];

        // RIFF header
        wav[0] = (byte)'R'; wav[1] = (byte)'I'; wav[2] = (byte)'F'; wav[3] = (byte)'F';
        WriteLittleEndianInt(wav, 4, fileSize - 8);
        wav[8] = (byte)'W'; wav[9] = (byte)'A'; wav[10] = (byte)'V'; wav[11] = (byte)'E';

        // fmt sub-chunk (PCM)
        wav[12] = (byte)'f'; wav[13] = (byte)'m'; wav[14] = (byte)'t'; wav[15] = (byte)' ';
        WriteLittleEndianInt(wav, 16, 16);                 // sub-chunk size
        WriteLittleEndianShort(wav, 20, 1);                // PCM audio format
        WriteLittleEndianShort(wav, 22, (ushort)channels); // 1 (mono)
        WriteLittleEndianInt(wav, 24, sampleRate);         // 16000 Hz
        WriteLittleEndianInt(wav, 28, byteRate);           // bytes per second
        WriteLittleEndianShort(wav, 32, (ushort)blockAlign);
        WriteLittleEndianShort(wav, 34, (ushort)bitsPerSample);

        // data sub-chunk
        wav[36] = (byte)'d'; wav[37] = (byte)'a'; wav[38] = (byte)'t'; wav[39] = (byte)'a';
        WriteLittleEndianInt(wav, 40, dataSize);

        // float -> 16-bit PCM (clamped to [-1, 1])
        for (int i = 0; i < sampleCount; i++)
        {
            float sample = samples[i];
            if (sample > 1f) sample = 1f;
            else if (sample < -1f) sample = -1f;

            short pcm = (short)(sample * short.MaxValue);
            wav[44 + i * 2] = (byte)(pcm & 0xFF);
            wav[45 + i * 2] = (byte)((pcm >> 8) & 0xFF);
        }

        return wav;
    }

    private static void WriteLittleEndianInt(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
        buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
    }

    private static void WriteLittleEndianShort(byte[] buffer, int offset, ushort value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _httpClient.Dispose();
    }
}
