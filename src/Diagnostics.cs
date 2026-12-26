using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SoundRoute
{
    public enum LogLevel
    {
        Debug = 0,
        Info = 1,
        Warn = 2,
        Error = 3
    }

    public sealed class LogItem
    {
        public DateTime Time { get; set; }
        public LogLevel Level { get; set; }
        public string Category { get; set; }
        public string Message { get; set; }

        public string LevelText
        {
            get
            {
                switch (Level)
                {
                    case LogLevel.Debug: return "DEBUG";
                    case LogLevel.Warn: return "WARN ";
                    case LogLevel.Error: return "ERROR";
                    default: return "INFO ";
                }
            }
        }

        public string Line
        {
            get
            {
                return Time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + LevelText +
                    " [" + Category + "] " + Message;
            }
        }
    }

    /// <summary>
    /// Resilient in-process diagnostics. The ring buffer and file writer are shared by
    /// the UI thread and the short-lived audio worker; logging must never throw into
    /// an audio operation or a paint handler. Essential events are always recorded,
    /// verbose telemetry is gated by Verbose.
    /// </summary>
    public static class AppLog
    {
        private const int RingCapacity = 400;
        private const long RotateBytes = 2L * 1024L * 1024L;
        private static readonly object Sync = new object();
        private static readonly List<LogItem> Ring = new List<LogItem>();
        private static StreamWriter _writer;
        private static string _directory = "";
        private static string _currentFile = "";
        private static volatile bool _verbose;
        private static bool _fileFailureLogged;

        public static bool Verbose
        {
            get { return _verbose; }
            set { _verbose = value; }
        }

        public static string LogDirectory
        {
            get
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(root)) root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(root, "SoundRoute", "logs");
            }
        }

        public static string CurrentFile
        {
            get { lock (Sync) { return _currentFile; } }
        }

        public static void Initialize()
        {
            try
            {
                lock (Sync)
                {
                    _directory = LogDirectory;
                    Directory.CreateDirectory(_directory);
                    string day = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    string path = Path.Combine(_directory, "soundroute-" + day + ".log");
                    try
                    {
                        string[] old = Directory.GetFiles(_directory, "soundroute-*.log");
                        for (int i = 0; i < old.Length; i++)
                        {
                            try
                            {
                                if (File.GetLastWriteTime(old[i]) < DateTime.Now.AddDays(-14)) File.Delete(old[i]);
                            }
                            catch { }
                        }
                    }
                    catch { }
                    if (File.Exists(path) && new FileInfo(path).Length >= RotateBytes)
                    {
                        string previous = Path.Combine(_directory, "soundroute-previous.log");
                        try
                        {
                            if (File.Exists(previous)) File.Delete(previous);
                            File.Move(path, previous);
                        }
                        catch { }
                    }
                    FileStream fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    _writer = new StreamWriter(fs, new UTF8Encoding(false));
                    _writer.AutoFlush = true;
                    _currentFile = path;
                }
            }
            catch
            {
                lock (Sync)
                {
                    _writer = null;
                    _currentFile = "";
                }
            }
        }

        public static void Shutdown()
        {
            lock (Sync)
            {
                if (_writer != null)
                {
                    try { _writer.Flush(); _writer.Dispose(); } catch { }
                    _writer = null;
                }
            }
        }

        public static void Debug(string category, string message) { Write(LogLevel.Debug, category, message); }
        public static void Info(string category, string message) { Write(LogLevel.Info, category, message); }
        public static void Warn(string category, string message) { Write(LogLevel.Warn, category, message); }
        public static void Error(string category, string message) { Write(LogLevel.Error, category, message); }

        public static void Error(string category, string message, Exception ex)
        {
            Write(LogLevel.Error, category, message + (ex == null ? "" : " | " + Describe(ex)));
        }

        public static string Describe(Exception ex)
        {
            if (ex == null) return "";
            string text = ex.GetType().Name + ": " + ex.Message;
            if (ex is System.Runtime.InteropServices.COMException)
            {
                try { text += " (HRESULT=0x" + ((System.Runtime.InteropServices.COMException)ex).ErrorCode.ToString("X8") + ")"; } catch { }
            }
            if (ex.InnerException != null)
            {
                string inner = Describe(ex.InnerException);
                text += " <- " + (inner.Length > 320 ? inner.Substring(0, 320) + "…" : inner);
            }
            if (!string.IsNullOrEmpty(ex.StackTrace))
            {
                string frames = ex.StackTrace.Replace("\r", "").Replace("\n", " ; ");
                text += " @ " + (frames.Length > 720 ? frames.Substring(0, 720) + "…" : frames);
            }
            return text.Replace("\r", " ").Replace("\n", " ");
        }

        public static string HResult(int hr)
        {
            return "0x" + hr.ToString("X8", CultureInfo.InvariantCulture);
        }

        private static void Write(LogLevel level, string category, string message)
        {
            if (level == LogLevel.Debug && !_verbose) return;
            try
            {
                LogItem item = new LogItem();
                item.Time = DateTime.Now;
                item.Level = level;
                item.Category = string.IsNullOrEmpty(category) ? "应用" : category;
                item.Message = (message ?? "").Replace("\r", " ").Replace("\n", " ");
                lock (Sync)
                {
                    Ring.Add(item);
                    if (Ring.Count > RingCapacity) Ring.RemoveRange(0, Ring.Count - RingCapacity);
                    if (_writer != null)
                    {
                        try { _writer.WriteLine(item.Line); }
                        catch (Exception ex)
                        {
                            // Keep the session usable if a log viewer locks or deletes the file.
                            if (!_fileFailureLogged)
                            {
                                _fileFailureLogged = true;
                                try
                                {
                                    _writer.Dispose();
                                }
                                catch { }
                                _writer = null;
                                Ring.Add(new LogItem { Time = DateTime.Now, Level = LogLevel.Warn, Category = "日志", Message = "日志文件写入中断：" + Describe(ex) });
                            }
                        }
                    }
                }
            }
            catch { }
        }

        public static LogItem[] Snapshot()
        {
            lock (Sync) { return Ring.ToArray(); }
        }
    }
}
