using System;
using System.Security.Cryptography;
using System.Text;

namespace VoxType.Services;

/// <summary>
/// Lightweight DPAPI (Windows Data Protection) helper used to encrypt the
/// Gemini API key at rest with <see cref="DataProtectionScope.CurrentUser"/>.
/// The protected payload is stored as "DPAPI:&lt;base64&gt;" so a legacy plaintext
/// value can be detected and migrated. All failures degrade gracefully to a
/// null / plaintext fallback rather than throwing.
/// </summary>
public static class DpapiHelper
{
    private const string Prefix = "DPAPI:";

    // App-specific entropy so the ciphertext cannot be swapped across tools.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("VoxType.Settings.v1");

    /// <summary>
    /// Encrypts plaintext with DPAPI (CurrentUser). Returns null when DPAPI
    /// is unavailable or the input is empty, so the caller can fall back to
    /// storing the plaintext value.
    /// </summary>
    public static string? Encrypt(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return null;
        try
        {
            byte[] data = Encoding.UTF8.GetBytes(plaintext);
            byte[] enc = ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(enc);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] DPAPI encrypt failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Decrypts a base64 DPAPI payload (the value after the "DPAPI:" prefix).
    /// Returns null when decryption fails or the input is empty.
    /// </summary>
    public static string? Decrypt(string ciphertext)
    {
        if (string.IsNullOrEmpty(ciphertext)) return null;
        try
        {
            byte[] enc = Convert.FromBase64String(ciphertext);
            byte[] data = ProtectedData.Unprotect(enc, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] DPAPI decrypt failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>True when the stored value carries the DPAPI prefix.</summary>
    public static bool LooksEncrypted(string? value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Strips the DPAPI prefix if present; otherwise returns the value as-is.</summary>
    public static string StripPrefix(string value) =>
        LooksEncrypted(value) ? value[Prefix.Length..] : value;
}
