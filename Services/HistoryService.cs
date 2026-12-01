using System;
using System.Data;
using System.IO;
using Microsoft.Data.Sqlite;

namespace VoxType.Services;

/// <summary>
/// SQLite-based transcription history service.
/// </summary>
public class HistoryService : IDisposable
{
    private readonly string _dbPath;
    private SqliteConnection? _connection;
    private bool _disposed = false;

    public HistoryService()
    {
        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "VoxType"
        );
        
        if (!Directory.Exists(appDataDir))
        {
            Directory.CreateDirectory(appDataDir);
        }
        
        _dbPath = Path.Combine(appDataDir, "history.db");
    }

    public void Initialize()
    {
        try
        {
            _connection = new SqliteConnection($"Data Source={_dbPath}");
            _connection.Open();

            using var cmd = _connection.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS Transcriptions (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Text TEXT NOT NULL,
                    Language TEXT NOT NULL,
                    Engine TEXT NOT NULL,
                    CreatedAt TEXT NOT NULL
                )";
            cmd.ExecuteNonQuery();

            // Create index for faster sorting
            cmd.CommandText = @"
                CREATE INDEX IF NOT EXISTS IX_Transcriptions_CreatedAt 
                ON Transcriptions(CreatedAt DESC)";
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] HistoryService initialization failed: {ex.Message}");
            _connection?.Dispose();
            _connection = null;
        }
    }

    public void AddEntry(string text, string language, string engine)
    {
        if (_connection is null || _disposed) return;

        try
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Transcriptions (Text, Language, Engine, CreatedAt)
                VALUES ($text, $language, $engine, $createdAt)";
            cmd.Parameters.AddWithValue("$text", text);
            cmd.Parameters.AddWithValue("$language", language);
            cmd.Parameters.AddWithValue("$engine", engine);
            cmd.Parameters.AddWithValue("$createdAt", DateTime.UtcNow.ToString("o"));
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Failed to add history entry: {ex.Message}");
        }
    }

    public HistoryEntry[] GetRecentEntries(int limit = 100)
    {
        if (_connection is null || _disposed) return Array.Empty<HistoryEntry>();

        try
        {
            var entries = new System.Collections.Generic.List<HistoryEntry>();
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, Text, Language, Engine, CreatedAt 
                FROM Transcriptions 
                ORDER BY CreatedAt DESC 
                LIMIT $limit";
            cmd.Parameters.AddWithValue("$limit", limit);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                entries.Add(new HistoryEntry
                {
                    Id = reader.GetInt32(0),
                    Text = reader.GetString(1),
                    Language = reader.GetString(2),
                    Engine = reader.GetString(3),
                    CreatedAt = DateTime.Parse(reader.GetString(4))
                });
            }
            return entries.ToArray();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Failed to get history entries: {ex.Message}");
            return Array.Empty<HistoryEntry>();
        }
    }

    public bool DeleteEntry(int id)
    {
        if (_connection is null || _disposed) return false;

        try
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = "DELETE FROM Transcriptions WHERE Id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            return cmd.ExecuteNonQuery() > 0;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Failed to delete history entry: {ex.Message}");
            return false;
        }
    }

    public int ClearAll()
    {
        if (_connection is null || _disposed) return 0;

        try
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = "DELETE FROM Transcriptions";
            return cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[VoxType] Failed to clear history: {ex.Message}");
            return 0;
        }
    }

    public int GetTotalCount()
    {
        if (_connection is null || _disposed) return 0;

        try
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Transcriptions";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Total words across all saved transcriptions (whitespace split).</summary>
    public int GetTotalWordCount()
    {
        if (_connection is null || _disposed) return 0;

        try
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = "SELECT Text FROM Transcriptions";
            using var reader = cmd.ExecuteReader();
            int words = 0;
            while (reader.Read())
            {
                string text = reader.GetString(0);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    words += text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
                }
            }
            return words;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Count of saved transcriptions for a language ("BN" or "EN").</summary>
    public int GetCountByLanguage(string language)
    {
        if (_connection is null || _disposed) return 0;

        try
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Transcriptions WHERE Language = $lang";
            cmd.Parameters.AddWithValue("$lang", language);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
        catch
        {
            return 0;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _connection?.Dispose();
    }
}

public record HistoryEntry
{
    public int Id { get; init; }
    public string Text { get; init; } = string.Empty;
    public string Language { get; init; } = string.Empty;
    public string Engine { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}