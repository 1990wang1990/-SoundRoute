using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SoundRoute
{
    internal enum UpdateUiPhase { Disabled, Idle, Checking, UpToDate, Available, Downloading, Ready, Error, Installing }

    public sealed partial class MainForm
    {
        private UpdateClient _updateClient;
        private System.Windows.Forms.Timer _updateTimer;
        private UpdateUiPhase _updatePhase = UpdateUiPhase.Disabled;
        private UpdateCheckResult _updateLastCheck;
        private UpdatePackage _updateReady;
        private bool _updateBusy;
        private string _updateMessage = "";
        private string _updateDetail = "";
        private long _updateLastAttemptMs;
        private int _updateProgress;

        private void InitializeUpdates()
        {
            _updateReady = null;
            _updateLastCheck = null;
            _updateBusy = false;
            _updateMessage = "此构建未启用自动更新（缺少更新源或签名指纹）。";
            _updateDetail = "本地开发构建不会访问网络。正式发行构建由 GitHub Actions 注入 HTTPS 更新源与代码签名证书指纹。";
            _updatePhase = UpdateUiPhase.Disabled;
            string feed = UpdateBuildInfo.FeedUrl ?? "";
            string pin = UpdateBuildInfo.SignerSha256 ?? "";
            if (feed.Length > 0 || pin.Length > 0)
            {
                try
                {
                    _updateClient = new UpdateClient(UpdateBuildInfo.ProductVersion, feed, pin, new HttpsUpdateTransport());
                    _updatePhase = UpdateUiPhase.Idle;
                    _updateMessage = "尚未检查更新。";
                    _updateDetail = "更新来自官方 GitHub Releases；清单、大小、SHA-256、Authenticode 与证书指纹全部通过后才会进入待安装状态。";
                }
                catch (Exception ex)
                {
                    _updateClient = null;
                    _updatePhase = UpdateUiPhase.Error;
                    _updateMessage = "自动更新配置无效，更新功能已禁用。";
                    _updateDetail = ex.Message;
                    AppLog.Error("更新", "自动更新配置无效", ex);
                }
            }
            _updateTimer = new System.Windows.Forms.Timer();
            _updateTimer.Interval = 5000;
            _updateTimer.Tick += delegate { OnUpdateTimerTick(); };
            _updateTimer.Start();
            RefreshUpdatePresentation();
        }

        private void OnUpdateTimerTick()
        {
            if (_cleanedUp || IsDisposed || _updateClient == null || _updateBusy || !_settings.AutoUpdate) return;
            long now = _clock.ElapsedMilliseconds;
            if (_updateLastAttemptMs == 0 || now - _updateLastAttemptMs >= 24L * 60L * 60L * 1000L)
                CheckForUpdates(false);
        }

        internal string UpdateVersion { get { return UpdateBuildInfo.ProductVersion; } }
        internal bool UpdateConfigured { get { return _updateClient != null; } }
        internal bool UpdateCanCheck { get { return _updateClient != null && !_updateBusy && _updatePhase != UpdateUiPhase.Installing; } }
        internal bool UpdateCanDownload { get { return _updatePhase == UpdateUiPhase.Available && !_updateBusy && _updateLastCheck != null && _updateLastCheck.Available; } }
        internal bool UpdateCanInstall { get { return _updatePhase == UpdateUiPhase.Ready && !_updateBusy && _updateReady != null && File.Exists(_updateReady.FilePath); } }
        internal bool UpdateBusy { get { return _updateBusy; } }
        internal string UpdateMessage { get { return _updateMessage ?? ""; } }
        internal string UpdateDetail { get { return _updateDetail ?? ""; } }
        internal int UpdateProgress { get { return _updateProgress; } }
        internal string UpdateFeedUrl { get { return _updateClient != null ? (UpdateBuildInfo.FeedUrl ?? "") : ""; } }
        internal string UpdateReleasesUrl { get { return UpdateBuildInfo.ReleasesPageUrl ?? ""; } }
        internal string UpdateSignerPin { get { return UpdateBuildInfo.SignerSha256 ?? ""; } }
        internal bool UpdateAutoEnabled { get { return _settings.AutoUpdate; } }
        internal string UpdatePhaseKey
        {
            get
            {
                switch (_updatePhase)
                {
                    case UpdateUiPhase.Idle: return "idle";
                    case UpdateUiPhase.Checking: return "checking";
                    case UpdateUiPhase.UpToDate: return "up-to-date";
                    case UpdateUiPhase.Available: return "available";
                    case UpdateUiPhase.Downloading: return "downloading";
                    case UpdateUiPhase.Ready: return "ready";
                    case UpdateUiPhase.Error: return "error";
                    case UpdateUiPhase.Installing: return "installing";
                    default: return "disabled";
                }
            }
        }

        internal void CheckForUpdates(bool manual)
        {
            if (_cleanedUp || IsDisposed) return;
            if (_updateClient == null)
            {
                _updateMessage = "此构建未启用自动更新。";
                RefreshUpdatePresentation();
                if (manual) ShowToast(false, "此构建没有配置更新源与签名指纹。");
                return;
            }
            if (_updateBusy)
            {
                if (manual) ShowToast(false, "已有更新任务正在进行，请稍候。");
                return;
            }
            if (!manual && !_settings.AutoUpdate) return;
            _updateBusy = true;
            _updatePhase = UpdateUiPhase.Checking;
            _updateMessage = manual ? "正在检查更新…" : "正在后台检查更新…";
            _updateDetail = "正在连接 GitHub Releases 并校验更新清单。";
            _updateLastAttemptMs = _clock.ElapsedMilliseconds;
            _updateProgress = 0;
            AppLog.Info("更新", "检查更新 | 当前版本=" + UpdateBuildInfo.ProductVersion + " | 手动=" + (manual ? "是" : "否"));
            RefreshUpdatePresentation();
            Task<UpdateCheckResult> task = Task.Run(delegate { return _updateClient.CheckForUpdate(); });
            task.ContinueWith(delegate(Task<UpdateCheckResult> t)
            {
                UpdateCheckResult result;
                if (t.IsCanceled) result = new UpdateCheckResult { Status = UpdateCheckStatus.Error, Message = "更新检查已取消。" };
                else if (t.IsFaulted) result = new UpdateCheckResult { Status = UpdateCheckStatus.Error, Message = t.Exception != null && t.Exception.GetBaseException() != null ? t.Exception.GetBaseException().Message : "更新检查异常。" };
                else result = t.Result ?? new UpdateCheckResult { Status = UpdateCheckStatus.Error, Message = "更新检查没有返回结果。" };
                try
                {
                    if (!IsDisposed && !_cleanedUp && IsHandleCreated)
                        BeginInvoke(new MethodInvoker(delegate { FinishUpdateCheck(result, manual); }));
                }
                catch { }
            });
        }

        private void FinishUpdateCheck(UpdateCheckResult result, bool manual)
        {
            if (_cleanedUp || IsDisposed) return;
            _updateBusy = false;
            _updateLastCheck = result;
            _updatePhase = result.Status == UpdateCheckStatus.Available ? UpdateUiPhase.Available
                : result.Status == UpdateCheckStatus.UpToDate ? UpdateUiPhase.UpToDate
                : result.Status == UpdateCheckStatus.Disabled ? UpdateUiPhase.Disabled : UpdateUiPhase.Error;
            _updateMessage = result.Message ?? "";
            if (_updatePhase == UpdateUiPhase.Available)
            {
                _updateMessage = "发现新版本 v" + result.Manifest.Version + "（当前 v" + UpdateBuildInfo.ProductVersion + "）。";
                _updateDetail = "更新说明：" + (string.IsNullOrEmpty(result.Manifest.Notes) ? "本次发行未提供说明。" : result.Manifest.Notes);
                AppLog.Info("更新", "发现新版本 v" + result.Manifest.Version + " | 大小=" + result.Manifest.Size.ToString(CultureInfo.InvariantCulture) + " 字节 | SHA-256=" + result.Manifest.Sha256);
                RefreshUpdatePresentation();
                if (_settings.AutoUpdate)
                {
                    StartUpdateDownload(manual);
                    return;
                }
                if (manual) ShowToast(true, "发现新版本 v" + result.Manifest.Version + "，可在设置中心下载。");
                else if (!Visible && _settings.ShowNotifications) ShowBalloon("声路发现新版本", "v" + result.Manifest.Version + " 已发布，可在设置中心下载并验证。", 3200);
                return;
            }
            if (_updatePhase == UpdateUiPhase.UpToDate)
            {
                _updateDetail = "自动检查周期为每 24 小时一次；也可以随时手动检查。";
                AppLog.Info("更新", "已是最新版本 v" + UpdateBuildInfo.ProductVersion + "。");
                if (manual) ShowToast(true, "当前已是最新版本。");
            }
            else if (_updatePhase == UpdateUiPhase.Error)
            {
                _updateDetail = "请检查网络连接与 GitHub Releases 是否可用。更新检查失败不会影响音频功能，也不会自动下载未验证内容。";
                AppLog.Warn("更新", "检查更新失败：" + _updateMessage);
                if (manual) ShowToast(false, "检查更新失败：" + _updateMessage);
            }
            RefreshUpdatePresentation();
        }

        internal void StartUpdateDownload(bool manual)
        {
            if (_cleanedUp || IsDisposed) return;
            if (_updateBusy)
            {
                if (manual) ShowToast(false, "已有更新任务正在进行，请稍候。");
                return;
            }
            if (_updateLastCheck == null || !_updateLastCheck.Available)
            {
                if (manual) ShowToast(false, "请先检查更新。");
                return;
            }
            UpdateManifest manifest = _updateLastCheck.Manifest;
            _updateBusy = true;
            _updatePhase = UpdateUiPhase.Downloading;
            _updateProgress = 0;
            _updateMessage = "正在下载并验证 v" + manifest.Version + "…";
            _updateDetail = "下载完成后依次核对大小、SHA-256、Authenticode 签名和发布证书指纹。";
            AppLog.Info("更新", "开始下载更新 v" + manifest.Version + " | 来源=" + manifest.DownloadUrl);
            RefreshUpdatePresentation();
            Task<UpdatePackage> task = Task.Run(delegate
            {
                return _updateClient.DownloadAndStage(manifest, UpdatePaths.StagingRoot, delegate(int p) { _updateProgress = p; });
            });
            task.ContinueWith(delegate(Task<UpdatePackage> t)
            {
                try
                {
                    if (!IsDisposed && !_cleanedUp && IsHandleCreated)
                        BeginInvoke(new MethodInvoker(delegate { FinishUpdateDownload(t, manual); }));
                }
                catch { }
            });
        }

        private void FinishUpdateDownload(Task<UpdatePackage> task, bool manual)
        {
            if (_cleanedUp || IsDisposed) return;
            _updateBusy = false;
            if (!task.IsFaulted && !task.IsCanceled && task.Result != null)
            {
                _updateReady = task.Result;
                _updateProgress = 100;
                _updatePhase = UpdateUiPhase.Ready;
                _updateMessage = "v" + _updateReady.Manifest.Version + " 已下载并通过签名校验，可以安装。";
                _updateDetail = "安装会在退出后原子替换程序并保留 .update-backup 备份；不会修改音频设备、收藏、场景或快捷键设置。";
                AppLog.Info("更新", "更新包已就绪 | v" + _updateReady.Manifest.Version + " | 路径=" + _updateReady.FilePath + " | SHA-256=" + _updateReady.Sha256);
                if (_settings.ShowNotifications) ShowBalloon("声路更新已就绪", "v" + _updateReady.Manifest.Version + " 已通过签名验证，打开设置中心即可重启安装。", 3600);
                if (manual) ShowToast(true, "更新 v" + _updateReady.Manifest.Version + " 已通过验证，可重启安装。");
            }
            else
            {
                Exception ex = task.Exception != null ? task.Exception.GetBaseException() : null;
                _updateReady = null;
                _updatePhase = UpdateUiPhase.Error;
                _updateMessage = "更新下载或校验失败，未安装任何内容。";
                _updateDetail = (task.IsCanceled ? "下载已取消。" : (ex != null ? ex.Message : "未返回更新包。")) + "\r\n原程序与设置保持不变；可重新检查更新。";
                AppLog.Warn("更新", "下载或校验失败：" + _updateDetail);
                if (manual) ShowToast(false, "更新验证失败：" + (ex != null ? ex.Message : "下载已取消"));
            }
            RefreshUpdatePresentation();
        }

        internal void OnUpdateSettingsChanged()
        {
            if (_updateClient != null && _settings.AutoUpdate)
            {
                // Enabling automatic updates takes effect promptly. Do not interrupt
                // an in-flight check/download or a verified package awaiting restart.
                if (!_updateBusy && _updatePhase != UpdateUiPhase.Ready)
                {
                    _updateLastAttemptMs = 0;
                    if (_clock.ElapsedMilliseconds > 1500) CheckForUpdates(false);
                }
            }
            RefreshUpdatePresentation();
        }

        private void RefreshUpdatePresentation()
        {
            if (_cleanedUp || IsDisposed) return;
            if (_miUpdate != null)
            {
                string text = "检查更新";
                bool enabled = true;
                switch (_updatePhase)
                {
                    case UpdateUiPhase.Disabled: text = "自动更新（此构建未启用）"; break;
                    case UpdateUiPhase.Checking: text = "正在检查更新…"; enabled = false; break;
                    case UpdateUiPhase.Downloading: text = "正在下载并验证更新…"; enabled = false; break;
                    case UpdateUiPhase.Available: text = "下载更新 v" + (_updateLastCheck != null && _updateLastCheck.Manifest != null ? _updateLastCheck.Manifest.Version : ""); break;
                    case UpdateUiPhase.Ready: text = "重启并安装更新 v" + (_updateReady != null && _updateReady.Manifest != null ? _updateReady.Manifest.Version : ""); break;
                    case UpdateUiPhase.UpToDate: text = "已是最新版本"; break;
                    case UpdateUiPhase.Error: text = "更新检查失败（点击重试）"; break;
                    case UpdateUiPhase.Installing: text = "正在准备重启安装…"; enabled = false; break;
                }
                _miUpdate.Text = text;
                _miUpdate.Enabled = enabled;
            }
            try { InvalidateDynamicAll(); } catch { }
        }

        private void HandleUpdateMenuClick()
        {
            if (_updatePhase == UpdateUiPhase.Available) { StartUpdateDownload(true); return; }
            if (_updatePhase == UpdateUiPhase.Ready)
            {
                string error;
                if (!InstallUpdateFromUi(out error) && !string.IsNullOrEmpty(error)) ShowToast(false, error);
                return;
            }
            if (_updateClient == null) { ShowSettingsCenter(); return; }
            CheckForUpdates(true);
        }

        internal void CheckUpdatesFromUi() { CheckForUpdates(true); }
        internal void DownloadUpdateFromUi() { StartUpdateDownload(true); }

        /// <summary>
        /// Only an explicit confirmation starts installation. The verified helper
        /// waits for this process to exit, then replaces the exe and relaunches it.
        /// </summary>
        internal bool InstallUpdateFromUi(out string error)
        {
            error = "";
            if (!UpdateCanInstall)
            {
                error = _updateBusy ? "更新任务正在进行，请稍候。" : "没有已通过验证的待安装更新，请先下载。";
                return false;
            }
            UpdatePackage package = _updateReady;
            DialogResult answer = MessageBox.Show(this,
                "声路 v" + package.Manifest.Version + " 已下载并通过数字签名校验。\r\n\r\n" +
                "现在退出声路、替换程序并重新启动吗？\r\n" +
                "旧版本会保留为同目录的 SoundRoute.exe.update-backup。\r\n" +
                "正在进行的音频调用结束后再继续更稳妥。",
                "安装声路更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return false;
            try
            {
                string target = Path.GetFullPath(Application.ExecutablePath);
                if (!File.Exists(target)) throw new FileNotFoundException("找不到当前程序文件。", target);
                bool minimized = !Visible || WindowState == FormWindowState.Minimized;
                ProcessStartInfo psi = new ProcessStartInfo(package.FilePath, UpdateInstaller.BuildApplyArguments(target, Process.GetCurrentProcess().Id, minimized));
                psi.WorkingDirectory = Path.GetDirectoryName(package.FilePath);
                psi.UseShellExecute = false;
                Process helper = Process.Start(psi);
                if (helper == null) throw new InvalidOperationException("无法启动更新助手进程。");
                _updateBusy = true;
                _updatePhase = UpdateUiPhase.Installing;
                _updateMessage = "正在退出并安装 v" + package.Manifest.Version + "…";
                _updateDetail = "更新助手会在旧进程退出后替换程序并重启声路。";
                AppLog.Info("更新", "用户确认安装 v" + package.Manifest.Version + " | 助手pid=" + helper.Id + " | 目标=" + target);
                RefreshUpdatePresentation();
                if (_settingsCenter != null && !_settingsCenter.IsDisposed) _settingsCenter.Close();
                BeginInvoke(new MethodInvoker(delegate { _reallyExit = true; Close(); }));
                return true;
            }
            catch (Exception ex)
            {
                error = "无法启动更新助手：" + ex.Message;
                AppLog.Error("更新", "启动自更新助手失败", ex);
                _updateBusy = false;
                _updatePhase = UpdateUiPhase.Ready;
                RefreshUpdatePresentation();
                return false;
            }
        }

        private string UpdateAutomationJson()
        {
            string available = _updateLastCheck != null && _updateLastCheck.Manifest != null ? _updateLastCheck.Manifest.Version : null;
            string ready = _updateReady != null && _updateReady.Manifest != null ? _updateReady.Manifest.Version : null;
            StringBuilder js = new StringBuilder();
            js.Append("{\"configured\":").Append(_updateClient != null ? "true" : "false");
            js.Append(",\"automatic\":").Append(_settings.AutoUpdate ? "true" : "false");
            js.Append(",\"currentVersion\":\"").Append(CommandLine.JsonEscape(UpdateBuildInfo.ProductVersion)).Append("\"");
            js.Append(",\"state\":\"").Append(UpdatePhaseKey).Append("\"");
            js.Append(",\"availableVersion\":").Append(available == null ? "null" : "\"" + CommandLine.JsonEscape(available) + "\"");
            js.Append(",\"readyVersion\":").Append(ready == null ? "null" : "\"" + CommandLine.JsonEscape(ready) + "\"");
            js.Append(",\"progress\":").Append(_updateProgress.ToString(CultureInfo.InvariantCulture));
            js.Append(",\"message\":\"").Append(CommandLine.JsonEscape(_updateMessage)).Append("\"");
            js.Append(",\"detail\":\"").Append(CommandLine.JsonEscape(_updateDetail)).Append("\"}");
            return js.ToString();
        }

        private void AutomationUpdate(CommandRequest req, Action<CommandReply> done, string[] args)
        {
            string action = args != null && args.Length > 0 ? args[0].ToLowerInvariant() : "status";
            if (action == "status")
            {
                string plain = "自动更新：" + (_updateClient != null ? (_settings.AutoUpdate ? "已开启" : "仅手动") : "此构建未启用") + "\r\n状态：" + _updateMessage + "\r\n详情：" + _updateDetail;
                FinishAutomation(req, done, true, 0, "更新状态", UpdateAutomationJson(), plain);
                return;
            }
            if (action == "check")
            {
                if (_updateClient == null) { FinishAutomation(req, done, false, 3, "此构建未配置更新源与签名指纹。", null, null); return; }
                if (_updateBusy) { FinishAutomation(req, done, false, 3, "已有更新任务正在进行。", null, null); return; }
                CheckForUpdates(true);
                FinishAutomation(req, done, true, 0, "已开始检查更新，请稍后用 update status 查看结果。", "{\"started\":true}", "已开始检查更新，请稍后用 update status 查看结果。");
                return;
            }
            if (action == "download")
            {
                if (_updateBusy) { FinishAutomation(req, done, false, 3, "已有更新任务正在进行。", null, null); return; }
                if (!UpdateCanDownload) { FinishAutomation(req, done, false, 3, "当前没有可下载的新版本，请先运行 update check 并等待检查完成。", null, null); return; }
                StartUpdateDownload(true);
                FinishAutomation(req, done, true, 0, "已开始下载并验证更新，请稍后用 update status 查看结果。", "{\"started\":true}", "已开始下载并验证更新，请稍后用 update status 查看结果。");
                return;
            }
            FinishAutomation(req, done, false, 2, "用法：SoundRoute.exe update [status|check|download]", null, null);
        }
    }
}
