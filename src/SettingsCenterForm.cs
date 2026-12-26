using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SoundRoute
{
    internal sealed partial class SettingsCenterForm : Form
    {
        private static readonly Color Navy = Color.FromArgb(11, 22, 41);
        private static readonly Color Card = Color.FromArgb(19, 33, 56);
        private static readonly Color Raised = Color.FromArgb(27, 45, 73);
        private static readonly Color Border = Color.FromArgb(48, 71, 103);
        private static readonly Color Ink = Color.FromArgb(234, 242, 252);
        private static readonly Color Muted = Color.FromArgb(159, 181, 207);
        private static readonly Color Cyan = Color.FromArgb(83, 204, 236);
        private static readonly Color Orange = Color.FromArgb(255, 164, 111);
        private static readonly Color Good = Color.FromArgb(122, 224, 184);

        private sealed class DeviceChoice
        {
            public string Id;
            public string StableId;
            public string Name;
            public override string ToString() { return Name; }
        }

        private sealed class BindingRow
        {
            public HotkeyKind Kind;
            public Label Value;
            public Button Edit;
            public Button Clear;
            public string Description;
        }

        private readonly MainForm _owner;
        private AppSettings _working;
        private bool _loading;
        private readonly Panel _content = new Panel();
        private readonly Label _status = new Label();
        private readonly List<Button> _navButtons = new List<Button>();
        private Font _navFontRegular, _navFontBold;
        private Panel[] _pages;

        // General page.
        private CheckBox _chkAuto, _chkStartMin, _chkTray, _chkNotify, _chkDebug, _chkFollow;
        private Label _roleSummary;
        // Global hotkeys page.
        private readonly List<BindingRow> _bindingRows = new List<BindingRow>();
        // Favorites page.
        private ComboBox _favDeviceCombo;
        private FlowLayoutPanel _favRows;
        // Scenes page.
        private ListBox _sceneList;
        private TextBox _sceneName;
        private ComboBox _sceneDevice, _sceneMute, _sceneCommsMode, _sceneCommDevice;
        private NumericUpDown _sceneVolume;
        private CheckBox _sceneVolEnable;
        private Label _sceneHkLabel, _sceneHelp;
        private Button _sceneSave, _sceneRun, _sceneDelete;
        private string _editingSceneId = "";
        private uint _sceneHotkeyMods;
        private int _sceneHotkeyKey;

        public SettingsCenterForm(MainForm owner, AppSettings working)
        {
            _owner = owner;
            _working = working;
            Text = "声路 · 设置中心";
            Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular);
            _navFontRegular = new Font(Font, FontStyle.Regular);
            _navFontBold = new Font(Font, FontStyle.Bold);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(884, 696);
            MinimumSize = new Size(780, 620);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            BackColor = Navy;
            ForeColor = Ink;
            KeyPreview = true;
            DoubleBuffered = true;
            try { Icon = owner.Icon; } catch { }

            Label title = new Label();
            title.Text = "声路 · 设置中心";
            title.Font = new Font("Microsoft YaHei UI", 18f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(24, 16);
            Controls.Add(title);
            Label subtitle = new Label();
            subtitle.Text = "常用输出、场景预设与全局快捷键 · 更改即时保存";
            subtitle.ForeColor = Muted;
            subtitle.AutoSize = true;
            subtitle.Location = new Point(28, 55);
            Controls.Add(subtitle);
            Label ver = new Label();
            ver.Text = "SoundRoute " + VersionText();
            ver.ForeColor = Muted;
            ver.AutoSize = false;
            ver.Size = new Size(220, 24);
            ver.TextAlign = ContentAlignment.MiddleRight;
            ver.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            ver.Location = new Point(ClientSize.Width - ver.Width - 24, 27);
            Controls.Add(ver);

            FlowLayoutPanel nav = new FlowLayoutPanel();
            nav.FlowDirection = FlowDirection.LeftToRight;
            nav.WrapContents = false;
            nav.Location = new Point(24, 84);
            nav.Size = new Size(836, 42);
            nav.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(nav);
            string[] captions = new string[] { "通用与通信", "全局快捷键", "常用输出", "场景预设", "更新与关于" };
            for (int i = 0; i < captions.Length; i++)
            {
                int index = i;
                Button b = MakeButton(captions[i], null);
                b.Size = new Size(158, 36);
                b.Margin = new Padding(0, 0, 7, 0);
                b.Click += delegate { SelectPage(index); };
                nav.Controls.Add(b);
                _navButtons.Add(b);
            }

            _content.Location = new Point(24, 136);
            _content.Size = new Size(836, 504);
            _content.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _content.BackColor = Card;
            Controls.Add(_content);
            _pages = new Panel[] { BuildGeneralPage(), BuildHotkeyPage(), BuildFavoritesPage(), BuildScenesPage(), BuildUpdatePage() };
            foreach (Panel page in _pages)
            {
                page.Dock = DockStyle.Fill;
                page.BackColor = Card;
                page.AutoScroll = true;
                page.Visible = false;
                _content.Controls.Add(page);
            }

            _status.AutoEllipsis = true;
            _status.Location = new Point(26, 655);
            _status.Size = new Size(660, 26);
            _status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _status.ForeColor = Muted;
            _status.Text = "就绪";
            Controls.Add(_status);
            Button close = MakeButton("关闭", delegate { Close(); });
            close.Size = new Size(124, 34);
            close.Location = new Point(736, 649);
            close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.Add(close);
            CancelButton = close;
            SelectPage(0);
        }

        private static string VersionText()
        {
            try { return typeof(MainForm).Assembly.GetName().Version.ToString(3); }
            catch { return ""; }
        }

        private static Label SectionLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            l.ForeColor = Color.FromArgb(121, 218, 244);
            l.AutoSize = true;
            return l;
        }

        private static Label NoteLabel(string text, int width)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Muted;
            l.AutoSize = false;
            l.Size = new Size(width, 46);
            return l;
        }

        private static CheckBox MakeCheck(string text, EventHandler changed)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.ForeColor = Ink;
            c.BackColor = Card;
            c.FlatStyle = FlatStyle.Flat;
            c.FlatAppearance.BorderColor = Color.FromArgb(111, 151, 187);
            c.FlatAppearance.CheckedBackColor = Color.FromArgb(30, 99, 128);
            c.UseVisualStyleBackColor = false;
            c.Margin = new Padding(0, 4, 0, 6);
            if (changed != null) c.CheckedChanged += changed;
            return c;
        }

        private static Button MakeButton(string text, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Raised;
            b.ForeColor = Ink;
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 67, 104);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(48, 96, 127);
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            b.TabStop = true;
            b.AccessibleName = text;
            if (click != null) b.Click += click;
            return b;
        }

        private static TextBox MakeText(string text, int width)
        {
            TextBox t = new TextBox();
            t.Text = text ?? "";
            t.Width = width;
            t.BackColor = Color.FromArgb(12, 24, 44);
            t.ForeColor = Ink;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.MaxLength = 40;
            return t;
        }

        private static ComboBox MakeCombo(int width)
        {
            ComboBox c = new ComboBox();
            c.Width = width;
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Color.FromArgb(20, 36, 60);
            c.ForeColor = Ink;
            c.IntegralHeight = false;
            c.MaxDropDownItems = 10;
            return c;
        }

        private void SelectPage(int index)
        {
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = i == index;
                _navButtons[i].BackColor = i == index ? Color.FromArgb(24, 103, 139) : Raised;
                _navButtons[i].Font = i == index ? _navFontBold : _navFontRegular;
            }
            if (index == 0) RefreshGeneral();
            else if (index == 1) RefreshBindings();
            else if (index == 2) RefreshFavorites();
            else if (index == 3) RefreshSceneList(_editingSceneId);
            else RefreshUpdatePage();
        }

        private void SetStatus(string text, bool ok)
        {
            _status.Text = text;
            _status.ForeColor = ok ? Good : Orange;
        }

        private bool CommitCandidate(AppSettings candidate, string reason)
        {
            string error;
            if (!_owner.CommitSettings(candidate, reason, out error))
            {
                _working = _owner.CloneSettingsForEditing();
                SetStatus(error, false);
                return false;
            }
            _working = candidate;
            SetStatus("已保存：" + reason, true);
            return true;
        }

        // ------------------------------------------------------------------
        // General and communications.
        // ------------------------------------------------------------------
        private Panel BuildGeneralPage()
        {
            Panel p = new Panel();
            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.TopDown;
            flow.WrapContents = false;
            flow.AutoScroll = true;
            flow.Padding = new Padding(24, 20, 24, 20);
            p.Controls.Add(flow);
            flow.Controls.Add(SectionLabel("启动、托盘与通知"));
            Label note1 = NoteLabel("这些选项保留原有行为；关闭主窗口时是否留在托盘，由“关闭时留在托盘”决定。", 730);
            note1.Margin = new Padding(0, 3, 0, 8);
            flow.Controls.Add(note1);
            _chkAuto = MakeCheck("登录 Windows 后自动启动声路", GeneralChanged);
            _chkStartMin = MakeCheck("自动启动时只显示托盘图标，不弹出主窗口", GeneralChanged);
            _chkTray = MakeCheck("点击关闭按钮时留在系统托盘，而不是退出", GeneralChanged);
            _chkNotify = MakeCheck("切换输出时显示 Windows 通知", GeneralChanged);
            _chkDebug = MakeCheck("记录详细调试日志（排查问题时使用）", GeneralChanged);
            _chkUpdates = MakeCheck("自动检查并下载经过签名的更新（安装前会询问）", GeneralChanged);
            flow.Controls.Add(_chkAuto); flow.Controls.Add(_chkStartMin); flow.Controls.Add(_chkTray); flow.Controls.Add(_chkNotify); flow.Controls.Add(_chkDebug); flow.Controls.Add(_chkUpdates);

            Label gap = new Label(); gap.Size = new Size(10, 10); flow.Controls.Add(gap);
            flow.Controls.Add(SectionLabel("通信设备角色"));
            Label note2 = NoteLabel("Windows 的“通信活动”会把通信输出单独静音。同步切换可避免播放切到扬声器后，通话仍留在耳机；如果使用会议软件或固定通信设备，可关闭。场景可单独覆盖此策略。", 730);
            note2.Height = 62; note2.Margin = new Padding(0, 3, 0, 8);
            flow.Controls.Add(note2);
            _chkFollow = MakeCheck("切换播放设备时，同时把通信默认设备切到同一目标（推荐）", GeneralChanged);
            flow.Controls.Add(_chkFollow);
            _roleSummary = new Label();
            _roleSummary.AutoSize = false;
            _roleSummary.Size = new Size(730, 96);
            _roleSummary.ForeColor = Muted;
            _roleSummary.BackColor = Color.FromArgb(14, 27, 46);
            _roleSummary.Padding = new Padding(14, 10, 14, 10);
            _roleSummary.Margin = new Padding(0, 10, 0, 12);
            flow.Controls.Add(_roleSummary);
            FlowLayoutPanel tools = new FlowLayoutPanel();
            tools.AutoSize = true;
            tools.WrapContents = false;
            tools.BackColor = Card;
            Button snd = MakeButton("打开 Windows 声音设置", delegate { _owner.CenterOpenSystemSounds(); });
            snd.Size = new Size(202, 38);
            Button logs = MakeButton("打开诊断日志文件夹", delegate { _owner.CenterOpenLogFolder(); });
            logs.Size = new Size(202, 38);
            logs.Margin = new Padding(10, 0, 0, 0);
            tools.Controls.Add(snd); tools.Controls.Add(logs);
            flow.Controls.Add(tools);
            return p;
        }

        private void RefreshGeneral()
        {
            _loading = true;
            try
            {
                _chkAuto.Checked = _working.AutoStart;
                _chkStartMin.Checked = _working.StartMinimized;
                _chkTray.Checked = _working.CloseToTray;
                _chkNotify.Checked = _working.ShowNotifications;
                _chkDebug.Checked = _working.DebugMode;
                _chkFollow.Checked = _working.FollowCommunications;
                _chkUpdates.Checked = _working.AutoUpdate;
                _chkUpdates.Enabled = _owner.UpdateConfigured;
                _roleSummary.Text = _owner.DeviceRoleSummary();
            }
            finally { _loading = false; }
        }

        private void GeneralChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            AppSettings c = _owner.CloneSettingsForEditing();
            bool registryChanged = false;
            bool oldAuto = c.AutoStart;
            bool oldMin = c.StartMinimized;
            string err;
            if (sender == _chkAuto)
            {
                if (!AutoRun.SetEnabled(_chkAuto.Checked, c.StartMinimized, out err))
                {
                    SetStatus("无法修改开机启动项：" + err, false);
                    RefreshGeneral(); return;
                }
                registryChanged = true;
                c.AutoStart = _chkAuto.Checked;
            }
            else if (sender == _chkStartMin)
            {
                bool targetMin = _chkStartMin.Checked;
                if (c.AutoStart && !AutoRun.SetEnabled(true, targetMin, out err))
                {
                    SetStatus("无法更新开机启动项：" + err, false);
                    RefreshGeneral(); return;
                }
                if (c.AutoStart) registryChanged = true;
                c.StartMinimized = targetMin;
            }
            else if (sender == _chkTray) c.CloseToTray = _chkTray.Checked;
            else if (sender == _chkNotify) c.ShowNotifications = _chkNotify.Checked;
            else if (sender == _chkDebug) c.DebugMode = _chkDebug.Checked;
            else if (sender == _chkFollow) c.FollowCommunications = _chkFollow.Checked;
            else if (sender == _chkUpdates) c.AutoUpdate = _chkUpdates.Checked;
            string why = sender == _chkFollow ? ("通信输出策略：" + (c.FollowCommunications ? "跟随播放输出" : "保留原通信设备"))
                : sender == _chkUpdates ? ("自动更新：" + (c.AutoUpdate ? "开启自动检查并下载签名更新" : "仅手动检查")) : "更新通用选项";
            if (!CommitCandidate(c, why) && registryChanged)
            {
                string ignored;
                AutoRun.SetEnabled(oldAuto, oldMin, out ignored);
            }
            RefreshGeneral();
        }

        // ------------------------------------------------------------------
        // Global shortcuts.
        // ------------------------------------------------------------------
        private Panel BuildHotkeyPage()
        {
            Panel p = new Panel();
            Label head = SectionLabel("全局快捷键");
            head.Location = new Point(24, 20); p.Controls.Add(head);
            Label note = NoteLabel("快捷键由 Windows 注册，声路在后台或最小化时也有效。点击“修改…”后直接按新组合；每条快捷键必须包含 Ctrl 或 Alt，不能与声路内其他功能重复。", 780);
            note.Location = new Point(24, 56); note.Height = 50; p.Controls.Add(note);
            AddBindingRow(p, HotkeyKind.Toggle, "外放扬声器 / 耳机一键切换", "保留原有主快捷键，不可留空。", 118);
            AddBindingRow(p, HotkeyKind.Cycle, "循环切换常用输出", "仅在设置了常用输出后生效。", 174);
            AddBindingRow(p, HotkeyKind.VolumeUp, "提高当前输出音量", "每次增加 2%，最高 100%；可清除绑定。", 230);
            AddBindingRow(p, HotkeyKind.VolumeDown, "降低当前输出音量", "每次降低 2%，最低 0%；可清除绑定。", 286);
            AddBindingRow(p, HotkeyKind.Mute, "静音 / 取消静音", "只影响当前默认播放设备，不切换输出。", 342);
            Label note2 = NoteLabel("快捷音量与静音会在屏幕上显示不抢焦点的提示（OSD）。若某条快捷键已被其他程序占用，声路会保留原绑定并在此处提示。", 780);
            note2.Location = new Point(24, 410); note2.Height = 48; p.Controls.Add(note2);
            return p;
        }

        private void AddBindingRow(Panel page, HotkeyKind kind, string title, string desc, int y)
        {
            Label name = new Label();
            name.Text = title + "\r\n" + desc;
            name.Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Regular);
            name.ForeColor = Ink;
            name.AutoSize = false;
            name.Size = new Size(350, 48);
            name.Location = new Point(24, y);
            page.Controls.Add(name);
            Label val = new Label();
            val.AutoSize = false;
            val.Size = new Size(188, 36);
            val.Location = new Point(390, y + 4);
            val.TextAlign = ContentAlignment.MiddleLeft;
            val.ForeColor = Cyan;
            page.Controls.Add(val);
            Button edit = MakeButton("修改…", null);
            edit.Size = new Size(96, 34);
            edit.Location = new Point(588, y + 4);
            edit.AccessibleName = "修改快捷键：" + title;
            BindingRow row = new BindingRow { Kind = kind, Value = val, Edit = edit, Description = title };
            edit.Click += delegate { EditGlobalBinding(row); };
            Button clear = MakeButton("清除", null);
            clear.Size = new Size(86, 34);
            clear.Location = new Point(696, y + 4);
            clear.AccessibleName = "清除快捷键：" + title;
            row.Clear = clear;
            clear.Click += delegate { ClearGlobalBinding(row); };
            page.Controls.Add(edit); page.Controls.Add(clear);
            _bindingRows.Add(row);
        }

        private static void GetGlobalBinding(AppSettings s, HotkeyKind kind, out uint mods, out int key)
        {
            if (kind == HotkeyKind.Toggle) { mods = s.HotkeyModifiers; key = s.HotkeyKey; }
            else if (kind == HotkeyKind.Cycle) { mods = s.CycleHotkeyModifiers; key = s.CycleHotkeyKey; }
            else if (kind == HotkeyKind.VolumeUp) { mods = s.VolumeUpModifiers; key = s.VolumeUpKey; }
            else if (kind == HotkeyKind.VolumeDown) { mods = s.VolumeDownModifiers; key = s.VolumeDownKey; }
            else { mods = s.MuteHotkeyModifiers; key = s.MuteHotkeyKey; }
        }

        private static void SetGlobalBinding(AppSettings s, HotkeyKind kind, uint mods, int key)
        {
            if (kind == HotkeyKind.Toggle) { s.HotkeyModifiers = mods; s.HotkeyKey = key; }
            else if (kind == HotkeyKind.Cycle) { s.CycleHotkeyModifiers = mods; s.CycleHotkeyKey = key; }
            else if (kind == HotkeyKind.VolumeUp) { s.VolumeUpModifiers = mods; s.VolumeUpKey = key; }
            else if (kind == HotkeyKind.VolumeDown) { s.VolumeDownModifiers = mods; s.VolumeDownKey = key; }
            else { s.MuteHotkeyModifiers = mods; s.MuteHotkeyKey = key; }
        }

        private void RefreshBindings()
        {
            foreach (BindingRow row in _bindingRows)
            {
                uint mods; int key;
                GetGlobalBinding(_working, row.Kind, out mods, out key);
                bool registered = key != 0 && _owner.IsHotkeyRegistered(row.Kind, -1);
                row.Value.Text = key == 0 ? "未设置" : Hotkeys.Display(mods, key);
                row.Value.ForeColor = key == 0 ? Muted : (registered ? Cyan : Orange);
                if (key != 0 && !registered) row.Value.Text = Hotkeys.Display(mods, key) + "（未生效）";
                row.Clear.Enabled = key != 0 && row.Kind != HotkeyKind.Toggle;
                row.Edit.Text = key == 0 ? "设置…" : "修改…";
            }
        }

        private void EditGlobalBinding(BindingRow row)
        {
            uint oldMods; int oldKey;
            GetGlobalBinding(_working, row.Kind, out oldMods, out oldKey);
            using (HotkeyCaptureDialog dialog = new HotkeyCaptureDialog(row.Description, oldMods, oldKey, row.Kind != HotkeyKind.Toggle))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                AppSettings c = _owner.CloneSettingsForEditing();
                SetGlobalBinding(c, row.Kind, dialog.Cleared ? 0u : dialog.ResultModifiers, dialog.Cleared ? 0 : dialog.ResultKey);
                CommitCandidate(c, row.Description + " 快捷键 → " + (dialog.Cleared ? "未设置" : Hotkeys.Display(dialog.ResultModifiers, dialog.ResultKey)));
                RefreshBindings();
            }
        }

        private void ClearGlobalBinding(BindingRow row)
        {
            if (row.Kind == HotkeyKind.Toggle) return;
            AppSettings c = _owner.CloneSettingsFromEditingSafe();
            SetGlobalBinding(c, row.Kind, 0u, 0);
            CommitCandidate(c, "清除快捷键：" + row.Description);
            RefreshBindings();
        }

        // ------------------------------------------------------------------
        // Favorite outputs and direct shortcuts.
        // ------------------------------------------------------------------
        private Panel BuildFavoritesPage()
        {
            Panel p = new Panel();
            Label head = SectionLabel("常用输出");
            head.Location = new Point(24, 20); p.Controls.Add(head);
            Label note = NoteLabel("收藏后可从托盘菜单直接切换，也可为每台设备指定直达全局快捷键。循环快捷键会按下面的顺序切换到下一台可用收藏；断开或无响应的设备会被跳过。", 780);
            note.Location = new Point(24, 56); note.Height = 48; p.Controls.Add(note);
            Label pick = new Label(); pick.Text = "播放设备"; pick.AutoSize = true; pick.ForeColor = Muted; pick.Location = new Point(24, 123); p.Controls.Add(pick);
            _favDeviceCombo = MakeCombo(460);
            _favDeviceCombo.Location = new Point(108, 116);
            _favDeviceCombo.AccessibleName = "选择要添加为常用输出的播放设备";
            p.Controls.Add(_favDeviceCombo);
            Button add = MakeButton("添加为常用输出", delegate { AddFavorite(); });
            add.Size = new Size(168, 34); add.Location = new Point(584, 116); add.AccessibleName = "添加为常用输出"; p.Controls.Add(add);
            Label listHead = new Label(); listHead.Text = "已收藏（最多 8 台）"; listHead.AutoSize = true; listHead.ForeColor = Muted; listHead.Location = new Point(24, 165); p.Controls.Add(listHead);
            _favRows = new FlowLayoutPanel();
            _favRows.Location = new Point(20, 196);
            _favRows.Size = new Size(788, 292);
            _favRows.AutoScroll = true;
            _favRows.FlowDirection = FlowDirection.TopDown;
            _favRows.WrapContents = false;
            _favRows.BackColor = Card;
            p.Controls.Add(_favRows);
            return p;
        }

        private void RefreshFavorites()
        {
            _favDeviceCombo.Items.Clear();
            List<AudioDevice> devices = _owner.CurrentDeviceSnapshot();
            foreach (AudioDevice d in devices)
            {
                DeviceChoice choice = new DeviceChoice();
                choice.Id = d.Id ?? ""; choice.StableId = d.StableId ?? ""; choice.Name = string.IsNullOrEmpty(d.Name) ? "未命名音频设备" : d.Name;
                _favDeviceCombo.Items.Add(choice);
            }
            if (_favDeviceCombo.Items.Count > 0) _favDeviceCombo.SelectedIndex = 0;
            while (_favRows.Controls.Count > 0) _favRows.Controls[0].Dispose();
            for (int i = 0; i < _working.Favorites.Count; i++)
            {
                int index = i;
                FavoriteDevice fav = _working.Favorites[i];
                Panel row = new Panel();
                row.Size = new Size(760, 46);
                row.Margin = new Padding(0, 0, 0, 7);
                row.BackColor = Color.FromArgb(25, 43, 70);
                row.Padding = new Padding(10, 5, 6, 5);
                bool available = false;
                foreach (AudioDevice d in devices) if (SameFavorite(d, fav)) { available = true; break; }
                Label name = new Label();
                name.Text = (string.IsNullOrEmpty(fav.Name) ? "未命名设备" : fav.Name) + (available ? "" : "  · 当前不可用");
                name.AutoSize = false; name.AutoEllipsis = true;
                name.Location = new Point(10, 10); name.Size = new Size(404, 28);
                name.ForeColor = available ? Ink : Orange;
                row.Controls.Add(name);
                Label hk = new Label();
                hk.Text = fav.HotkeyKey == 0 ? "未设置直达键" : Hotkeys.Display(fav.HotkeyModifiers, fav.HotkeyKey);
                hk.AutoSize = false; hk.Location = new Point(416, 10); hk.Size = new Size(160, 28);
                hk.ForeColor = fav.HotkeyKey == 0 ? Muted : Cyan;
                row.Controls.Add(hk);
                Button edit = MakeButton("设置热键…", null);
                edit.Size = new Size(112, 32); edit.Location = new Point(568, 5);
                edit.AccessibleName = "设置直达热键：" + fav.Name;
                edit.Click += delegate { EditFavoriteHotkey(index); };
                row.Controls.Add(edit);
                Button remove = MakeButton("移除", null);
                remove.Size = new Size(68, 32); remove.Location = new Point(686, 5);
                remove.AccessibleName = "移除常用输出：" + fav.Name;
                remove.Click += delegate { RemoveFavorite(index); };
                row.Controls.Add(remove);
                _favRows.Controls.Add(row);
            }
            if (_working.Favorites.Count == 0)
            {
                Label empty = new Label();
                empty.Text = "尚未收藏播放设备。选择上方的设备，然后点击“添加为常用输出”。";
                empty.ForeColor = Muted; empty.AutoSize = true; empty.Margin = new Padding(8, 18, 0, 0);
                _favRows.Controls.Add(empty);
            }
        }

        private static bool SameFavorite(AudioDevice d, FavoriteDevice f)
        {
            if (!string.IsNullOrEmpty(f.DeviceId) && d.Id == f.DeviceId) return true;
            return !string.IsNullOrEmpty(f.StableId) && d.StableId == f.StableId;
        }

        private void AddFavorite()
        {
            DeviceChoice selected = _favDeviceCombo.SelectedItem as DeviceChoice;
            if (selected == null) { SetStatus("没有可收藏的播放设备。", false); return; }
            if (_working.Favorites.Count >= 8) { SetStatus("最多可收藏 8 台常用输出，请先移除一项。", false); return; }
            foreach (FavoriteDevice f in _working.Favorites)
            {
                if ((!string.IsNullOrEmpty(selected.Id) && f.DeviceId == selected.Id) || (!string.IsNullOrEmpty(selected.StableId) && f.StableId == selected.StableId))
                { SetStatus("这台设备已经在常用输出中。", false); return; }
            }
            AppSettings c = _owner.CloneSettingsForEditing();
            FavoriteDevice nf = new FavoriteDevice();
            nf.DeviceId = selected.Id; nf.StableId = selected.StableId; nf.Name = selected.Name;
            c.Favorites.Add(nf);
            if (CommitCandidate(c, "添加常用输出：" + nf.Name)) RefreshFavorites();
        }

        private void EditFavoriteHotkey(int index)
        {
            if (index < 0 || index >= _working.Favorites.Count) return;
            FavoriteDevice original = _working.Favorites[index];
            using (HotkeyCaptureDialog dialog = new HotkeyCaptureDialog("直达输出 · " + original.Name, original.HotkeyModifiers, original.HotkeyKey, true))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                AppSettings c = _owner.CloneSettingsForEditing();
                if (index >= c.Favorites.Count) return;
                c.Favorites[index].HotkeyModifiers = dialog.Cleared ? 0u : dialog.ResultModifiers;
                c.Favorites[index].HotkeyKey = dialog.Cleared ? 0 : dialog.ResultKey;
                CommitCandidate(c, "直达快捷键：" + original.Name + " → " + (dialog.Cleared ? "未设置" : Hotkeys.Display(dialog.ResultModifiers, dialog.ResultKey)));
                RefreshFavorites();
            }
        }

        private void RemoveFavorite(int index)
        {
            if (index < 0 || index >= _working.Favorites.Count) return;
            string name = _working.Favorites[index].Name;
            AppSettings c = _owner.CloneSettingsFromEditingSafe();
            if (index >= c.Favorites.Count) return;
            c.Favorites.RemoveAt(index);
            if (CommitCandidate(c, "移除常用输出：" + name)) RefreshFavorites();
        }

        // ------------------------------------------------------------------
        // Scene presets.
        // ------------------------------------------------------------------
        private Panel BuildScenesPage()
        {
            Panel p = new Panel();
            Label head = SectionLabel("场景预设");
            head.Location = new Point(18, 16); p.Controls.Add(head);
            Label note = NoteLabel("一次切换输出，并可按需设置音量、静音与通信设备。保存后可分配全局快捷键、从托盘或“立即运行”触发。", 780);
            note.Location = new Point(18, 50); note.Height = 24;
            note.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            p.Controls.Add(note);
            Label listCap = new Label(); listCap.Text = "已保存场景（最多 8 个）"; listCap.AutoSize = true; listCap.ForeColor = Muted; listCap.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            listCap.Location = new Point(18, 86); p.Controls.Add(listCap);
            _sceneList = new ListBox();
            _sceneList.Location = new Point(18, 112); _sceneList.Size = new Size(228, 310);
            _sceneList.BackColor = Color.FromArgb(12, 25, 44); _sceneList.ForeColor = Ink;
            _sceneList.BorderStyle = BorderStyle.FixedSingle; _sceneList.IntegralHeight = false;
            _sceneList.HorizontalScrollbar = true;
            _sceneList.AccessibleName = "已保存的场景预设";
            _sceneList.SelectedIndexChanged += delegate { if (!_loading && _sceneList.SelectedIndex >= 0) LoadScene(_sceneList.SelectedIndex); };
            p.Controls.Add(_sceneList);
            Button add = MakeButton("＋ 新建", delegate { BeginNewScene(); });
            add.Location = new Point(18, 434); add.Size = new Size(98, 34); add.AccessibleName = "新建场景预设"; p.Controls.Add(add);
            _sceneDelete = MakeButton("删除", delegate { DeleteEditingScene(); });
            _sceneDelete.Location = new Point(124, 434); _sceneDelete.Size = new Size(100, 34); p.Controls.Add(_sceneDelete);

            Label editor = new Label(); editor.Text = "场景编辑器"; editor.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold); editor.ForeColor = Cyan; editor.AutoSize = true;
            editor.Location = new Point(250, 86); p.Controls.Add(editor);
            AddFieldLabel(p, "场景名称", 250, 121);
            _sceneName = MakeText("", 400); _sceneName.Location = new Point(352, 116); _sceneName.AccessibleName = "场景名称"; p.Controls.Add(_sceneName);
            AddFieldLabel(p, "目标输出", 250, 163);
            _sceneDevice = MakeCombo(400); _sceneDevice.Location = new Point(352, 158); _sceneDevice.AccessibleName = "场景目标输出"; p.Controls.Add(_sceneDevice);
            AddFieldLabel(p, "音量", 250, 205);
            _sceneVolEnable = MakeCheck("设为", null); _sceneVolEnable.Location = new Point(352, 202); _sceneVolEnable.Margin = new Padding(0); p.Controls.Add(_sceneVolEnable);
            _sceneVolume = new NumericUpDown(); _sceneVolume.Minimum = 0; _sceneVolume.Maximum = 100; _sceneVolume.Value = 50; _sceneVolume.Width = 72;
            _sceneVolume.BackColor = Color.FromArgb(12, 24, 44); _sceneVolume.ForeColor = Ink; _sceneVolume.Location = new Point(420, 200); _sceneVolume.AccessibleName = "场景音量百分比"; p.Controls.Add(_sceneVolume);
            Label pct = new Label(); pct.Text = "%（不勾选则保持当前音量）"; pct.AutoSize = true; pct.ForeColor = Muted; pct.Location = new Point(500, 204); p.Controls.Add(pct);
            AddFieldLabel(p, "静音", 250, 247);
            _sceneMute = MakeCombo(250); _sceneMute.Location = new Point(352, 242); _sceneMute.AccessibleName = "场景静音动作"; p.Controls.Add(_sceneMute);
            _sceneMute.Items.AddRange(new object[] { "保持不变", "设为静音", "取消静音" });
            AddFieldLabel(p, "通信设备策略", 250, 289);
            _sceneCommsMode = MakeCombo(400); _sceneCommsMode.Location = new Point(352, 284); _sceneCommsMode.AccessibleName = "场景通信设备策略"; p.Controls.Add(_sceneCommsMode);
            _sceneCommsMode.Items.AddRange(new object[] { "跟随全局设置", "与场景输出相同（推荐）", "始终指定通信设备" });
            _sceneCommsMode.SelectedIndexChanged += delegate { if (!_loading) _sceneCommDevice.Enabled = _sceneCommsMode.SelectedIndex == 2; };
            AddFieldLabel(p, "指定通信设备", 250, 331);
            _sceneCommDevice = MakeCombo(400); _sceneCommDevice.Location = new Point(352, 326); _sceneCommDevice.AccessibleName = "场景固定通信设备"; p.Controls.Add(_sceneCommDevice);
            AddFieldLabel(p, "场景快捷键", 250, 373);
            _sceneHkLabel = new Label(); _sceneHkLabel.AutoSize = false; _sceneHkLabel.Location = new Point(352, 368); _sceneHkLabel.Size = new Size(150, 30); _sceneHkLabel.TextAlign = ContentAlignment.MiddleLeft; _sceneHkLabel.ForeColor = Muted; p.Controls.Add(_sceneHkLabel);
            Button hk = MakeButton("设置…", delegate { EditSceneHotkey(); }); hk.Location = new Point(504, 367); hk.Size = new Size(88, 32); hk.AccessibleName = "设置场景快捷键"; p.Controls.Add(hk);
            Button hkClear = MakeButton("清除", delegate { _sceneHotkeyMods = 0; _sceneHotkeyKey = 0; RefreshSceneHotkeyLabel(); }); hkClear.Location = new Point(600, 367); hkClear.Size = new Size(78, 32); hkClear.AccessibleName = "清除场景快捷键"; p.Controls.Add(hkClear);
            _sceneSave = MakeButton("保存场景", delegate { SaveDraft(false); }); _sceneSave.Location = new Point(352, 424); _sceneSave.Size = new Size(150, 38); _sceneSave.BackColor = Color.FromArgb(24, 103, 139); p.Controls.Add(_sceneSave);
            _sceneRun = MakeButton("立即运行", delegate { SaveDraft(true); }); _sceneRun.Location = new Point(514, 424); _sceneRun.Size = new Size(130, 38); p.Controls.Add(_sceneRun);
            _sceneHelp = new Label(); _sceneHelp.Text = "断开的输出会被跳过并提示；修改已保存场景后需再次点击“保存场景”。";
            _sceneHelp.AutoSize = false; _sceneHelp.Location = new Point(352, 472); _sceneHelp.Size = new Size(450, 24); _sceneHelp.ForeColor = Muted; _sceneHelp.Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular); p.Controls.Add(_sceneHelp);
            return p;
        }

        private static void AddFieldLabel(Panel p, string text, int x, int y)
        {
            Label l = new Label(); l.Text = text; l.AutoSize = true; l.ForeColor = Muted; l.Location = new Point(x, y); p.Controls.Add(l);
        }

        private void RefreshSceneLists(string selectId)
        {
            _loading = true;
            try
            {
                _sceneList.Items.Clear();
                int selected = -1;
                for (int i = 0; i < _working.Scenes.Count; i++)
                {
                    ScenePreset s = _working.Scenes[i];
                    string line = string.IsNullOrEmpty(s.Name) ? "未命名场景" : s.Name;
                    if (s.HotkeyKey != 0) line += "  [" + Hotkeys.Display(s.HotkeyModifiers, s.HotkeyKey).Replace(" + ", "+") + "]";
                    _sceneList.Items.Add(line);
                    if (s.Id == selectId) selected = i;
                }
                if (selected >= 0) _sceneList.SelectedIndex = selected;
            }
            finally { _loading = false; }
        }

        private void RefreshSceneList(string selectId)
        {
            RefreshSceneLists(selectId);
            int selected = -1;
            for (int i = 0; i < _working.Scenes.Count; i++) if (_working.Scenes[i].Id == selectId) selected = i;
            if (selected >= 0) LoadScene(selected);
            else if (_working.Scenes.Count == 0) ClearSceneEditor();
        }

        private void RefreshSceneDeviceCombos(string targetId, string targetStable, string commId, string commStable)
        {
            _sceneDevice.Items.Clear();
            _sceneCommDevice.Items.Clear();
            foreach (AudioDevice d in _owner.CurrentDeviceSnapshot())
            {
                DeviceChoice dc = new DeviceChoice { Id = d.Id ?? "", StableId = d.StableId ?? "", Name = string.IsNullOrEmpty(d.Name) ? "未命名音频设备" : d.Name };
                _sceneDevice.Items.Add(dc);
                DeviceChoice cc = new DeviceChoice { Id = dc.Id, StableId = dc.StableId, Name = dc.Name };
                _sceneCommDevice.Items.Add(cc);
            }
            SelectChoice(_sceneDevice, targetId, targetStable);
            SelectChoice(_sceneCommDevice, commId, commStable);
        }

        private static void SelectChoice(ComboBox box, string id, string stable)
        {
            for (int i = 0; i < box.Items.Count; i++)
            {
                DeviceChoice c = box.Items[i] as DeviceChoice;
                if (c != null && ((!string.IsNullOrEmpty(id) && c.Id == id) || (!string.IsNullOrEmpty(stable) && c.StableId == stable))) { box.SelectedIndex = i; return; }
            }
            if (box.Items.Count > 0) box.SelectedIndex = 0;
        }

        private void RefreshSceneHotkeyLabel()
        {
            _sceneHkLabel.Text = _sceneHotkeyKey == 0 ? "未设置" : Hotkeys.Display(_sceneHotkeyMods, _sceneHotkeyKey);
            _sceneHkLabel.ForeColor = _sceneHotkeyKey == 0 ? Muted : Cyan;
        }

        private void ClearSceneEditor()
        {
            _loading = true;
            try
            {
                _editingSceneId = "";
                _sceneName.Text = "";
                RefreshSceneDeviceCombos("", "", "", "");
                _sceneVolEnable.Checked = false; _sceneVolume.Value = 50;
                _sceneMute.SelectedIndex = 0; _sceneCommsMode.SelectedIndex = 0; _sceneCommDevice.Enabled = false;
                _sceneHotkeyMods = 0; _sceneHotkeyKey = 0; RefreshSceneHotkeyLabel();
                _sceneSave.Enabled = false; _sceneRun.Enabled = false; _sceneDelete.Enabled = false;
            }
            finally { _loading = false; }
        }

        private void LoadScene(int index)
        {
            if (index < 0 || index >= _working.Scenes.Count) { ClearSceneEditor(); return; }
            ScenePreset s = _working.Scenes[index];
            _loading = true;
            try
            {
                _editingSceneId = s.Id;
                _sceneName.Text = s.Name;
                RefreshSceneDeviceCombos(s.DeviceId, s.StableId, s.CommsDeviceId, s.CommsStableId);
                _sceneVolEnable.Checked = s.VolumePercent >= 0;
                _sceneVolume.Value = s.VolumePercent >= 0 ? s.VolumePercent : 50;
                _sceneMute.SelectedIndex = Math.Max(0, Math.Min(2, s.MuteMode));
                _sceneCommsMode.SelectedIndex = Math.Max(0, Math.Min(2, s.CommsMode));
                _sceneCommDevice.Enabled = s.CommsMode == 2;
                _sceneHotkeyMods = s.HotkeyModifiers; _sceneHotkeyKey = s.HotkeyKey; RefreshSceneHotkeyLabel();
                _sceneSave.Enabled = true; _sceneRun.Enabled = true; _sceneDelete.Enabled = true;
            }
            finally { _loading = false; }
        }

        private void BeginNewScene()
        {
            if (_working.Scenes.Count >= 8) { SetStatus("最多可保存 8 个场景，请先删除不用的场景。", false); return; }
            _sceneList.ClearSelected();
            _loading = true;
            try
            {
                _editingSceneId = Guid.NewGuid().ToString("N");
                _sceneName.Text = "新场景";
                RefreshSceneDeviceCombos("", "", "", "");
                _sceneVolEnable.Checked = true; _sceneVolume.Value = 50;
                _sceneMute.SelectedIndex = 0; _sceneCommsMode.SelectedIndex = 1; _sceneCommDevice.Enabled = false;
                _sceneHotkeyMods = 0; _sceneHotkeyKey = 0; RefreshSceneHotkeyLabel();
                _sceneSave.Enabled = true; _sceneRun.Enabled = true; _sceneDelete.Enabled = false;
                _sceneName.Focus(); _sceneName.SelectAll();
            }
            finally { _loading = false; }
            SetStatus("正在编辑新场景，点击“保存场景”后生效。", true);
        }

        private void EditSceneHotkey()
        {
            using (HotkeyCaptureDialog dialog = new HotkeyCaptureDialog(_sceneName.Text.Length > 0 ? _sceneName.Text : "场景", _sceneHotkeyMods, _sceneHotkeyKey, true))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _sceneHotkeyMods = dialog.Cleared ? 0u : dialog.ResultModifiers;
                _sceneHotkeyKey = dialog.Cleared ? 0 : dialog.ResultKey;
                RefreshSceneHotkeyLabel();
            }
        }

        private void DeleteEditingScene()
        {
            if (string.IsNullOrEmpty(_editingSceneId)) return;
            int existing = -1;
            for (int i = 0; i < _working.Scenes.Count; i++) if (_working.Scenes[i].Id == _editingSceneId) existing = i;
            if (existing < 0) return;
            if (MessageBox.Show(this, "确定删除场景“" + _working.Scenes[existing].Name + "”吗？", "声路 · 删除场景", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            AppSettings c = _owner.CloneSettingsFromEditingSafe();
            for (int i = 0; i < c.Scenes.Count; i++) if (c.Scenes[i].Id == _editingSceneId) { c.Scenes.RemoveAt(i); break; }
            if (CommitCandidate(c, "删除场景")) { _editingSceneId = ""; RefreshSceneList(""); }
        }

        private bool SaveDraft(bool runAfterSave)
        {
            string name = _sceneName.Text.Trim();
            if (name.Length == 0) { SetStatus("请填写场景名称。", false); _sceneName.Focus(); return false; }
            if (name.Length > 32) { SetStatus("场景名称最多 32 个字符。", false); _sceneName.Focus(); return false; }
            foreach (ScenePreset existing in _working.Scenes)
                if (existing.Id != _editingSceneId && string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase))
                { SetStatus("已有同名场景，请使用其他名称。", false); _sceneName.Focus(); return false; }
            DeviceChoice target = _sceneDevice.SelectedItem as DeviceChoice;
            if (target == null) { SetStatus("请选择场景的目标播放设备。", false); return false; }
            int commMode = Math.Max(0, _sceneCommsMode.SelectedIndex);
            DeviceChoice fixedComm = _sceneCommDevice.SelectedItem as DeviceChoice;
            if (commMode == 2 && fixedComm == null) { SetStatus("已选择固定通信设备策略，请指定通信设备。", false); return false; }
            AppSettings c = _owner.CloneSettingsFromEditingSafe();
            int idx = -1;
            for (int i = 0; i < c.Scenes.Count; i++) if (c.Scenes[i].Id == _editingSceneId) idx = i;
            if (idx < 0 && c.Scenes.Count >= 8) { SetStatus("最多可保存 8 个场景，请先删除不用的场景。", false); return false; }
            ScenePreset s;
            if (idx >= 0) s = c.Scenes[idx]; else { s = new ScenePreset(); s.Id = _editingSceneId; c.Scenes.Add(s); }
            s.Name = name;
            s.DeviceId = target.Id; s.StableId = target.StableId; s.DeviceName = target.Name;
            s.VolumePercent = _sceneVolEnable.Checked ? (int)_sceneVolume.Value : -1;
            s.MuteMode = Math.Max(0, _sceneMute.SelectedIndex);
            s.CommsMode = commMode;
            s.CommsDeviceId = commMode == 2 && fixedComm != null ? fixedComm.Id : "";
            s.CommsStableId = commMode == 2 && fixedComm != null ? fixedComm.StableId : "";
            s.CommsDeviceName = commMode == 2 && fixedComm != null ? fixedComm.Name : "";
            s.HotkeyModifiers = _sceneHotkeyMods; s.HotkeyKey = _sceneHotkeyKey;
            if (!CommitCandidate(c, "保存场景：" + name)) return false;
            RefreshSceneList(_editingSceneId);
            if (runAfterSave) _owner.RunSceneById(_editingSceneId);
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeUpdatePage();
                if (_navFontRegular != null) { _navFontRegular.Dispose(); _navFontRegular = null; }
                if (_navFontBold != null) { _navFontBold.Dispose(); _navFontBold = null; }
            }
            base.Dispose(disposing);
        }
    }
}
