using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using Microsoft.Data.Sqlite;

namespace StickyNotes__
{
    public static class AppConfig
    {
        public static readonly string AppName = "StickyNotesPlus";

        public static readonly string DefaultAppDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
        public static readonly string LocationPointerPath = Path.Combine(DefaultAppDir, "datalocation.txt");

        public static readonly string AppDir = ResolveAppDir();
        public static readonly string DbPath = Path.Combine(AppDir, "notes.db");
        public static readonly string ImagesDir = Path.Combine(AppDir, "images");
        public static readonly string AttachmentsDir = Path.Combine(AppDir, "attachments");
        public static readonly string SettingsPath = Path.Combine(AppDir, "settings.json");

        static AppConfig()
        {
            Directory.CreateDirectory(AppDir);
            Directory.CreateDirectory(ImagesDir);
            Directory.CreateDirectory(AttachmentsDir);
        }

        private static string ResolveAppDir()
        {
            try
            {
                if (File.Exists(LocationPointerPath))
                {
                    string customPath = File.ReadAllText(LocationPointerPath).Trim();
                    if (!string.IsNullOrEmpty(customPath))
                    {
                        return customPath;
                    }
                }
            }
            catch { }

            return DefaultAppDir;
        }

        public static void RelocateDataDirectory(string newDir)
        {
            string oldDir = AppDir;
            if (string.Equals(Path.GetFullPath(oldDir).TrimEnd('\\', '/'), Path.GetFullPath(newDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                return;

            Directory.CreateDirectory(newDir);
            CopyDirectoryRecursive(oldDir, newDir);

            Directory.CreateDirectory(DefaultAppDir);
            File.WriteAllText(LocationPointerPath, newDir);

            try
            {
                if (string.Equals(Path.GetFullPath(oldDir).TrimEnd('\\', '/'), Path.GetFullPath(DefaultAppDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var f in Directory.GetFiles(oldDir))
                    {
                        if (!string.Equals(Path.GetFileName(f), "datalocation.txt", StringComparison.OrdinalIgnoreCase))
                        {
                            try { File.Delete(f); } catch { }
                        }
                    }
                    foreach (var d in Directory.GetDirectories(oldDir))
                    {
                        try { Directory.Delete(d, true); } catch { }
                    }
                }
                else
                {
                    Directory.Delete(oldDir, true);
                }
            }
            catch { }
        }

        private static void CopyDirectoryRecursive(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string destFile = Path.Combine(destDir, Path.GetFileName(file));
                File.Copy(file, destFile, true);
            }

            foreach (var subDir in Directory.GetDirectories(sourceDir))
            {
                string destSubDir = Path.Combine(destDir, Path.GetFileName(subDir));
                CopyDirectoryRecursive(subDir, destSubDir);
            }
        }
    }

    public class Note
    {
        public int Id { get; set; }
        public string Title { get; set; } = "";
        public string Content { get; set; } = "";
        public string PlainText { get; set; } = "";
        public string? ImagePath { get; set; }
        public string? OcrText { get; set; }
        public string Color { get; set; } = "yellow";
        public bool IsPinnedDesktop { get; set; }
        public bool IsPoppedOut { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }
        public int? W { get; set; }
        public int? H { get; set; }
        public double CanvasX { get; set; } = 50;
        public double CanvasY { get; set; } = 50;
        public string Category { get; set; } = "General";
        public bool IsFavorite { get; set; }
        public bool IsTemplate { get; set; }
        public bool IsSecure { get; set; }
        public string? Classification { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class NoteHistoryEntry
    {
        public int Id { get; set; }
        public int NoteId { get; set; }
        public string Content { get; set; } = "";
        public DateTime VersionedAt { get; set; }
    }

    public class NoteConnection
    {
        public int FromNoteId { get; set; }
        public int ToNoteId { get; set; }
    }

    public class NoteAttachment
    {
        public int Id { get; set; }
        public int NoteId { get; set; }
        public string FileName { get; set; } = "";
        public string FilePath { get; set; } = "";
        public DateTime AddedAt { get; set; }
        public string? OcrText { get; set; }
    }

    public static class DatabaseHelper
    {
        private static string GetConnectionString() => $"Data Source={AppConfig.DbPath};Mode=ReadWriteCreate;Cache=Shared;";

        public static void InitDatabase()
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();

                cmd.CommandText = @"
                    PRAGMA journal_mode=WAL;
                    PRAGMA synchronous=NORMAL;
                    PRAGMA temp_store=MEMORY;
                    PRAGMA cache_size=-8000;
                    PRAGMA mmap_size=268435456;
                ";
                cmd.ExecuteNonQuery();

                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS notes (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        title TEXT,
                        content TEXT,
                        image_path TEXT,
                        ocr_text TEXT,
                        color TEXT DEFAULT 'yellow',
                        is_pinned_desktop INTEGER DEFAULT 0,
                        is_popped_out INTEGER DEFAULT 0,
                        x INTEGER,
                        y INTEGER,
                        w INTEGER,
                        h INTEGER,
                        created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                        updated_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
                    );
                ";
                cmd.ExecuteNonQuery();

                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS tags (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        name TEXT UNIQUE NOT NULL
                    );
                ";
                cmd.ExecuteNonQuery();

                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS note_tags (
                        note_id INTEGER,
                        tag_id INTEGER,
                        PRIMARY KEY (note_id, tag_id),
                        FOREIGN KEY (note_id) REFERENCES notes(id) ON DELETE CASCADE,
                        FOREIGN KEY (tag_id) REFERENCES tags(id) ON DELETE CASCADE
                    );
                ";
                cmd.ExecuteNonQuery();

                cmd.CommandText = @"
                    CREATE TRIGGER IF NOT EXISTS update_note_timestamp
                    AFTER UPDATE ON notes
                    BEGIN
                        UPDATE notes SET updated_at = CURRENT_TIMESTAMP WHERE id = new.id;
                    END;
                ";
                cmd.ExecuteNonQuery();

                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS note_history (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        note_id INTEGER,
                        content TEXT,
                        versioned_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                        FOREIGN KEY (note_id) REFERENCES notes(id) ON DELETE CASCADE
                    );
                ";
                cmd.ExecuteNonQuery();

                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS note_connections (
                        from_note_id INTEGER,
                        to_note_id INTEGER,
                        PRIMARY KEY (from_note_id, to_note_id),
                        FOREIGN KEY (from_note_id) REFERENCES notes(id) ON DELETE CASCADE,
                        FOREIGN KEY (to_note_id) REFERENCES notes(id) ON DELETE CASCADE
                    );
                ";
                cmd.ExecuteNonQuery();

                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS note_attachments (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        note_id INTEGER,
                        file_name TEXT,
                        file_path TEXT,
                        added_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                        FOREIGN KEY (note_id) REFERENCES notes(id) ON DELETE CASCADE
                    );
                ";
                cmd.ExecuteNonQuery();

                try
                {
                    cmd.CommandText = "ALTER TABLE notes ADD COLUMN canvas_x REAL DEFAULT 50;";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = "ALTER TABLE notes ADD COLUMN canvas_y REAL DEFAULT 50;";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = "ALTER TABLE notes ADD COLUMN category TEXT DEFAULT 'General';";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = "ALTER TABLE notes ADD COLUMN plain_text TEXT;";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = "ALTER TABLE notes ADD COLUMN is_favorite INTEGER DEFAULT 0;";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = "ALTER TABLE notes ADD COLUMN is_template INTEGER DEFAULT 0;";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = "ALTER TABLE notes ADD COLUMN is_secure INTEGER DEFAULT 0;";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = "ALTER TABLE notes ADD COLUMN classification TEXT;";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = "ALTER TABLE note_attachments ADD COLUMN ocr_text TEXT;";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = @"
                        CREATE TABLE IF NOT EXISTS category_colors (
                            category TEXT PRIMARY KEY,
                            color_hex TEXT NOT NULL
                        );
                    ";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                try
                {
                    cmd.CommandText = @"
                        CREATE TABLE IF NOT EXISTS jeffsnotes_sync_map (
                            local_note_id INTEGER PRIMARY KEY,
                            remote_id TEXT UNIQUE NOT NULL,
                            last_synced_signature TEXT,
                            last_synced_remote_updated_at TEXT,
                            last_synced_at TEXT
                        );
                    ";
                    cmd.ExecuteNonQuery();
                }
                catch { }

                cmd.CommandText = @"
                    CREATE INDEX IF NOT EXISTS idx_notes_updated_at ON notes(updated_at);
                    CREATE INDEX IF NOT EXISTS idx_notes_favorite_pinned ON notes(is_favorite, is_pinned_desktop);
                    CREATE INDEX IF NOT EXISTS idx_notes_category ON notes(category);
                    CREATE INDEX IF NOT EXISTS idx_notes_secure ON notes(is_secure);
                    CREATE INDEX IF NOT EXISTS idx_note_tags_note_id ON note_tags(note_id);
                    CREATE INDEX IF NOT EXISTS idx_note_tags_tag_id ON note_tags(tag_id);
                    CREATE INDEX IF NOT EXISTS idx_note_attachments_note_id ON note_attachments(note_id);
                    CREATE INDEX IF NOT EXISTS idx_note_connections_from ON note_connections(from_note_id);
                    CREATE INDEX IF NOT EXISTS idx_note_connections_to ON note_connections(to_note_id);
                ";
                cmd.ExecuteNonQuery();

                CleanupStickyNotesMetadataInDb(conn);

                BackfillPlainText(conn);

                InitFts5(conn);
            }
        }

        private static void BackfillPlainText(SqliteConnection conn)
        {
            try
            {
                var toBackfill = new List<(int id, string content)>();
                var selectCmd = conn.CreateCommand();
                selectCmd.CommandText = "SELECT id, content FROM notes WHERE plain_text IS NULL;";
                using (var reader = selectCmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        toBackfill.Add((reader.GetInt32(0), reader.IsDBNull(1) ? "" : reader.GetString(1)));
                    }
                }

                if (toBackfill.Count > 0)
                {
                    using (var tx = conn.BeginTransaction())
                    {
                        var updateCmd = conn.CreateCommand();
                        updateCmd.Transaction = tx;
                        updateCmd.CommandText = "UPDATE notes SET plain_text = $plain_text WHERE id = $id;";
                        var pPlainText = updateCmd.Parameters.Add("$plain_text", SqliteType.Text);
                        var pId = updateCmd.Parameters.Add("$id", SqliteType.Integer);

                        foreach (var (id, content) in toBackfill)
                        {
                            string plainText = NoteContentHelper.ExtractPlainText(content);
                            pPlainText.Value = plainText;
                            pId.Value = id;
                            updateCmd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                }
            }
            catch { }
        }

        private static void InitFts5(SqliteConnection conn)
        {
            try
            {
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    CREATE VIRTUAL TABLE IF NOT EXISTS notes_fts USING fts5(
                        note_id UNINDEXED,
                        title,
                        plain_text,
                        ocr_text,
                        tokenize='unicode61'
                    );

                    CREATE TRIGGER IF NOT EXISTS notes_ai AFTER INSERT ON notes BEGIN
                        INSERT INTO notes_fts(note_id, title, plain_text, ocr_text)
                        VALUES (new.id, new.title, CASE WHEN new.is_secure = 1 THEN '' ELSE COALESCE(new.plain_text, '') END, CASE WHEN new.is_secure = 1 THEN '' ELSE COALESCE(new.ocr_text, '') END);
                    END;

                    CREATE TRIGGER IF NOT EXISTS notes_ad AFTER DELETE ON notes BEGIN
                        DELETE FROM notes_fts WHERE note_id = old.id;
                    END;

                    CREATE TRIGGER IF NOT EXISTS notes_au AFTER UPDATE ON notes BEGIN
                        DELETE FROM notes_fts WHERE note_id = old.id;
                        INSERT INTO notes_fts(note_id, title, plain_text, ocr_text)
                        VALUES (new.id, new.title, CASE WHEN new.is_secure = 1 THEN '' ELSE COALESCE(new.plain_text, '') END, CASE WHEN new.is_secure = 1 THEN '' ELSE COALESCE(new.ocr_text, '') END);
                    END;

                    INSERT INTO notes_fts(note_id, title, plain_text, ocr_text)
                    SELECT id, title, CASE WHEN is_secure = 1 THEN '' ELSE COALESCE(plain_text, '') END, CASE WHEN is_secure = 1 THEN '' ELSE COALESCE(ocr_text, '') END
                    FROM notes
                    WHERE id NOT IN (SELECT note_id FROM notes_fts);
                ";
                cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                Console.WriteLine("FTS5 initialization notice: " + ex.Message);
            }
        }

        private static void CleanupStickyNotesMetadataInDb(Microsoft.Data.Sqlite.SqliteConnection conn)
        {
            try
            {
                var checkCmd = conn.CreateCommand();
                checkCmd.CommandText = "SELECT id, title, content FROM notes WHERE title LIKE '%\\id=%' OR content LIKE '%\\id=%' OR title LIKE '%\\np=%' OR title LIKE '%\\li=%';";
                var toClean = new System.Collections.Generic.List<(int id, string title, string content)>();
                using (var r = checkCmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        int nid = r.GetInt32(0);
                        string t = r.IsDBNull(1) ? "" : r.GetString(1);
                        string c = r.IsDBNull(2) ? "" : r.GetString(2);
                        toClean.Add((nid, t, c));
                    }
                }

                if (toClean.Count > 0)
                {
                    var metaRegex = new System.Text.RegularExpressions.Regex(
                        @"\\(?:id|np|li|wi|ts|bidi|lnspc)=[^\s\\]*\s?",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                    using (var tx = conn.BeginTransaction())
                    {
                        var upd = conn.CreateCommand();
                        upd.Transaction = tx;
                        upd.CommandText = "UPDATE notes SET title = $t, content = $c WHERE id = $id;";
                        var pTitle = upd.Parameters.Add("$t", SqliteType.Text);
                        var pContent = upd.Parameters.Add("$c", SqliteType.Text);
                        var pId = upd.Parameters.Add("$id", SqliteType.Integer);

                        foreach (var (nid, title, content) in toClean)
                        {
                            string cleanTitle = metaRegex.Replace(title, "").Trim();
                            string cleanContent = metaRegex.Replace(content, "").Trim();
                            if (cleanTitle == title && cleanContent == content) continue;

                            pTitle.Value = cleanTitle;
                            pContent.Value = cleanContent;
                            pId.Value = nid;
                            upd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                }
            }
            catch { }
        }

        public static int CreateNote(string title = "", string content = "", string? imagePath = null, string? ocrText = null, string color = "yellow", bool isSecure = false, string? classification = null)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO notes (title, content, plain_text, image_path, ocr_text, color, is_secure, classification)
                    VALUES ($title, $content, $plain_text, $image_path, $ocr_text, $color, $is_secure, $classification);
                    SELECT last_insert_rowid();
                ";
                cmd.Parameters.AddWithValue("$title", title);
                cmd.Parameters.AddWithValue("$content", content);

                cmd.Parameters.AddWithValue("$plain_text", isSecure ? "" : NoteContentHelper.ExtractPlainText(content));
                cmd.Parameters.AddWithValue("$image_path", (object?)imagePath ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$ocr_text", isSecure ? DBNull.Value : (object?)ocrText ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$color", color);
                cmd.Parameters.AddWithValue("$is_secure", isSecure ? 1 : 0);
                cmd.Parameters.AddWithValue("$classification", (object?)classification ?? DBNull.Value);

                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }

        public static void UpdateNote(Note note)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    UPDATE notes SET
                        title = $title,
                        content = $content,
                        plain_text = $plain_text,
                        image_path = $image_path,
                        ocr_text = $ocr_text,
                        color = $color,
                        is_pinned_desktop = $is_pinned,
                        is_popped_out = $is_popped,
                        x = $x,
                        y = $y,
                        w = $w,
                        h = $h,
                        canvas_x = $canvas_x,
                        canvas_y = $canvas_y,
                        category = $category,
                        is_template = $is_template,
                        is_secure = $is_secure,
                        classification = $classification
                    WHERE id = $id;
                ";
                cmd.Parameters.AddWithValue("$title", note.Title);
                cmd.Parameters.AddWithValue("$content", note.Content);

                cmd.Parameters.AddWithValue("$plain_text", note.IsSecure ? "" : NoteContentHelper.ExtractPlainText(note.Content));
                cmd.Parameters.AddWithValue("$image_path", (object?)note.ImagePath ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$ocr_text", note.IsSecure ? DBNull.Value : (object?)note.OcrText ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$color", note.Color);
                cmd.Parameters.AddWithValue("$is_pinned", note.IsPinnedDesktop ? 1 : 0);
                cmd.Parameters.AddWithValue("$is_popped", note.IsPoppedOut ? 1 : 0);
                cmd.Parameters.AddWithValue("$x", (object?)note.X ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$y", (object?)note.Y ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$w", (object?)note.W ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$h", (object?)note.H ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$canvas_x", note.CanvasX);
                cmd.Parameters.AddWithValue("$canvas_y", note.CanvasY);
                cmd.Parameters.AddWithValue("$category", note.Category);
                cmd.Parameters.AddWithValue("$is_template", note.IsTemplate ? 1 : 0);
                cmd.Parameters.AddWithValue("$is_secure", note.IsSecure ? 1 : 0);
                cmd.Parameters.AddWithValue("$classification", (object?)note.Classification ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$id", note.Id);

                cmd.ExecuteNonQuery();
            }
        }

        public static void DeleteNote(int id)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM notes WHERE id = $id;";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();

                var cleanupCmd = conn.CreateCommand();
                cleanupCmd.CommandText = "DELETE FROM tags WHERE id NOT IN (SELECT DISTINCT tag_id FROM note_tags);";
                cleanupCmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Re-inserts a note that was just deleted (same id) together with its tags and attachment records,
        /// so "Undo" brings back exactly what was removed. Attachment files are not deleted by DeleteNote,
        /// so only the database rows need restoring.
        /// </summary>
        public static bool RestoreNote(Note note, List<string> tags, List<NoteAttachment> attachments)
        {
            try
            {
                using (var conn = new SqliteConnection(GetConnectionString()))
                {
                    conn.Open();
                    var cmd = conn.CreateCommand();
                    cmd.CommandText = @"
                        INSERT INTO notes (id, title, content, plain_text, image_path, ocr_text, color,
                                           is_pinned_desktop, is_popped_out, x, y, w, h, canvas_x, canvas_y,
                                           category, is_favorite, is_template, is_secure, classification, created_at)
                        VALUES ($id, $title, $content, $plain_text, $image_path, $ocr_text, $color,
                                $is_pinned, $is_popped, $x, $y, $w, $h, $canvas_x, $canvas_y,
                                $category, $is_favorite, $is_template, $is_secure, $classification, $created_at);";
                    cmd.Parameters.AddWithValue("$id", note.Id);
                    cmd.Parameters.AddWithValue("$title", note.Title);
                    cmd.Parameters.AddWithValue("$content", note.Content);
                    cmd.Parameters.AddWithValue("$plain_text", note.PlainText ?? "");
                    cmd.Parameters.AddWithValue("$image_path", (object?)note.ImagePath ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$ocr_text", (object?)note.OcrText ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$color", note.Color);
                    cmd.Parameters.AddWithValue("$is_pinned", note.IsPinnedDesktop ? 1 : 0);
                    cmd.Parameters.AddWithValue("$is_popped", 0);
                    cmd.Parameters.AddWithValue("$x", (object?)note.X ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$y", (object?)note.Y ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$w", (object?)note.W ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$h", (object?)note.H ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$canvas_x", note.CanvasX);
                    cmd.Parameters.AddWithValue("$canvas_y", note.CanvasY);
                    cmd.Parameters.AddWithValue("$category", note.Category);
                    cmd.Parameters.AddWithValue("$is_favorite", note.IsFavorite ? 1 : 0);
                    cmd.Parameters.AddWithValue("$is_template", note.IsTemplate ? 1 : 0);
                    cmd.Parameters.AddWithValue("$is_secure", note.IsSecure ? 1 : 0);
                    cmd.Parameters.AddWithValue("$classification", (object?)note.Classification ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("$created_at", note.CreatedAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss"));
                    cmd.ExecuteNonQuery();

                    foreach (var att in attachments)
                    {
                        var attCmd = conn.CreateCommand();
                        attCmd.CommandText = "INSERT INTO note_attachments (note_id, file_name, file_path) VALUES ($note, $name, $path);";
                        attCmd.Parameters.AddWithValue("$note", note.Id);
                        attCmd.Parameters.AddWithValue("$name", att.FileName);
                        attCmd.Parameters.AddWithValue("$path", att.FilePath);
                        attCmd.ExecuteNonQuery();
                    }
                }

                foreach (var tag in tags)
                {
                    AddTagToNote(note.Id, tag);
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error(ex, "RestoreNote");
                return false;
            }
        }

        public static void ClearAllNotes()
        {
            var attachmentPaths = new List<string>();
            var imagePaths = new List<string>();

            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();

                var attCmd = conn.CreateCommand();
                attCmd.CommandText = "SELECT file_path FROM note_attachments;";
                using (var reader = attCmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (!reader.IsDBNull(0)) attachmentPaths.Add(reader.GetString(0));
                    }
                }

                var imgCmd = conn.CreateCommand();
                imgCmd.CommandText = "SELECT image_path FROM notes WHERE image_path IS NOT NULL;";
                using (var reader = imgCmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (!reader.IsDBNull(0)) imagePaths.Add(reader.GetString(0));
                    }
                }

                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    DELETE FROM note_attachments;
                    DELETE FROM note_connections;
                    DELETE FROM note_history;
                    DELETE FROM note_tags;
                    DELETE FROM tags;
                    DELETE FROM notes;
                ";
                cmd.ExecuteNonQuery();
            }

            foreach (var path in attachmentPaths.Concat(imagePaths))
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        public static Note? GetNote(int id)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT * FROM notes WHERE id = $id;";
                cmd.Parameters.AddWithValue("$id", id);

                using (var reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        return ReadNote(reader);
                    }
                }
            }
            return null;
        }

        public static int GetNoteCount()
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM notes;";
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }

        public static List<Note> ListNotes(string? searchQuery = null, string? tagFilter = null, string? categoryFilter = null, DateTime? updatedSince = null, bool includeContent = false)
        {
            var notes = new List<Note>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();

                string columns = includeContent
                    ? "n.id, n.title, n.content, n.plain_text, n.image_path, n.ocr_text, n.color, n.is_pinned_desktop, n.is_popped_out, n.x, n.y, n.w, n.h, n.canvas_x, n.canvas_y, n.category, n.is_favorite, n.is_template, n.is_secure, n.classification, n.created_at, n.updated_at"
                    : "n.id, n.title, n.plain_text, n.image_path, n.ocr_text, n.color, n.is_pinned_desktop, n.is_popped_out, n.x, n.y, n.w, n.h, n.canvas_x, n.canvas_y, n.category, n.is_favorite, n.is_template, n.is_secure, n.classification, n.created_at, n.updated_at";

                string query = $"SELECT DISTINCT {columns} FROM notes n";
                var conditions = new List<string>();

                if (!string.IsNullOrEmpty(tagFilter))
                {
                    query += " JOIN note_tags nt ON n.id = nt.note_id JOIN tags t ON nt.tag_id = t.id";
                    conditions.Add("t.name = $tag");
                    cmd.Parameters.AddWithValue("$tag", tagFilter.Trim().ToLower());
                }

                if (!string.IsNullOrEmpty(searchQuery))
                {
                    var searchTokens = searchQuery.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < searchTokens.Length; i++)
                    {
                        string paramName = $"$search{i}";
                        conditions.Add($"(n.title LIKE {paramName} OR n.plain_text LIKE {paramName} OR n.ocr_text LIKE {paramName} OR n.id IN (SELECT note_id FROM note_attachments WHERE ocr_text LIKE {paramName}))");
                        cmd.Parameters.AddWithValue(paramName, $"%{searchTokens[i]}%");
                    }
                }

                if (!string.IsNullOrEmpty(categoryFilter))
                {
                    conditions.Add("n.category = $category");
                    cmd.Parameters.AddWithValue("$category", categoryFilter);
                }

                if (updatedSince != null)
                {
                    conditions.Add("n.updated_at >= $updated_since");
                    cmd.Parameters.AddWithValue("$updated_since", updatedSince.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                }

                if (conditions.Count > 0)
                {
                    query += " WHERE " + string.Join(" AND ", conditions);
                }

                query += " ORDER BY n.is_favorite DESC, n.is_pinned_desktop DESC, n.updated_at DESC";
                // nosemgrep: csharp.lang.security.sqli.csharp-sqli.csharp-sqli -- constant SQL fragments; all values are bound parameters
                cmd.CommandText = query;

                using (var reader = cmd.ExecuteReader())
                {
                    int ordId = reader.GetOrdinal("id");
                    int ordTitle = reader.GetOrdinal("title");
                    int ordContent = includeContent ? reader.GetOrdinal("content") : -1;
                    int ordPlainText = reader.GetOrdinal("plain_text");
                    int ordImagePath = reader.GetOrdinal("image_path");
                    int ordOcrText = reader.GetOrdinal("ocr_text");
                    int ordColor = reader.GetOrdinal("color");
                    int ordIsPinned = reader.GetOrdinal("is_pinned_desktop");
                    int ordIsPopped = reader.GetOrdinal("is_popped_out");
                    int ordX = reader.GetOrdinal("x");
                    int ordY = reader.GetOrdinal("y");
                    int ordW = reader.GetOrdinal("w");
                    int ordH = reader.GetOrdinal("h");
                    int ordCanvasX = reader.GetOrdinal("canvas_x");
                    int ordCanvasY = reader.GetOrdinal("canvas_y");
                    int ordCategory = reader.GetOrdinal("category");
                    int ordIsFavorite = reader.GetOrdinal("is_favorite");
                    int ordIsTemplate = reader.GetOrdinal("is_template");
                    int ordIsSecure = reader.GetOrdinal("is_secure");
                    int ordClassification = -1;
                    try { ordClassification = reader.GetOrdinal("classification"); } catch { }
                    int ordCreatedAt = reader.GetOrdinal("created_at");
                    int ordUpdatedAt = reader.GetOrdinal("updated_at");

                    while (reader.Read())
                    {
                        notes.Add(new Note
                        {
                            Id = reader.GetInt32(ordId),
                            Title = reader.IsDBNull(ordTitle) ? "" : reader.GetString(ordTitle),
                            Content = ordContent >= 0 && !reader.IsDBNull(ordContent) ? reader.GetString(ordContent) : "",
                            PlainText = ordPlainText >= 0 && !reader.IsDBNull(ordPlainText) ? reader.GetString(ordPlainText) : "",
                            ImagePath = ordImagePath >= 0 && !reader.IsDBNull(ordImagePath) ? reader.GetString(ordImagePath) : null,
                            OcrText = ordOcrText >= 0 && !reader.IsDBNull(ordOcrText) ? reader.GetString(ordOcrText) : null,
                            Color = ordColor >= 0 && !reader.IsDBNull(ordColor) ? reader.GetString(ordColor) : "yellow",
                            IsPinnedDesktop = ordIsPinned >= 0 && reader.GetInt32(ordIsPinned) == 1,
                            IsPoppedOut = ordIsPopped >= 0 && reader.GetInt32(ordIsPopped) == 1,
                            X = ordX >= 0 && !reader.IsDBNull(ordX) ? reader.GetInt32(ordX) : null,
                            Y = ordY >= 0 && !reader.IsDBNull(ordY) ? reader.GetInt32(ordY) : null,
                            W = ordW >= 0 && !reader.IsDBNull(ordW) ? reader.GetInt32(ordW) : null,
                            H = ordH >= 0 && !reader.IsDBNull(ordH) ? reader.GetInt32(ordH) : null,
                            CanvasX = ordCanvasX >= 0 && !reader.IsDBNull(ordCanvasX) ? reader.GetDouble(ordCanvasX) : 50,
                            CanvasY = ordCanvasY >= 0 && !reader.IsDBNull(ordCanvasY) ? reader.GetDouble(ordCanvasY) : 50,
                            Category = ordCategory >= 0 && !reader.IsDBNull(ordCategory) ? reader.GetString(ordCategory) : "General",
                            IsFavorite = ordIsFavorite >= 0 && !reader.IsDBNull(ordIsFavorite) && reader.GetInt32(ordIsFavorite) == 1,
                            IsTemplate = ordIsTemplate >= 0 && !reader.IsDBNull(ordIsTemplate) && reader.GetInt32(ordIsTemplate) == 1,
                            IsSecure = ordIsSecure >= 0 && !reader.IsDBNull(ordIsSecure) && reader.GetInt32(ordIsSecure) == 1,
                            Classification = ordClassification >= 0 && !reader.IsDBNull(ordClassification) ? reader.GetString(ordClassification) : null,
                            CreatedAt = ordCreatedAt >= 0 && !reader.IsDBNull(ordCreatedAt) ? ParseSqliteDateTime(reader.GetString(ordCreatedAt)) : DateTime.MinValue,
                            UpdatedAt = ordUpdatedAt >= 0 && !reader.IsDBNull(ordUpdatedAt) ? ParseSqliteDateTime(reader.GetString(ordUpdatedAt)) : DateTime.MinValue
                        });
                    }
                }
            }
            return notes;
        }

        public static List<Note> SearchNotesFts(string query, string? tagFilter = null, string? categoryFilter = null, DateTime? updatedSince = null)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return ListNotes(null, tagFilter, categoryFilter, updatedSince);
            }

            try
            {
                var words = query.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(w => w.Trim().Replace("\"", "\"\""))
                    .Where(w => !string.IsNullOrWhiteSpace(w) && !w.All(c => !char.IsLetterOrDigit(c)))
                    .Select(w => $"\"{w}\"*")
                    .ToList();

                if (words.Count == 0)
                {
                    return ListNotes(query, tagFilter, categoryFilter, updatedSince);
                }

                string ftsMatch = string.Join(" ", words);
                var notes = new List<Note>();

                using (var conn = new SqliteConnection(GetConnectionString()))
                {
                    conn.Open();
                    var cmd = conn.CreateCommand();

                    string sql = @"
                        SELECT n.id, n.title, n.plain_text, n.image_path, n.ocr_text, n.color,
                               n.is_pinned_desktop, n.is_popped_out, n.x, n.y, n.w, n.h,
                               n.canvas_x, n.canvas_y, n.category, n.is_favorite, n.is_template, n.is_secure,
                               n.created_at, n.updated_at,
                               bm25(notes_fts, 5.0, 2.0, 1.0) AS rank
                        FROM notes_fts fts
                        JOIN notes n ON fts.note_id = n.id";

                    var conditions = new List<string> { "notes_fts MATCH $fts" };
                    cmd.Parameters.AddWithValue("$fts", ftsMatch);

                    if (!string.IsNullOrEmpty(tagFilter))
                    {
                        sql += " JOIN note_tags nt ON n.id = nt.note_id JOIN tags t ON nt.tag_id = t.id";
                        conditions.Add("t.name = $tag");
                        cmd.Parameters.AddWithValue("$tag", tagFilter.Trim().ToLower());
                    }

                    if (!string.IsNullOrEmpty(categoryFilter))
                    {
                        conditions.Add("n.category = $category");
                        cmd.Parameters.AddWithValue("$category", categoryFilter);
                    }

                    if (updatedSince != null)
                    {
                        conditions.Add("n.updated_at >= $updated_since");
                        cmd.Parameters.AddWithValue("$updated_since", updatedSince.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                    }

                    sql += " WHERE " + string.Join(" AND ", conditions);
                    sql += " ORDER BY n.is_favorite DESC, rank ASC, n.updated_at DESC;";
                    // nosemgrep: csharp.lang.security.sqli.csharp-sqli.csharp-sqli -- constant SQL fragments; all values are bound parameters
                    cmd.CommandText = sql;

                    using (var reader = cmd.ExecuteReader())
                    {
                        var rowReader = new NoteRowReader(reader);
                        while (reader.Read())
                        {
                            notes.Add(rowReader.Read(reader));
                        }
                    }
                }

                return notes;
            }
            catch (Exception ex)
            {
                Console.WriteLine("SearchNotesFts fallback to ListNotes: " + ex.Message);
                return ListNotes(query, tagFilter, categoryFilter, updatedSince);
            }
        }

        public static void AddTagToNote(int noteId, string tagName)
        {
            tagName = tagName.Trim().ToLower();
            if (string.IsNullOrEmpty(tagName)) return;

            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var transaction = conn.BeginTransaction();
                try
                {
                    var cmd = conn.CreateCommand();
                    cmd.Transaction = transaction;
                    cmd.CommandText = "INSERT OR IGNORE INTO tags (name) VALUES ($name);";
                    cmd.Parameters.AddWithValue("$name", tagName);
                    cmd.ExecuteNonQuery();

                    cmd = conn.CreateCommand();
                    cmd.Transaction = transaction;
                    cmd.CommandText = "SELECT id FROM tags WHERE name = $name;";
                    cmd.Parameters.AddWithValue("$name", tagName);
                    int tagId = Convert.ToInt32(cmd.ExecuteScalar());

                    cmd = conn.CreateCommand();
                    cmd.Transaction = transaction;
                    cmd.CommandText = "INSERT OR IGNORE INTO note_tags (note_id, tag_id) VALUES ($noteId, $tagId);";
                    cmd.Parameters.AddWithValue("$noteId", noteId);
                    cmd.Parameters.AddWithValue("$tagId", tagId);
                    cmd.ExecuteNonQuery();

                    transaction.Commit();
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
        }

        public static void RemoveTagFromNote(int noteId, string tagName)
        {
            tagName = tagName.Trim().ToLower();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    DELETE FROM note_tags
                    WHERE note_id = $noteId AND tag_id = (SELECT id FROM tags WHERE name = $name);
                ";
                cmd.Parameters.AddWithValue("$noteId", noteId);
                cmd.Parameters.AddWithValue("$name", tagName);
                cmd.ExecuteNonQuery();

                cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM tags WHERE id NOT IN (SELECT DISTINCT tag_id FROM note_tags);";
                cmd.ExecuteNonQuery();
            }
        }

        public static List<string> GetNoteTags(int noteId)
        {
            var tags = new List<string>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT t.name FROM tags t
                    JOIN note_tags nt ON t.id = nt.tag_id
                    WHERE nt.note_id = $noteId
                    ORDER BY t.name ASC;
                ";
                cmd.Parameters.AddWithValue("$noteId", noteId);

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        tags.Add(reader.GetString(0));
                    }
                }
            }
            return tags;
        }

        public static List<string> ListAllTags()
        {
            var tags = new List<string>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT DISTINCT t.name FROM tags t
                    JOIN note_tags nt ON nt.tag_id = t.id
                    ORDER BY t.name ASC;
                ";

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        tags.Add(reader.GetString(0));
                    }
                }
            }
            return tags;
        }

        public static List<string> ListAllCategories()
        {
            var categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "General" };
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT DISTINCT category FROM notes WHERE category IS NOT NULL AND category != '';";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (!reader.IsDBNull(0))
                        {
                            string cat = reader.GetString(0).Trim();
                            if (!string.IsNullOrEmpty(cat))
                            {
                                categories.Add(cat);
                            }
                        }
                    }
                }
            }
            return categories.OrderBy(c => c).ToList();
        }

        public static Dictionary<int, List<string>> GetAllNoteTagsMap()
        {
            var map = new Dictionary<int, List<string>>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT nt.note_id, t.name
                    FROM note_tags nt
                    JOIN tags t ON t.id = nt.tag_id
                    ORDER BY t.name ASC;";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        int noteId = reader.GetInt32(0);
                        string tag = reader.GetString(1);
                        if (!map.ContainsKey(noteId)) map[noteId] = new List<string>();
                        map[noteId].Add(tag);
                    }
                }
            }
            return map;
        }

        public static Dictionary<int, List<NoteAttachment>> GetAllNoteAttachmentsMap()
        {
            var map = new Dictionary<int, List<NoteAttachment>>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT id, note_id, file_name, file_path, added_at, ocr_text FROM note_attachments ORDER BY added_at ASC;";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var attachment = new NoteAttachment
                        {
                            Id = reader.GetInt32(0),
                            NoteId = reader.GetInt32(1),
                            FileName = reader.GetString(2),
                            FilePath = reader.IsDBNull(3) ? "" : reader.GetString(3),
                            AddedAt = reader.IsDBNull(4) ? DateTime.MinValue : DateTime.Parse(reader.GetString(4)),
                            OcrText = reader.IsDBNull(5) ? null : reader.GetString(5)
                        };
                        if (!map.ContainsKey(attachment.NoteId)) map[attachment.NoteId] = new List<NoteAttachment>();
                        map[attachment.NoteId].Add(attachment);
                    }
                }
            }
            return map;
        }

        public static List<(int NoteId, string NoteTitle, string NoteColor, string TagName)> GetAllNoteTagPairs()
        {
            var result = new List<(int, string, string, string)>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT n.id, COALESCE(n.title, ''), COALESCE(n.color, 'yellow'), t.name
                    FROM notes n
                    JOIN note_tags nt ON nt.note_id = n.id
                    JOIN tags t ON t.id = nt.tag_id
                    ORDER BY n.id;";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                        result.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
                }
            }
            return result;
        }

        public static Note? GetNoteByTitle(string title)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT * FROM notes WHERE title = $title COLLATE NOCASE LIMIT 1;";
                cmd.Parameters.AddWithValue("$title", title);
                using (var reader = cmd.ExecuteReader())
                {
                    if (reader.Read()) return ReadNote(reader);
                }
            }
            return null;
        }

        public static List<Note> GetBacklinks(int noteId)
        {
            var notes = new List<Note>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT DISTINCT n.* FROM notes n
                    JOIN note_connections nc ON
                        (nc.from_note_id = n.id AND nc.to_note_id = $noteId)
                        OR (nc.to_note_id = n.id AND nc.from_note_id = $noteId)
                    WHERE n.id != $noteId
                    ORDER BY n.updated_at DESC;";
                cmd.Parameters.AddWithValue("$noteId", noteId);
                using (var reader = cmd.ExecuteReader())
                {
                    var rowReader = new NoteRowReader(reader);
                    while (reader.Read()) notes.Add(rowReader.Read(reader));
                }
            }
            return notes;
        }

        public static void SetNoteIsTemplate(int noteId, bool isTemplate)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE notes SET is_template = $v WHERE id = $id;";
                cmd.Parameters.AddWithValue("$v", isTemplate ? 1 : 0);
                cmd.Parameters.AddWithValue("$id", noteId);
                cmd.ExecuteNonQuery();
            }
        }

        public static List<Note> ListTemplates()
        {
            var notes = new List<Note>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT * FROM notes WHERE is_template = 1 ORDER BY updated_at DESC;";
                using (var reader = cmd.ExecuteReader())
                {
                    var rowReader = new NoteRowReader(reader);
                    while (reader.Read()) notes.Add(rowReader.Read(reader));
                }
            }
            return notes;
        }

        public static void AddNoteHistoryEntry(int noteId, string content)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();

                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO note_history (note_id, content)
                    VALUES ($note_id, $content);
                ";
                cmd.Parameters.AddWithValue("$note_id", noteId);
                cmd.Parameters.AddWithValue("$content", content);
                cmd.ExecuteNonQuery();

                var cleanupCmd = conn.CreateCommand();
                cleanupCmd.CommandText = @"
                    DELETE FROM note_history
                    WHERE note_id = $note_id AND id NOT IN (
                        SELECT id FROM note_history
                        WHERE note_id = $note_id
                        ORDER BY versioned_at DESC LIMIT 25
                    );
                ";
                cleanupCmd.Parameters.AddWithValue("$note_id", noteId);
                cleanupCmd.ExecuteNonQuery();
            }
        }

        public static List<NoteHistoryEntry> GetNoteHistory(int noteId)
        {
            var list = new List<NoteHistoryEntry>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT id, note_id, content, versioned_at
                    FROM note_history
                    WHERE note_id = $note_id
                    ORDER BY versioned_at DESC;
                ";
                cmd.Parameters.AddWithValue("$note_id", noteId);
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new NoteHistoryEntry
                        {
                            Id = reader.GetInt32(0),
                            NoteId = reader.GetInt32(1),
                            Content = reader.GetString(2),
                            VersionedAt = DateTime.Parse(reader.GetString(3))
                        });
                    }
                }
            }
            return list;
        }

        public static void AddNoteConnection(int fromNoteId, int toNoteId)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT OR IGNORE INTO note_connections (from_note_id, to_note_id)
                    VALUES ($from, $to);
                ";
                cmd.Parameters.AddWithValue("$from", fromNoteId);
                cmd.Parameters.AddWithValue("$to", toNoteId);
                cmd.ExecuteNonQuery();
            }
        }

        public static void RemoveNoteConnection(int fromNoteId, int toNoteId)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    DELETE FROM note_connections
                    WHERE (from_note_id = $from AND to_note_id = $to)
                       OR (from_note_id = $to AND to_note_id = $from);
                ";
                cmd.Parameters.AddWithValue("$from", fromNoteId);
                cmd.Parameters.AddWithValue("$to", toNoteId);
                cmd.ExecuteNonQuery();
            }
        }

        public static List<NoteConnection> GetNoteConnections()
        {
            var list = new List<NoteConnection>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT from_note_id, to_note_id FROM note_connections;";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new NoteConnection
                        {
                            FromNoteId = reader.GetInt32(0),
                            ToNoteId = reader.GetInt32(1)
                        });
                    }
                }
            }
            return list;
        }

        public static NoteAttachment AddAttachment(int noteId, string sourceFilePath)
        {
            string fileName = Path.GetFileName(sourceFilePath);
            string storedFileName = $"{noteId}_{Guid.NewGuid():N}_{fileName}";
            string storedPath = Path.Combine(AppConfig.AttachmentsDir, storedFileName);
            File.Copy(sourceFilePath, storedPath, overwrite: true);

            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO note_attachments (note_id, file_name, file_path)
                    VALUES ($note_id, $file_name, $file_path);
                    SELECT last_insert_rowid();
                ";
                cmd.Parameters.AddWithValue("$note_id", noteId);
                cmd.Parameters.AddWithValue("$file_name", fileName);
                cmd.Parameters.AddWithValue("$file_path", storedPath);
                int id = Convert.ToInt32(cmd.ExecuteScalar());

                return new NoteAttachment { Id = id, NoteId = noteId, FileName = fileName, FilePath = storedPath, AddedAt = DateTime.Now };
            }
        }

        public static async Task<NoteAttachment> AddAttachmentAsync(int noteId, string sourceFilePath)
        {
            string fileName = Path.GetFileName(sourceFilePath);
            string storedFileName = $"{noteId}_{Guid.NewGuid():N}_{fileName}";
            string storedPath = Path.Combine(AppConfig.AttachmentsDir, storedFileName);

            await Task.Run(() => File.Copy(sourceFilePath, storedPath, overwrite: true));

            string? ocrText = null;
            string ext = Path.GetExtension(sourceFilePath).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif")
            {
                try
                {
                    var ocrRes = await OcrHelper.PerformOcrAsync(storedPath);
                    ocrText = ocrRes.Text;
                }
                catch { }
            }

            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO note_attachments (note_id, file_name, file_path, ocr_text)
                    VALUES ($note_id, $file_name, $file_path, $ocr_text);
                    SELECT last_insert_rowid();
                ";
                cmd.Parameters.AddWithValue("$note_id", noteId);
                cmd.Parameters.AddWithValue("$file_name", fileName);
                cmd.Parameters.AddWithValue("$file_path", storedPath);
                cmd.Parameters.AddWithValue("$ocr_text", (object?)ocrText ?? DBNull.Value);
                int id = Convert.ToInt32(cmd.ExecuteScalar());

                return new NoteAttachment { Id = id, NoteId = noteId, FileName = fileName, FilePath = storedPath, AddedAt = DateTime.Now, OcrText = ocrText };
            }
        }

        public static List<NoteAttachment> GetNoteAttachments(int noteId)
        {
            var list = new List<NoteAttachment>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT id, note_id, file_name, file_path, added_at, ocr_text
                    FROM note_attachments
                    WHERE note_id = $note_id
                    ORDER BY added_at ASC;
                ";
                cmd.Parameters.AddWithValue("$note_id", noteId);
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new NoteAttachment
                        {
                            Id = reader.GetInt32(0),
                            NoteId = reader.GetInt32(1),
                            FileName = reader.GetString(2),
                            FilePath = reader.GetString(3),
                            AddedAt = DateTime.Parse(reader.GetString(4)),
                            OcrText = reader.IsDBNull(5) ? null : reader.GetString(5)
                        });
                    }
                }
            }
            return list;
        }

        public static void DeleteAttachment(int attachmentId)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();

                var selectCmd = conn.CreateCommand();
                selectCmd.CommandText = "SELECT file_path FROM note_attachments WHERE id = $id;";
                selectCmd.Parameters.AddWithValue("$id", attachmentId);
                var filePath = selectCmd.ExecuteScalar() as string;

                var deleteCmd = conn.CreateCommand();
                deleteCmd.CommandText = "DELETE FROM note_attachments WHERE id = $id;";
                deleteCmd.Parameters.AddWithValue("$id", attachmentId);
                deleteCmd.ExecuteNonQuery();

                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    try { File.Delete(filePath); } catch { }
                }
            }
        }

        private sealed class NoteRowReader
        {
            public int OrdId = -1;
            public int OrdTitle = -1;
            public int OrdContent = -1;
            public int OrdPlainText = -1;
            public int OrdImagePath = -1;
            public int OrdOcrText = -1;
            public int OrdColor = -1;
            public int OrdIsPinned = -1;
            public int OrdIsPopped = -1;
            public int OrdX = -1;
            public int OrdY = -1;
            public int OrdW = -1;
            public int OrdH = -1;
            public int OrdCanvasX = -1;
            public int OrdCanvasY = -1;
            public int OrdCategory = -1;
            public int OrdIsFavorite = -1;
            public int OrdIsTemplate = -1;
            public int OrdIsSecure = -1;
            public int OrdClassification = -1;
            public int OrdCreatedAt = -1;
            public int OrdUpdatedAt = -1;

            public NoteRowReader(SqliteDataReader reader)
            {
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    string name = reader.GetName(i);
                    if (string.Equals(name, "id", StringComparison.OrdinalIgnoreCase)) OrdId = i;
                    else if (string.Equals(name, "title", StringComparison.OrdinalIgnoreCase)) OrdTitle = i;
                    else if (string.Equals(name, "content", StringComparison.OrdinalIgnoreCase)) OrdContent = i;
                    else if (string.Equals(name, "plain_text", StringComparison.OrdinalIgnoreCase)) OrdPlainText = i;
                    else if (string.Equals(name, "image_path", StringComparison.OrdinalIgnoreCase)) OrdImagePath = i;
                    else if (string.Equals(name, "ocr_text", StringComparison.OrdinalIgnoreCase)) OrdOcrText = i;
                    else if (string.Equals(name, "color", StringComparison.OrdinalIgnoreCase)) OrdColor = i;
                    else if (string.Equals(name, "is_pinned_desktop", StringComparison.OrdinalIgnoreCase)) OrdIsPinned = i;
                    else if (string.Equals(name, "is_popped_out", StringComparison.OrdinalIgnoreCase)) OrdIsPopped = i;
                    else if (string.Equals(name, "x", StringComparison.OrdinalIgnoreCase)) OrdX = i;
                    else if (string.Equals(name, "y", StringComparison.OrdinalIgnoreCase)) OrdY = i;
                    else if (string.Equals(name, "w", StringComparison.OrdinalIgnoreCase)) OrdW = i;
                    else if (string.Equals(name, "h", StringComparison.OrdinalIgnoreCase)) OrdH = i;
                    else if (string.Equals(name, "canvas_x", StringComparison.OrdinalIgnoreCase)) OrdCanvasX = i;
                    else if (string.Equals(name, "canvas_y", StringComparison.OrdinalIgnoreCase)) OrdCanvasY = i;
                    else if (string.Equals(name, "category", StringComparison.OrdinalIgnoreCase)) OrdCategory = i;
                    else if (string.Equals(name, "is_favorite", StringComparison.OrdinalIgnoreCase)) OrdIsFavorite = i;
                    else if (string.Equals(name, "is_template", StringComparison.OrdinalIgnoreCase)) OrdIsTemplate = i;
                    else if (string.Equals(name, "is_secure", StringComparison.OrdinalIgnoreCase)) OrdIsSecure = i;
                    else if (string.Equals(name, "classification", StringComparison.OrdinalIgnoreCase)) OrdClassification = i;
                    else if (string.Equals(name, "created_at", StringComparison.OrdinalIgnoreCase)) OrdCreatedAt = i;
                    else if (string.Equals(name, "updated_at", StringComparison.OrdinalIgnoreCase)) OrdUpdatedAt = i;
                }
            }

            public Note Read(SqliteDataReader reader)
            {
                return new Note
                {
                    Id = OrdId >= 0 ? reader.GetInt32(OrdId) : 0,
                    Title = OrdTitle >= 0 && !reader.IsDBNull(OrdTitle) ? reader.GetString(OrdTitle) : "",
                    Content = OrdContent >= 0 && !reader.IsDBNull(OrdContent) ? reader.GetString(OrdContent) : "",
                    PlainText = OrdPlainText >= 0 && !reader.IsDBNull(OrdPlainText) ? reader.GetString(OrdPlainText) : "",
                    ImagePath = OrdImagePath >= 0 && !reader.IsDBNull(OrdImagePath) ? reader.GetString(OrdImagePath) : null,
                    OcrText = OrdOcrText >= 0 && !reader.IsDBNull(OrdOcrText) ? reader.GetString(OrdOcrText) : null,
                    Color = OrdColor >= 0 && !reader.IsDBNull(OrdColor) ? reader.GetString(OrdColor) : "yellow",
                    IsPinnedDesktop = OrdIsPinned >= 0 && !reader.IsDBNull(OrdIsPinned) && reader.GetInt32(OrdIsPinned) == 1,
                    IsPoppedOut = OrdIsPopped >= 0 && !reader.IsDBNull(OrdIsPopped) && reader.GetInt32(OrdIsPopped) == 1,
                    X = OrdX >= 0 && !reader.IsDBNull(OrdX) ? reader.GetInt32(OrdX) : null,
                    Y = OrdY >= 0 && !reader.IsDBNull(OrdY) ? reader.GetInt32(OrdY) : null,
                    W = OrdW >= 0 && !reader.IsDBNull(OrdW) ? reader.GetInt32(OrdW) : null,
                    H = OrdH >= 0 && !reader.IsDBNull(OrdH) ? reader.GetInt32(OrdH) : null,
                    CanvasX = OrdCanvasX >= 0 && !reader.IsDBNull(OrdCanvasX) ? Convert.ToDouble(reader.GetValue(OrdCanvasX)) : 50,
                    CanvasY = OrdCanvasY >= 0 && !reader.IsDBNull(OrdCanvasY) ? Convert.ToDouble(reader.GetValue(OrdCanvasY)) : 50,
                    Category = OrdCategory >= 0 && !reader.IsDBNull(OrdCategory) ? reader.GetString(OrdCategory) : "General",
                    IsFavorite = OrdIsFavorite >= 0 && !reader.IsDBNull(OrdIsFavorite) && reader.GetInt32(OrdIsFavorite) == 1,
                    IsTemplate = OrdIsTemplate >= 0 && !reader.IsDBNull(OrdIsTemplate) && reader.GetInt32(OrdIsTemplate) == 1,
                    IsSecure = OrdIsSecure >= 0 && !reader.IsDBNull(OrdIsSecure) && reader.GetInt32(OrdIsSecure) == 1,
                    Classification = OrdClassification >= 0 && !reader.IsDBNull(OrdClassification) ? reader.GetString(OrdClassification) : null,
                    CreatedAt = OrdCreatedAt >= 0 && !reader.IsDBNull(OrdCreatedAt) ? ParseSqliteDateTime(reader.GetString(OrdCreatedAt)) : DateTime.MinValue,
                    UpdatedAt = OrdUpdatedAt >= 0 && !reader.IsDBNull(OrdUpdatedAt) ? ParseSqliteDateTime(reader.GetString(OrdUpdatedAt)) : DateTime.MinValue
                };
            }
        }

        public static DateTime ParseSqliteDateTime(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return DateTime.MinValue;
            if (DateTime.TryParse(raw, out var dt))
            {
                if (dt.Kind == DateTimeKind.Utc) return dt.ToLocalTime();
                if (dt.Kind == DateTimeKind.Unspecified)
                {
                    // SQLite CURRENT_TIMESTAMP is stored in UTC format without timezone offset
                    return DateTime.SpecifyKind(dt, DateTimeKind.Utc).ToLocalTime();
                }
                return dt;
            }
            return DateTime.MinValue;
        }

        public static Dictionary<string, int> GetDailyActivityHeatmap(DateTime startDate, DateTime endDate)
        {
            var map = new Dictionary<string, int>();
            try
            {
                using (var conn = new SqliteConnection(GetConnectionString()))
                {
                    conn.Open();
                    var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT updated_at FROM notes;";
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            if (!reader.IsDBNull(0))
                            {
                                var localDt = ParseSqliteDateTime(reader.GetString(0));
                                if (localDt.Date >= startDate.Date && localDt.Date <= endDate.Date)
                                {
                                    string key = localDt.ToString("yyyy-MM-dd");
                                    map[key] = map.TryGetValue(key, out int count) ? count + 1 : 1;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("GetDailyActivityHeatmap error: " + ex.Message);
            }
            return map;
        }

        public static bool ToggleTaskInNote(int noteId, int lineIndex, bool isChecked)
        {
            try
            {
                var note = GetNote(noteId);
                if (note == null) return false;

                string text = note.PlainText;
                var lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                if (lineIndex >= 0 && lineIndex < lines.Length)
                {
                    string line = lines[lineIndex];
                    if (isChecked)
                    {
                        if (line.Contains("[ ]")) line = line.Replace("[ ]", "[x]");
                        else if (line.Contains("[]")) line = line.Replace("[]", "[x]");
                    }
                    else
                    {
                        if (line.Contains("[x]")) line = line.Replace("[x]", "[ ]");
                        else if (line.Contains("[X]")) line = line.Replace("[X]", "[ ]");
                    }
                    lines[lineIndex] = line;
                    note.PlainText = string.Join(Environment.NewLine, lines);
                    note.Content = note.PlainText;
                    UpdateNote(note);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("ToggleTaskInNote error: " + ex.Message);
            }
            return false;
        }

        private static Note ReadNote(SqliteDataReader reader)
        {
            return new NoteRowReader(reader).Read(reader);
        }

        public static void SetFavorite(int noteId, bool isFavorite)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE notes SET is_favorite = $fav WHERE id = $id;";
                cmd.Parameters.AddWithValue("$fav", isFavorite ? 1 : 0);
                cmd.Parameters.AddWithValue("$id", noteId);
                cmd.ExecuteNonQuery();
            }
        }

        public static void ClearNoteTags(int noteId)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM note_tags WHERE note_id = $noteId;";
                cmd.Parameters.AddWithValue("$noteId", noteId);
                cmd.ExecuteNonQuery();

                cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM tags WHERE id NOT IN (SELECT DISTINCT tag_id FROM note_tags);";
                cmd.ExecuteNonQuery();
            }
        }

        public static int ImportFromMicrosoftStickyNotes()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string plumPath = Path.Combine(localAppData, @"Packages\Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe\LocalState\plum.sqlite");

            if (!File.Exists(plumPath))
            {
                throw new FileNotFoundException("Microsoft Sticky Notes database plum.sqlite not found.", plumPath);
            }

            string tempDb = Path.Combine(Path.GetTempPath(), "plum_temp.sqlite");
            File.Copy(plumPath, tempDb, true);

            try
            {
                if (File.Exists(plumPath + "-wal"))
                    File.Copy(plumPath + "-wal", tempDb + "-wal", true);
                if (File.Exists(plumPath + "-shm"))
                    File.Copy(plumPath + "-shm", tempDb + "-shm", true);
            }
            catch { }

            int importCount = 0;

            using (var conn = new SqliteConnection($"Data Source={tempDb}"))
            {
                conn.Open();

                var probeCmd = conn.CreateCommand();
                probeCmd.CommandText = "PRAGMA table_info(Note);";
                var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var probeReader = probeCmd.ExecuteReader())
                {
                    while (probeReader.Read())
                    {
                        string colName = probeReader.IsDBNull(1) ? "" : probeReader.GetString(1);
                        if (!string.IsNullOrEmpty(colName))
                            existingColumns.Add(colName);
                    }
                }

                if (existingColumns.Count == 0)
                {
                    return 0;
                }

                bool hasColor = existingColumns.Contains("Color");
                bool hasText = existingColumns.Contains("Text");
                bool hasIsDeleted = existingColumns.Contains("IsDeleted");

                if (!hasText) return 0;

                string selectSql = hasColor
                    ? "SELECT Text, Color FROM Note"
                    : "SELECT Text FROM Note";

                if (hasIsDeleted)
                    selectSql += " WHERE IsDeleted = 0 OR IsDeleted IS NULL";

                selectSql += ";";

                var cmd = conn.CreateCommand();
                cmd.CommandText = selectSql;

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        try
                        {
                            string rtfText = reader.IsDBNull(0) ? "" : reader.GetString(0);
                            string colorStr = (hasColor && !reader.IsDBNull(1))
                                ? reader.GetValue(1).ToString() ?? "yellow"
                                : "yellow";

                            if (string.IsNullOrWhiteSpace(rtfText)) continue;

                            rtfText = StripStickyNotesMetadata(rtfText);

                            string xamlContent = ConvertRtfToXaml(rtfText);
                            string plainText = GetPlainTextFromXaml(xamlContent);
                            string title = "";

                            using (var readerStr = new StringReader(plainText))
                            {
                                title = readerStr.ReadLine() ?? "";
                            }
                            if (title.Length > 30) title = title.Substring(0, 30);
                            if (string.IsNullOrWhiteSpace(title)) title = "Imported Note";

                            string color = MapStickyNotesColor(colorStr);

                            CreateNote(title, xamlContent, null, null, color);
                            importCount++;
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Skipping note during import: {ex.Message}");
                        }
                    }
                }
            }

            try
            {
                File.Delete(tempDb);
                if (File.Exists(tempDb + "-wal")) File.Delete(tempDb + "-wal");
                if (File.Exists(tempDb + "-shm")) File.Delete(tempDb + "-shm");
            }
            catch { }

            return importCount;
        }

        private static string StripStickyNotesMetadata(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            text = System.Text.RegularExpressions.Regex.Replace(
                text,
                @"\\(?:id|np|li|wi|ts|bidi|lnspc)=[^\s\\]*\s?",
                "",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            return text.Trim();
        }

        private static string ConvertRtfToXaml(string rtf)
        {
            try
            {
                if (string.IsNullOrEmpty(rtf)) return "";

                if (!rtf.TrimStart().StartsWith("{\\rtf"))
                {
                    var p = new Paragraph(new Run(rtf));
                    var doc = new FlowDocument(p);
                    return SerializeFlowDocumentToXaml(doc);
                }

                var tempDoc = new FlowDocument();
                var range = new TextRange(tempDoc.ContentStart, tempDoc.ContentEnd);
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(rtf)))
                {
                    range.Load(ms, DataFormats.Rtf);
                }

                using (var msOut = new MemoryStream())
                {
                    var rangeOut = new TextRange(tempDoc.ContentStart, tempDoc.ContentEnd);
                    rangeOut.Save(msOut, DataFormats.Xaml);
                    return Encoding.UTF8.GetString(msOut.ToArray());
                }
            }
            catch
            {
                var p = new Paragraph(new Run(rtf));
                var doc = new FlowDocument(p);
                return SerializeFlowDocumentToXaml(doc);
            }
        }

        private static string SerializeFlowDocumentToXaml(FlowDocument doc)
        {
            using (var ms = new MemoryStream())
            {
                var range = new TextRange(doc.ContentStart, doc.ContentEnd);
                range.Save(ms, DataFormats.Xaml);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        private static string GetPlainTextFromXaml(string xaml)
        {
            if (string.IsNullOrEmpty(xaml)) return "";
            try
            {
                string text = System.Text.RegularExpressions.Regex.Replace(xaml, "<[^>]+>", "");
                text = text.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"");
                return text.Trim();
            }
            catch
            {
                return xaml;
            }
        }

        private static string MapStickyNotesColor(string colorStr)
        {
            if (string.IsNullOrEmpty(colorStr)) return "yellow";
            colorStr = colorStr.ToLower();
            if (colorStr.Contains("yellow") || colorStr == "0") return "yellow";
            if (colorStr.Contains("green") || colorStr == "1") return "green";
            if (colorStr.Contains("pink") || colorStr.Contains("red") || colorStr == "2") return "pink";
            if (colorStr.Contains("purple") || colorStr == "3") return "purple";
            if (colorStr.Contains("blue") || colorStr == "4") return "blue";
            if (colorStr.Contains("charcoal") || colorStr.Contains("grey") || colorStr.Contains("gray") || colorStr == "5") return "charcoal";
            return "yellow";
        }

        public static string? GetCategoryColor(string category)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT color_hex FROM category_colors WHERE category = $category;";
                cmd.Parameters.AddWithValue("$category", category);
                return cmd.ExecuteScalar() as string;
            }
        }

        public static void SetCategoryColor(string category, string colorHex)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT OR REPLACE INTO category_colors (category, color_hex)
                    VALUES ($category, $colorHex);
                ";
                cmd.Parameters.AddWithValue("$category", category);
                cmd.Parameters.AddWithValue("$colorHex", colorHex);
                cmd.ExecuteNonQuery();
            }
        }

        public static void ResetCategoryColor(string category)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM category_colors WHERE category = $category;";
                cmd.Parameters.AddWithValue("$category", category);
                cmd.ExecuteNonQuery();
            }
        }

        public static void UpsertSyncMap(int localNoteId, string remoteId, string signature, string? remoteUpdatedAt)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO jeffsnotes_sync_map (local_note_id, remote_id, last_synced_signature, last_synced_remote_updated_at, last_synced_at)
                    VALUES ($local_id, $remote_id, $sig, $remote_updated_at, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                    ON CONFLICT(local_note_id) DO UPDATE SET
                        remote_id = excluded.remote_id,
                        last_synced_signature = excluded.last_synced_signature,
                        last_synced_remote_updated_at = excluded.last_synced_remote_updated_at,
                        last_synced_at = excluded.last_synced_at;
                ";
                cmd.Parameters.AddWithValue("$local_id", localNoteId);
                cmd.Parameters.AddWithValue("$remote_id", remoteId);
                cmd.Parameters.AddWithValue("$sig", (object?)signature ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$remote_updated_at", (object?)remoteUpdatedAt ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
        }

        public static void DeleteSyncMapByLocalId(int localNoteId)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM jeffsnotes_sync_map WHERE local_note_id = $id;";
                cmd.Parameters.AddWithValue("$id", localNoteId);
                cmd.ExecuteNonQuery();
            }
        }

        public static void DeleteSyncMapByRemoteId(string remoteId)
        {
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM jeffsnotes_sync_map WHERE remote_id = $id;";
                cmd.Parameters.AddWithValue("$id", remoteId);
                cmd.ExecuteNonQuery();
            }
        }

        public static Dictionary<string, SyncMapEntry> GetAllSyncMapByRemoteId()
        {
            var map = new Dictionary<string, SyncMapEntry>();
            foreach (var entry in ListSyncMapEntries())
                map[entry.RemoteId] = entry;
            return map;
        }

        public static Dictionary<int, SyncMapEntry> GetAllSyncMapByLocalId()
        {
            var map = new Dictionary<int, SyncMapEntry>();
            foreach (var entry in ListSyncMapEntries())
                map[entry.LocalNoteId] = entry;
            return map;
        }

        public static List<SyncMapEntry> GetOrphanedSyncMapEntries()
        {
            var list = new List<SyncMapEntry>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT m.local_note_id, m.remote_id, m.last_synced_signature, m.last_synced_remote_updated_at
                    FROM jeffsnotes_sync_map m
                    WHERE NOT EXISTS (SELECT 1 FROM notes n WHERE n.id = m.local_note_id);
                ";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new SyncMapEntry
                        {
                            LocalNoteId = reader.GetInt32(0),
                            RemoteId = reader.GetString(1),
                            LastSyncedSignature = reader.IsDBNull(2) ? null : reader.GetString(2),
                            LastSyncedRemoteUpdatedAt = reader.IsDBNull(3) ? null : reader.GetString(3)
                        });
                    }
                }
            }
            return list;
        }

        private static List<SyncMapEntry> ListSyncMapEntries()
        {
            var list = new List<SyncMapEntry>();
            using (var conn = new SqliteConnection(GetConnectionString()))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT local_note_id, remote_id, last_synced_signature, last_synced_remote_updated_at FROM jeffsnotes_sync_map;";
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new SyncMapEntry
                        {
                            LocalNoteId = reader.GetInt32(0),
                            RemoteId = reader.GetString(1),
                            LastSyncedSignature = reader.IsDBNull(2) ? null : reader.GetString(2),
                            LastSyncedRemoteUpdatedAt = reader.IsDBNull(3) ? null : reader.GetString(3)
                        });
                    }
                }
            }
            return list;
        }
    }

    public class SyncMapEntry
    {
        public int LocalNoteId { get; set; }
        public string RemoteId { get; set; } = "";
        public string? LastSyncedSignature { get; set; }
        public string? LastSyncedRemoteUpdatedAt { get; set; }
    }
}
