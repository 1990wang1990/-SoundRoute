using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SoundRoute
{
    /// <summary>
    /// The verified staged executable handles replacement after the old process exits.
    /// The old file is kept as SoundRoute.exe.update-backup beside the installed exe.
    /// </summary>
    public static class UpdateInstaller
    {
        public const string ApplySwitch = "--apply-update";
        public const string BackupSuffix = ".update-backup";

        public static string BuildApplyArguments(string targetPath, int parentPid, bool startMinimized)
        {
            if (string.IsNullOrEmpty(targetPath)) throw new ArgumentException("targetPath");
            return ApplySwitch + " --parent " + parentPid.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " --target \"" + targetPath.Replace("\"", "") + "\"" + (startMinimized ? " --minimized" : "");
        }

        /// <summary>Returns true only for helper mode; the exit code is then set by this method.</summary>
        public static bool TryApplyMode(string[] args, out int exitCode)
        {
            exitCode = 0;
            bool apply = false;
            if (args != null)
                for (int i = 0; i < args.Length; i++)
                    if (string.Equals(args[i], ApplySwitch, StringComparison.OrdinalIgnoreCase)) { apply = true; break; }
            if (!apply) return false;
            int parent = 0;
            string target = "";
            bool minimized = false;
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--parent", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        Int32.TryParse(args[++i], out parent);
                    else if (string.Equals(args[i], "--target", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        target = args[++i];
                    else if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase)) minimized = true;
                }
                string validation;
                if (!ValidateApplyTarget(target, out validation)) { AppLog.Error("更新", "自更新助手拒绝目标：" + validation); exitCode = 8; return true; }
                if (parent > 0 && parent != Process.GetCurrentProcess().Id)
                {
                    AppLog.Info("更新", "等待旧进程退出，pid=" + parent + "。");
                    try
                    {
                        using (Process old = Process.GetProcessById(parent))
                            if (!old.WaitForExit(20000)) { AppLog.Error("更新", "等待旧进程退出超时，已中止更新，原程序未被替换。"); exitCode = 9; return true; }
                    }
                    catch (ArgumentException) { /* already exited */ }
                }
                string error;
                string backup;
                AppLog.Info("更新", "自更新助手开始替换：" + target + " ← " + Process.GetCurrentProcess().MainModule.FileName);
                if (!ApplyStagedFile(Process.GetCurrentProcess().MainModule.FileName, target, out backup, out error))
                {
                    AppLog.Error("更新", "替换失败：" + error);
                    exitCode = 10;
                    return true;
                }
                AppLog.Info("更新", "替换成功，旧版本备份：" + backup + "。正在重启。");
                ProcessStartInfo psi = new ProcessStartInfo(target, minimized ? "--minimized" : "");
                psi.WorkingDirectory = Path.GetDirectoryName(target);
                psi.UseShellExecute = false;
                Process.Start(psi);
                exitCode = 0;
            }
            catch (Exception ex)
            {
                AppLog.Error("更新", "自更新助手异常", ex);
                exitCode = 11;
            }
            return true;
        }

        private static bool ValidateApplyTarget(string target, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(target)) { error = "缺少目标路径"; return false; }
            string full;
            try { full = Path.GetFullPath(target); } catch { error = "目标路径无效"; return false; }
            if (!string.Equals(Path.GetFileName(full), "SoundRoute.exe", StringComparison.OrdinalIgnoreCase)) { error = "目标文件名必须是 SoundRoute.exe"; return false; }
            if (!File.Exists(full)) { error = "目标程序不存在"; return false; }
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(win) && full.StartsWith(Path.GetFullPath(win).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) { error = "拒绝替换 Windows 目录中的文件"; return false; }
            return true;
        }

        /// <summary>
        /// Copy source to a sibling temp file, atomically replace target and keep a
        /// backup. Exposed for automated tests and for the verified helper process.
        /// </summary>
        public static bool ApplyStagedFile(string sourcePath, string targetPath, out string backupPath, out string error)
        {
            backupPath = targetPath + BackupSuffix;
            error = "";
            string temp = targetPath + ".update-new";
            try
            {
                if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) { error = "临时更新文件不存在。"; return false; }
                if (string.IsNullOrEmpty(targetPath) || !File.Exists(targetPath)) { error = "当前程序文件不存在。"; return false; }
                string source = Path.GetFullPath(sourcePath);
                string target = Path.GetFullPath(targetPath);
                if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) { error = "临时更新文件与目标相同。"; return false; }
                File.Copy(source, temp, true);
                if (File.Exists(backupPath)) File.Delete(backupPath);
                File.Replace(temp, target, backupPath, true);
                if (!File.Exists(backupPath)) throw new IOException("替换后未找到备份文件。");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                // File.Replace is atomic: on failure the old target remains. Restore
                // from backup only if the target itself unexpectedly disappeared.
                try { if (!File.Exists(targetPath) && File.Exists(backupPath)) File.Copy(backupPath, targetPath, true); } catch { }
                return false;
            }
        }
    }
}
