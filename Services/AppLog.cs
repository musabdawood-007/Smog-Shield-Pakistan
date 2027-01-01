using System;
using System.IO;

namespace SmogShield_Pakistan.Services
{
    /// <summary>
    /// Append-only diagnostic log. Failures on important paths are written here instead of
    /// being swallowed by an empty catch block, so problems stay visible during evaluation.
    /// </summary>
    public static class AppLog
    {
        private static readonly string LogDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SmogShield", "logs");

        private static readonly object Gate = new();

        /// <summary>Path of the log file (shown to the user when something fails).</summary>
        public static string LogFile => Path.Combine(LogDirectory, "errors.log");

        /// <summary>Records a failure with its context and exception. Never throws.</summary>
        public static void Warn(string context, Exception? exception = null)
        {
            try
            {
                string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {context}";
                if (exception is not null)
                    line += $" | {exception.GetType().Name}: {exception.Message}";

                Directory.CreateDirectory(LogDirectory);
                lock (Gate)
                    File.AppendAllText(LogFile, line + Environment.NewLine);

                System.Diagnostics.Debug.WriteLine("[SmogShield] " + line);
            }
            catch
            {
                // Logging must never take the application down.
            }
        }
    }
}
