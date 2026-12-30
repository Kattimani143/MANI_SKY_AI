using ManiSkyAI.Core.Models;
using Microsoft.Data.Sqlite;

namespace ManiSkyAI.Core.Database;

public sealed class ChatDatabase
{
    private readonly string _connectionString;

    public ChatDatabase(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        Initialize();
    }

    private void Initialize()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS messages (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                session_id TEXT NOT NULL,
                role TEXT NOT NULL,
                content TEXT NOT NULL,
                language TEXT NOT NULL DEFAULT 'en',
                timestamp_utc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_messages_session ON messages(session_id, id);

            CREATE TABLE IF NOT EXISTS action_logs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                session_id TEXT NOT NULL,
                action_type TEXT NOT NULL,
                details TEXT NOT NULL,
                result TEXT NOT NULL,
                success INTEGER NOT NULL,
                timestamp_utc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_action_logs_session ON action_logs(session_id, id);
            """;
        cmd.ExecuteNonQuery();
    }

    public long AddMessage(ChatMessage msg)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO messages(session_id, role, content, language, timestamp_utc)
            VALUES ($sid, $role, $content, $lang, $ts);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$sid", msg.SessionId);
        cmd.Parameters.AddWithValue("$role", msg.Role);
        cmd.Parameters.AddWithValue("$content", msg.Content);
        cmd.Parameters.AddWithValue("$lang", msg.Language);
        cmd.Parameters.AddWithValue("$ts", msg.TimestampUtc.ToString("O"));
        var id = (long)(cmd.ExecuteScalar() ?? 0L);
        msg.Id = id;
        return id;
    }

    public List<ChatMessage> GetMessages(string sessionId = "default", int limit = 60)
    {
        var list = new List<ChatMessage>();
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, session_id, role, content, language, timestamp_utc
            FROM (
                SELECT * FROM messages WHERE session_id = $sid ORDER BY id DESC LIMIT $lim
            ) sub ORDER BY id ASC;
            """;
        cmd.Parameters.AddWithValue("$sid", sessionId);
        cmd.Parameters.AddWithValue("$lim", Math.Max(1, limit));

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ChatMessage
            {
                Id = reader.GetInt64(0),
                SessionId = reader.GetString(1),
                Role = reader.GetString(2),
                Content = reader.GetString(3),
                Language = reader.GetString(4),
                TimestampUtc = DateTime.TryParse(reader.GetString(5), out var dt) ? dt.ToUniversalTime() : DateTime.UtcNow
            });
        }
        return list;
    }

    public void ClearSession(string sessionId = "default")
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM messages WHERE session_id = $sid;";
        cmd.Parameters.AddWithValue("$sid", sessionId);
        cmd.ExecuteNonQuery();
    }

    public void AddActionLog(ActionLogEntry entry)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO action_logs(session_id, action_type, details, result, success, timestamp_utc)
            VALUES ($sid, $type, $details, $result, $ok, $ts);
            """;
        cmd.Parameters.AddWithValue("$sid", entry.SessionId);
        cmd.Parameters.AddWithValue("$type", entry.ActionType);
        cmd.Parameters.AddWithValue("$details", entry.Details);
        cmd.Parameters.AddWithValue("$result", entry.Result);
        cmd.Parameters.AddWithValue("$ok", entry.Success ? 1 : 0);
        cmd.Parameters.AddWithValue("$ts", entry.TimestampUtc.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public List<ActionLogEntry> GetRecentActionLogs(string sessionId = "default", int limit = 30)
    {
        var list = new List<ActionLogEntry>();
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, session_id, action_type, details, result, success, timestamp_utc
            FROM action_logs WHERE session_id = $sid ORDER BY id DESC LIMIT $lim;
            """;
        cmd.Parameters.AddWithValue("$sid", sessionId);
        cmd.Parameters.AddWithValue("$lim", Math.Max(1, limit));
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ActionLogEntry
            {
                Id = reader.GetInt64(0),
                SessionId = reader.GetString(1),
                ActionType = reader.GetString(2),
                Details = reader.GetString(3),
                Result = reader.GetString(4),
                Success = reader.GetInt64(5) == 1,
                TimestampUtc = DateTime.TryParse(reader.GetString(6), out var dt) ? dt.ToUniversalTime() : DateTime.UtcNow
            });
        }
        return list;
    }
}
