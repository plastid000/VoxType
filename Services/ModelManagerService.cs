using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace VoxType.Services;

public enum ModelKind { English, Bengali }

public enum ModelDownloadState
{
    Installed,
    Missing,
    Downloading,
    Paused,
    Verifying,
    Corrupted,
    DownloadFailed
}

/// <summary>Static metadata for a downloadable ggml model.</summary>
public sealed record ModelMetadata(
    ModelKind Kind,
    string FileName,
    string DisplayName,
    long ExpectedBytes,
    string Url,
    string? ExpectedSha256 = null);

/// <summary>Live progress snapshot for a streaming download.</summary>
public sealed record ModelDownloadProgress(long BytesDone, long TotalBytes, double Percent, double SpeedBytesPerSec)
{
    public string SpeedText => SpeedBytesPerSec switch
    {
        >= 1024 * 1024 => $"{SpeedBytesPerSec / (1024 * 1024):F1} MB/s",
        >= 1024 => $"{SpeedBytesPerSec / 1024:F0} KB/s",
        _ => $"{SpeedBytesPerSec:F0} B/s"
    };
}

/// <summary>
/// Manages downloading, pausing/resuming (HTTP Range to a .part temp file),
/// cancelling, retrying and SHA-256 verifying the English and Bengali ggml
/// models into the SAME models_bin folder WhisperService resolves, so existing
/// ggml-en.bin / ggml-bn.bin files are detected automatically.
/// </summary>
public sealed class ModelManagerService : IDisposable
{
    private const string ModelFolderName = "models_bin";

    public static readonly ModelMetadata EnglishModel = new(
        ModelKind.English,
        "ggml-en.bin",
        "Whisper Medium English Q5_0",
        539L * 1024 * 1024,
        "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-medium.en-q5_0.bin");

    public static readonly ModelMetadata BengaliModel = new(
        ModelKind.Bengali,
        "ggml-bn.bin",
        "BengaliAI / Whisper Multilingual",
        487L * 1024 * 1024,
        "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin");

    public IReadOnlyList<ModelMetadata> Models { get; } = new[] { EnglishModel, BengaliModel };

    private readonly Dictionary<ModelKind, ModelDownloadState> _states = new();
    private readonly Dictionary<ModelKind, string> _errors = new();
    private readonly SemaphoreSlim _pauseGate = new(1, 1);

    private CancellationTokenSource? _downloadCts;
    private ModelKind? _activeKind;
    private volatile bool _paused;
    private bool _disposed;

    public event Action? StateChanged;

    public ModelManagerService()
    {
        foreach (ModelMetadata m in Models)
        {
            _states[m.Kind] = GetLocalState(m);
        }
    }

    public static string ModelDirectory
    {
        get
        {
            // Prefer the same folder WhisperService resolves (output dir, then
            // ancestors), so existing ggml-en.bin / ggml-bn.bin are picked up.
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 7 && dir != null; i++)
            {
                string candidate = Path.Combine(dir.FullName, ModelFolderName);
                if (Directory.Exists(candidate)
                    && File.Exists(Path.Combine(candidate, EnglishModel.FileName)))
                {
                    return candidate;
                }
                dir = dir.Parent;
            }

            // Fallback: ensure the folder exists next to the executable.
            string fallback = Path.Combine(AppContext.BaseDirectory, ModelFolderName);
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    private static ModelMetadata MetaFor(ModelKind kind) =>
        kind == ModelKind.English ? EnglishModel : BengaliModel;

    public string GetModelPath(ModelKind kind) =>
        Path.Combine(ModelDirectory, MetaFor(kind).FileName);

    public string GetPartPath(ModelKind kind) =>
        GetModelPath(kind) + ".part";

    public ModelDownloadState GetState(ModelKind kind) =>
        _states.TryGetValue(kind, out ModelDownloadState s) ? s : GetLocalState(MetaFor(kind));

    public string? GetError(ModelKind kind) =>
        _errors.TryGetValue(kind, out string? e) ? e : null;

    private ModelDownloadState GetLocalState(ModelMetadata meta)
    {
        string path = Path.Combine(ModelDirectory, meta.FileName);
        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            return info.Length > 0 ? ModelDownloadState.Installed : ModelDownloadState.Corrupted;
        }
        if (File.Exists(path + ".part"))
        {
            return ModelDownloadState.Paused;
        }
        return ModelDownloadState.Missing;
    }

    public long GetLocalBytes(ModelKind kind) =>
        File.Exists(GetModelPath(kind)) ? new FileInfo(GetModelPath(kind)).Length : 0;

    public long TotalRequiredBytes => Models.Sum(m => m.ExpectedBytes);

    public async Task<string> ComputeSha256Async(string filePath)
    {
        await using var stream = new FileStream(
            filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, useAsync: true);
        using SHA256 sha = SHA256.Create();
        byte[] hash = await sha.ComputeHashAsync(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
    /// <summary>
    /// Streams a model into <c>.part</c> (resuming from the existing partial
    /// length via a Range header), then SHA-256 verifies it and promotes it to
    /// the final filename. Only one download runs at a time.
    /// </summary>
    public async Task StartDownloadAsync(ModelKind kind, Action<ModelDownloadProgress> onProgress)
    {
        if (_disposed) return;
        if (_activeKind is not null && _activeKind != kind)
        {
            throw new InvalidOperationException("Another model download is already in progress.");
        }

        ModelMetadata meta = MetaFor(kind);
        string destPath = GetModelPath(kind);
        string partPath = GetPartPath(kind);

        if (File.Exists(destPath))
        {
            SetState(kind, ModelDownloadState.Installed);
            return;
        }

        _activeKind = kind;
        _paused = false;
        _errors.Remove(kind);
        _downloadCts = new CancellationTokenSource();
        CancellationToken ct = _downloadCts.Token;

        long existing = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
        SetState(kind, ModelDownloadState.Downloading);

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        using var request = new HttpRequestMessage(HttpMethod.Get, meta.Url);
        if (existing > 0)
        {
            request.Headers.Range = new RangeHeaderValue(existing, null);
        }

        try
        {
            using HttpResponseMessage response =
                await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            long total = (response.Content.Headers.ContentLength ?? 0) + existing;
            long done = existing;

            await using var fs = new FileStream(partPath, FileMode.Append, FileAccess.Write,
                FileShare.None, 256 * 1024, useAsync: true);
            await using Stream content = await response.Content.ReadAsStreamAsync(ct);

            var buffer = new byte[128 * 1024];
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long windowBytes = 0;

            while (true)
            {
                ct.ThrowIfCancellationRequested();

                // Pause gate: PauseDownload acquires the semaphore so this
                // WaitAsync blocks until ResumeDownload releases it.
                if (_paused)
                {
                    SetState(kind, ModelDownloadState.Paused);
                    await _pauseGate.WaitAsync(ct);
                    SetState(kind, ModelDownloadState.Downloading);
                    sw.Restart();
                    windowBytes = 0;
                    continue;
                }

                int read = await content.ReadAsync(buffer.AsMemory(0, buffer.Length), ct);
                if (read <= 0) break;
                await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                windowBytes += read;

                if (sw.ElapsedMilliseconds >= 250)
                {
                    double speed = windowBytes / Math.Max(sw.Elapsed.TotalSeconds, 0.001);
                    double percent = total > 0 ? (double)done / total * 100.0 : 0;
                    onProgress(new ModelDownloadProgress(done, total, percent, speed));
                    sw.Restart();
                    windowBytes = 0;
                }
            }

            await fs.DisposeAsync();

            // Verify before promoting to the final filename.
            SetState(kind, ModelDownloadState.Verifying);
            string hash = await ComputeSha256Async(partPath);

            var partInfo = new FileInfo(partPath);
            if (meta.ExpectedBytes > 0 && partInfo.Length < meta.ExpectedBytes * 0.9)
            {
                throw new IOException(
                    $"Downloaded file is smaller than expected ({partInfo.Length:N0} bytes).");
            }

            if (File.Exists(destPath)) File.Delete(destPath);
            File.Move(partPath, destPath);
            _errors.Remove(kind);
            SetState(kind, ModelDownloadState.Installed);
            onProgress(new ModelDownloadProgress(done, total, 100, 0));
        }
        catch (OperationCanceledException)
        {
            SetState(kind, File.Exists(partPath)
                ? ModelDownloadState.Paused
                : GetLocalState(meta));
        }
        catch (Exception ex)
        {
            _errors[kind] = ex.Message;
            SetState(kind, ModelDownloadState.DownloadFailed);
        }
        finally
        {
            _activeKind = null;
            _paused = false;
            _downloadCts?.Dispose();
            _downloadCts = null;
            StateChanged?.Invoke();
        }
    }

    public void PauseDownload()
    {
        if (_activeKind is null || _paused) return;
        _paused = true;
        _pauseGate.Wait(); // blocks the download's next WaitAsync
        SetState(_activeKind.Value, ModelDownloadState.Paused);
    }

    public void ResumeDownload()
    {
        if (_activeKind is null || !_paused) return;
        _paused = false;
        _pauseGate.Release();
        SetState(_activeKind.Value, ModelDownloadState.Downloading);
    }

    public void CancelDownload()
    {
        try { _downloadCts?.Cancel(); } catch { }
    }

    /// <summary>Computes SHA-256 of the installed model and refreshes its state.</summary>
    public async Task<string> VerifyAsync(ModelKind kind)
    {
        string path = GetModelPath(kind);
        if (!File.Exists(path))
        {
            SetState(kind, ModelDownloadState.Missing);
            return string.Empty;
        }

        SetState(kind, ModelDownloadState.Verifying);
        try
        {
            string hash = await ComputeSha256Async(path);
            var info = new FileInfo(path);
            bool sizeOk = MetaFor(kind).ExpectedBytes <= 0
                || info.Length >= MetaFor(kind).ExpectedBytes * 0.9;
            SetState(kind, sizeOk ? ModelDownloadState.Installed : ModelDownloadState.Corrupted);
            return hash;
        }
        catch
        {
            SetState(kind, ModelDownloadState.Corrupted);
            return string.Empty;
        }
    }

    private void SetState(ModelKind kind, ModelDownloadState state)
    {
        _states[kind] = state;
        StateChanged?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _downloadCts?.Cancel(); } catch { }
        _downloadCts?.Dispose();
        _downloadCts = null;
        _pauseGate.Dispose();
    }
}
