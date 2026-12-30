using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace StickyNotes__
{
    public class OneDriveLocationInfo
    {
        public string Path { get; set; } = "";
        public string Name { get; set; } = "OneDrive";
        public bool IsDoDOrGov { get; set; }
        public string DisplayLabel => IsDoDOrGov ? $"🛡️ {Name} (DoD/Gov)" : $"☁️ {Name}";
    }

    public static class OneDriveSyncHelper
    {
        public static List<OneDriveLocationInfo> DetectOneDriveLocations()
        {
            var results = new List<OneDriveLocationInfo>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddIfValid(string? path, string nameHint)
            {
                if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path) && seenPaths.Add(Path.GetFullPath(path)))
                {
                    bool isDod = path.Contains("DoD", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("Defense", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("Army", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("Navy", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("Air Force", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("Government", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains(".mil", StringComparison.OrdinalIgnoreCase);

                    results.Add(new OneDriveLocationInfo
                    {
                        Path = Path.GetFullPath(path),
                        Name = nameHint,
                        IsDoDOrGov = isDod
                    });
                }
            }

            AddIfValid(Environment.GetEnvironmentVariable("OneDriveCommercial"), "OneDrive (Commercial/Gov)");
            AddIfValid(Environment.GetEnvironmentVariable("OneDrive"), "OneDrive");
            AddIfValid(Environment.GetEnvironmentVariable("OneDriveConsumer"), "OneDrive (Personal)");

            try
            {
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (Directory.Exists(userProfile))
                {
                    foreach (var dir in Directory.GetDirectories(userProfile, "OneDrive*"))
                    {
                        string dirName = Path.GetFileName(dir);
                        AddIfValid(dir, dirName);
                    }
                }
            }
            catch { }

            return results;
        }

        public static (int exportedNotes, int copiedAttachments, string targetDir) SyncToOneDriveVault(string oneDriveRoot)
        {
            string vaultDir = Path.Combine(oneDriveRoot, "StickyNotes");
            string notesDir = Path.Combine(vaultDir, "Notes");
            string attachDir = Path.Combine(vaultDir, "Attachments");
            string backupDir = Path.Combine(vaultDir, "Database_Backup");

            Directory.CreateDirectory(notesDir);
            Directory.CreateDirectory(attachDir);
            Directory.CreateDirectory(backupDir);

            // 1. Copy database snapshot
            try
            {
                string dbBackupPath = Path.Combine(backupDir, "notes_mirror.db");
                if (File.Exists(AppConfig.DbPath))
                {
                    File.Copy(AppConfig.DbPath, dbBackupPath, true);
                }
            }
            catch { }

            // 2. Export each note as standard Markdown with frontmatter
            var allNotes = DatabaseHelper.ListNotes(includeContent: true);
            var tagsMap = DatabaseHelper.GetAllNoteTagsMap();
            var attachmentsMap = DatabaseHelper.GetAllNoteAttachmentsMap();

            int exportedNotes = 0;
            int copiedAttachments = 0;

            foreach (var note in allNotes)
            {
                if (note.IsSecure) continue; // Do not export password-protected notes to plain markdown

                string fileName = SanitizeFileName($"{note.Id:D4}_{note.Title}");
                if (fileName.Length > 60) fileName = fileName.Substring(0, 57) + "...";
                fileName += ".md";

                string targetNotePath = Path.Combine(notesDir, fileName);

                var sb = new StringBuilder();
                sb.AppendLine("---");
                sb.AppendLine($"id: {note.Id}");
                sb.AppendLine($"title: \"{EscapeYaml(note.Title)}\"");
                sb.AppendLine($"category: \"{EscapeYaml(note.Category)}\"");
                if (!string.IsNullOrEmpty(note.Classification))
                {
                    sb.AppendLine($"classification: \"{EscapeYaml(note.Classification)}\"");
                }
                sb.AppendLine($"is_favorite: {note.IsFavorite.ToString().ToLower()}");
                sb.AppendLine($"created_at: {note.CreatedAt:yyyy-MM-ddTHH:mm:ss}");
                sb.AppendLine($"updated_at: {note.UpdatedAt:yyyy-MM-ddTHH:mm:ss}");

                if (tagsMap.TryGetValue(note.Id, out var tags) && tags.Count > 0)
                {
                    sb.AppendLine("tags:");
                    foreach (var tag in tags)
                        sb.AppendLine($"  - \"{EscapeYaml(tag)}\"");
                }
                sb.AppendLine("---");
                sb.AppendLine();

                if (!string.IsNullOrEmpty(note.Classification))
                {
                    sb.AppendLine($"**CLASSIFICATION: {note.Classification}**\n");
                }

                sb.AppendLine(note.PlainText);

                // nosemgrep: csharp.lang.security.filesystem.unsafe-path-combine.unsafe-path-combine -- file name is passed through SanitizeFileName
                File.WriteAllText(targetNotePath, sb.ToString(), Encoding.UTF8);
                exportedNotes++;

                // Attachments
                if (attachmentsMap.TryGetValue(note.Id, out var attachments))
                {
                    foreach (var att in attachments)
                    {
                        if (File.Exists(att.FilePath))
                        {
                            string targetAttPath = Path.Combine(attachDir, Path.GetFileName(att.FilePath));
                            try
                            {
                                if (!File.Exists(targetAttPath))
                                {
                                    File.Copy(att.FilePath, targetAttPath, true);
                                    copiedAttachments++;
                                }
                            }
                            catch { }
                        }
                    }
                }
            }

            return (exportedNotes, copiedAttachments, vaultDir);
        }

        private static string EscapeYaml(string? input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            return input.Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", "");
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return string.IsNullOrWhiteSpace(name) ? "Note" : name.Trim();
        }
    }
}
