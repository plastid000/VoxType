namespace VoxType.Models;

/// <summary>
/// Result of a single buffer transcription for the Voice Studio / dashboard.
/// <see cref="Engine"/> is "Gemini", "Whisper" or "None";
/// <see cref="Error"/> is non-null only when transcription could not complete.
/// </summary>
public sealed record TranscriptionResult(string Text, string Engine, double DurationSec, string? Error)
{
    /// <summary>True when transcription failed (an error message is set).</summary>
    public bool IsError => !string.IsNullOrWhiteSpace(Error);
}
