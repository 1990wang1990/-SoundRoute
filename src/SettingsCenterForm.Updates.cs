using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace SoundRoute
{
    internal sealed partial class SettingsCenterForm
    {
        private CheckBox _chkUpdates;
        private System.Windows.Forms.Timer _updateUiTimer;
        private Label _updVersionLabel, _updPhaseLabel, _updMessageLabel, _updDetailLabel;
        private Label _updProgressCaption, _updMetaLabel;
        private Panel _updTrack, _updFill;
        private Button _updCheck, _updDownload, _updInstall, _updReleases;

        private Panel BuildUpdatePage()
        {
            Panel p = new Panel();
            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.TopDown;
            flow.WrapContents = false;
            flow.AutoScroll = true;
            flow.Padding = new Padding(24, 18, 24, 20);
            p.Controls.Add(flow);
            flow.Controls.Add(SectionLabel("版本与更新"));

            _updVersionLabel = new Label();
            _updVersionLabel.AutoSize = true;
            _updVersionLabel.Font = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
            _updVersionLabel.ForeColor = Ink;
            _updVersionLabel.Margin = new Padding(0, 5, 0, 2);
            flow.Controls.Add(_updVersionLabel);

            _updPhaseLabel = new Label();
            _updPhaseLabel.AutoSize = true;
            _updPhaseLabel.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            _updPhaseLabel.ForeColor = Cyan;
            _updPhaseLabel.Margin = new Padding(0, 2, 0, 6);
            flow.Controls.Add(_updPhaseLabel);

            _updMessageLabel = new Label();
            _updMessageLabel.AutoSize = false;
            _updMessageLabel.Size = new Size(756, 46);
            _updMessageLabel.ForeColor = Ink;
            _updMessageLabel.BackColor = Color.FromArgb(14, 27, 46);
            _updMessageLabel.Padding = new Padding(12, 7, 12, 7);
            _updMessageLabel.Margin = new Padding(0, 2, 0, 4);
            flow.Controls.Add(_updMessageLabel);

            _updDetailLabel = new Label();
            _updDetailLabel.AutoSize = false;
            _updDetailLabel.Size = new Size(756, 60);
            _updDetailLabel.ForeColor = Color.FromArgb(199, 216, 235);
            _updDetailLabel.Margin = new Padding(0, 0, 0, 4);
            flow.Controls.Add(_updDetailLabel);

            _updProgressCaption = new Label();
            _updProgressCaption.AutoSize = true;
            _updProgressCaption.ForeColor = Cyan;
            _updProgressCaption.Margin = new Padding(0, 2, 0, 2);
            _updProgressCaption.Visible = false;
            flow.Controls.Add(_updProgressCaption);

            _updTrack = new Panel();
            _updTrack.Size = new Size(756, 9);
            _updTrack.BackColor = Color.FromArgb(30, 48, 74);
            _updTrack.Margin = new Padding(0, 1, 0, 6);
            _updFill = new Panel();
            _updFill.Location = new Point(0, 0);
            _updFill.Height = 9;
            _updFill.Width = 0;
            _updFill.BackColor = Cyan;
            _updTrack.Controls.Add(_updFill);
            flow.Controls.Add(_updTrack);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.AutoSize = true;
            actions.WrapContents = true;
            actions.BackColor = Card;
            actions.Margin = new Padding(0, 6, 0, 8);
            actions.MaximumSize = new Size(770, 0);
            _updCheck = MakeButton("检查更新", delegate { _owner.CheckUpdatesFromUi(); });
            _updCheck.Size = new Size(142, 38);
            _updCheck.BackColor = Color.FromArgb(24, 103, 139);
            _updCheck.FlatAppearance.BorderColor = Color.FromArgb(83, 204, 236);
            _updDownload = MakeButton("下载并验证", delegate { _owner.DownloadUpdateFromUi(); });
            _updDownload.Size = new Size(152, 38);
            _updInstall = MakeButton("重启并安装", delegate { InstallFromUpdatePage(); });
            _updInstall.Size = new Size(152, 38);
            _updReleases = MakeButton("打开发行页面", delegate { OpenReleasesFromUpdatePage(); });
            _updReleases.Size = new Size(160, 38);
            _updCheck.Margin = new Padding(0, 0, 8, 6);
            _updDownload.Margin = new Padding(0, 0, 8, 6);
            _updInstall.Margin = new Padding(0, 0, 8, 6);
            _updReleases.Margin = new Padding(0, 0, 0, 6);
            actions.Controls.Add(_updCheck);
            actions.Controls.Add(_updDownload);
            actions.Controls.Add(_updInstall);
            actions.Controls.Add(_updReleases);
            flow.Controls.Add(actions);

            Label sec = SectionLabel("如何保证更新安全");
            sec.Margin = new Padding(0, 5, 0, 2);
            flow.Controls.Add(sec);
            Label rule = NoteLabel(
                "• 只接受来自官方 GitHub Releases 的 HTTPS 更新清单与安装包。\r\n" +
                "• 下载后核对文件大小、SHA-256 和 Authenticode 数字签名，并固定核对发行证书的 SHA-256 指纹。\r\n" +
                "• 验证通过后仍需你确认才会安装；替换程序前会自动保留旧版备份，不会修改声卡角色、收藏、场景或快捷键。\r\n" +
                "• 自动更新默认开启：每 24 小时最多检查一次，发现新版后自动下载并验证；不静默安装，不阻塞音频切换。",
                756);
            rule.Height = 106;
            rule.Margin = new Padding(0, 2, 0, 8);
            flow.Controls.Add(rule);

            _updMetaLabel = new Label();
            _updMetaLabel.AutoSize = false;
            _updMetaLabel.Size = new Size(756, 86);
            _updMetaLabel.ForeColor = Muted;
            _updMetaLabel.BackColor = Color.FromArgb(14, 27, 46);
            _updMetaLabel.Padding = new Padding(12, 8, 12, 8);
            _updMetaLabel.Margin = new Padding(0, 0, 0, 8);
            flow.Controls.Add(_updMetaLabel);

            _updateUiTimer = new System.Windows.Forms.Timer();
            _updateUiTimer.Interval = 300;
            _updateUiTimer.Tick += delegate
            {
                if (Visible && !IsDisposed && _pages != null && _pages.Length > 4 && _pages[4].Visible)
                    RefreshUpdatePage();
            };
            _updateUiTimer.Start();
            return p;
        }

        private void RefreshUpdatePage()
        {
            if (_updPhaseLabel == null || _owner == null || _owner.IsDisposed) return;
            _updVersionLabel.Text = "声路 SoundRoute  v" + _owner.UpdateVersion;
            string key = _owner.UpdatePhaseKey;
            Color phaseColor = Cyan;
            string phase = "等待检查更新";
            if (key == "disabled") { phase = "自动更新未启用"; phaseColor = Muted; }
            else if (key == "checking") phase = "正在检查更新…";
            else if (key == "up-to-date") { phase = "当前已是最新版本"; phaseColor = Good; }
            else if (key == "available") phase = "发现可用更新";
            else if (key == "downloading") phase = "正在下载并验证更新…";
            else if (key == "ready") { phase = "更新已就绪，等待你确认安装"; phaseColor = Good; }
            else if (key == "error") { phase = "更新未完成"; phaseColor = Orange; }
            else if (key == "installing") phase = "正在退出并安装更新…";
            _updPhaseLabel.Text = phase;
            _updPhaseLabel.ForeColor = phaseColor;
            _updMessageLabel.Text = _owner.UpdateMessage;
            _updDetailLabel.Text = _owner.UpdateDetail;

            bool progressVisible = key == "downloading" || key == "ready";
            _updProgressCaption.Visible = progressVisible;
            if (progressVisible)
            {
                int progress = Math.Max(0, Math.Min(100, _owner.UpdateProgress));
                _updProgressCaption.Text = key == "ready" ? "下载完成 · 大小、哈希与签名校验通过" : "下载与验证进度  " + progress + "%";
                _updFill.Width = (int)Math.Round(_updTrack.Width * (progress / 100.0));
                _updFill.BackColor = key == "ready" ? Good : Cyan;
            }
            else _updFill.Width = 0;

            _updCheck.Enabled = _owner.UpdateCanCheck;
            _updCheck.Text = key == "checking" ? "正在检查…" : (key == "error" ? "重试检查" : "检查更新");
            _updDownload.Enabled = _owner.UpdateCanDownload;
            _updDownload.Text = key == "downloading" ? "正在下载…" : (key == "ready" ? "已下载并验证" : "下载并验证");
            _updInstall.Enabled = _owner.UpdateCanInstall;
            _updReleases.Enabled = !string.IsNullOrEmpty(_owner.UpdateReleasesUrl);

            if (_owner.UpdateConfigured)
            {
                string automatic = _owner.UpdateAutoEnabled ? "已开启（每 24 小时最多一次，发现后自动下载并验证）" : "仅手动检查";
                _updMetaLabel.Text = "自动更新：" + automatic +
                    "\r\n更新源：" + _owner.UpdateFeedUrl +
                    "\r\n固定发行证书 SHA-256：" + _owner.UpdateSignerPin;
            }
            else
            {
                _updMetaLabel.Text = "当前为本地或开发构建，未注入更新源与签名指纹，因此不会访问更新网络服务。\r\n" +
                    "正式发行构建由 GitHub Actions 的受保护发布环境签发并注入更新源、证书指纹与更新配置。";
            }
        }

        private void InstallFromUpdatePage()
        {
            string error;
            if (_owner.InstallUpdateFromUi(out error) && string.IsNullOrEmpty(error)) return;
            if (!string.IsNullOrEmpty(error)) SetStatus(error, false);
            else if (_status.Text == "就绪") SetStatus("已取消安装，当前版本保持不变。", true);
            RefreshUpdatePage();
        }

        private void OpenReleasesFromUpdatePage()
        {
            string url = _owner.UpdateReleasesUrl ?? "";
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                SetStatus("当前构建没有配置发行页面。", false);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                SetStatus("已在浏览器中打开发行页面。", true);
            }
            catch (Exception ex)
            {
                SetStatus("无法打开发行页面：" + ex.Message, false);
            }
        }

        private void DisposeUpdatePage()
        {
            if (_updateUiTimer != null)
            {
                try { _updateUiTimer.Stop(); _updateUiTimer.Dispose(); } catch { }
                _updateUiTimer = null;
            }
        }
    }
}
