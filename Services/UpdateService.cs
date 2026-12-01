using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;

namespace VoxType.Services;

/// <summary>
/// Result of a GitHub Releases update check. <see cref="IsUpdateAvailable"/> is
/// true only when a newer release was published and parsed; <see cref="Error"/>
/// is non-null when the check could not complete (offline, rate-limited, or an
/// unreadable response) - the caller shows a brief inline message and moves on.
/// </summary>
public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    Version CurrentVersion,
    Version? LatestVersion,
    string? ReleaseUrl,
    string? InstallerDownloadUrl,
    string? ReleaseNotes,
    string? Error);

/// <summary>
/// Checks the VoxType GitHub Releases API for a newer build. Every failure mode
/// (no network, DNS, timeout, HTTP 4xx/5xx, malformed JSON, GitHub API rate
/// limiting) is captured in <see cref="UpdateCheckResult.Error"/> rather than
/// thrown, so the background startup check can never crash the app or surface a
/// dialog on a flaky connection.
/// </summary>
public sealed class UpdateService
{
    private static readonly Lazy<UpdateService> _instance = new(() => new UpdateService());
    public static UpdateService Instance => _instance.Value;

    private readonly HttpClient _httpClient;

    /// <summary>
    /// The version of THIS build - the single source of truth the remote
    /// release tag is compared against. Bump it together with the
    /// <c>v<version></c> tag published for the release.
    /// </summary>
    public static readonly Version CurrentVersion = new(1, 1, 0);

    private const string RepoSlug = "plastid000/VoxType";
    private const string LatestReleaseUrl = "https://api.github.com/repos/plastid000/VoxType/releases/latest";
    private const string ReleasesPageUrl = "https://github.com/plastid000/VoxType/releases";

    /// <summary>
    /// Short cap: a stalled network must never hold up startup or a manual
    /// check. A failed check is non-fatal, so a tight timeout only costs a retry
    /// on the next launch.
    /// </summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(8);

    private UpdateService()
    {
        _httpClient = new HttpClient { Timeout = RequestTimeout };

        // GitHub rejects API requests that arrive without a User-Agent header,
        // so identify the app explicitly.
        _httpClient.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("VoxType-App", "1.0"));
        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    /// <summary>
    /// Queries GitHub for the latest published release and compares its
    /// <c>tag_name</c> against <see cref="CurrentVersion"/>. Never throws.
    /// </summary>
    public async Task<UpdateCheckResult> CheckForUpdatesAsync()
    {
        Version current = CurrentVersion;

        string? json;
        try
        {
            json = await FetchLatestReleaseAsync();
        }
        catch (Exception ex)
        {
            // Offline / DNS / timeout / TLS: fail silently so the background
            // startup check never disturbs the user.
            Log($"Update check failed: {ex.GetType().Name}: {ex.Message}");
            return Unreachable(current);
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            // FetchLatestReleaseAsync already logged the exact HTTP status.
            return Unreachable(current);
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string? tag = root.TryGetProperty("tag_name", out JsonElement tagEl)
                ? tagEl.GetString()
                : null;
            string? htmlUrl = root.TryGetProperty("html_url", out JsonElement htmlEl)
                ? htmlEl.GetString()
                : null;
            string? body = root.TryGetProperty("body", out JsonElement bodyEl)
                ? bodyEl.GetString()
                : null;
            string? installer = FindInstallerUrl(root);
            string releaseUrl = string.IsNullOrWhiteSpace(htmlUrl) ? ReleasesPageUrl : htmlUrl!;

            // "v1.2.0" / "V1.2.0" -> "1.2.0"; anything else is unreadable.
            Version? latest = null;
            string? cleaned = tag?.Trim().TrimStart('v', 'V');
            if (cleaned is null || !Version.TryParse(cleaned, out latest))
            {
                Log($"Unreadable tag_name \"{tag}\" in the latest-release payload.");
                return new UpdateCheckResult(false, current, null, releaseUrl, installer, body,
                    "GitHub returned a release this build cannot read - open the releases page to check manually.");
            }

            bool available = latest > current;
            Log($"Update check: latest=v{latest} current=v{current} available={available}");

            return available
                ? new UpdateCheckResult(true, current, latest, releaseUrl, installer, body, null)
                : new UpdateCheckResult(false, current, latest, releaseUrl, installer, body, null);
        }
        catch (Exception ex)
        {
            Log($"Update check could not parse the response: {ex.GetType().Name}: {ex.Message}");
            return new UpdateCheckResult(false, current, null, null, null, null,
                "Could not read the latest release from GitHub. Please try again later.");
        }
    }

    private static UpdateCheckResult Unreachable(Version current) =>
        new(false, current, null, null, null, null,
            "Could not reach GitHub. Check your internet connection and try again.");

    private async Task<string?> FetchLatestReleaseAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
        using HttpResponseMessage response = await _httpClient.SendAsync(request);

        if (!response.IsSuccessStatusCode)
        {
            // 403 with an empty body is GitHub's rate-limit answer for the
            // unauthenticated API; 404 means no release has been published yet.
            Log($"GitHub releases API returned HTTP {(int)response.StatusCode} {response.ReasonPhrase} - treating as no update.");
            return null;
        }

        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>
    /// Download URL of the first release asset that is a Windows installer
    /// (.exe), or null when the release ships source/zip only - the dialog then
    /// falls back to the release page.
    /// </summary>
    private static string? FindInstallerUrl(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out JsonElement assets) ||
            assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (JsonElement asset in assets.EnumerateArray())
        {
            string? name = asset.TryGetProperty("name", out JsonElement nameEl)
                ? nameEl.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

            string? url = asset.TryGetProperty("browser_download_url", out JsonElement urlEl)
                ? urlEl.GetString()
                : null;
            if (!string.IsNullOrWhiteSpace(url)) return url;
        }

        return null;
    }

    private static void Log(string message) =>
        Debug.WriteLine($"[VoxType] UpdateService: {message} (repo: {RepoSlug})");
}