using System;
using System.IO;

namespace StickyNotes__
{
    /// <summary>Tiny file logger so failures leave a trace instead of vanishing into empty catch blocks.</summary>
    public static class AppLog
    {
        private static readonly object Gate = new();
        private static string LogPath => Path.Combine(AppConfig.AppDir, "logs", "app.log");

        public static void Error(Exception ex, string context = "")
        {
            try
            {
                lock (Gate)
                {
                    string path = LogPath;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);

                    // Keep the log from growing without bound.
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > 512 * 1024)
                        File.Move(path, path + ".old", overwrite: true);

                    File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}\n{ex}\n\n");
                }
            }
            catch
            {
                // Logging must never throw.
            }
        }

        public static string LogFilePath => LogPath;
    }
}
