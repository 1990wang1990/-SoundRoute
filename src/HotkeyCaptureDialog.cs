using System;
using System.Drawing;
using System.Windows.Forms;

namespace SoundRoute
{
    internal sealed class HotkeyCaptureDialog : Form
    {
        private readonly bool _canClear;
        private readonly Label _hint;
        private readonly Button _clear;
        public uint ResultModifiers { get; private set; }
        public int ResultKey { get; private set; }
        public bool Cleared { get; private set; }

        public HotkeyCaptureDialog(string actionName, uint currentModifiers, int currentKey, bool canClear)
        {
            _canClear = canClear;
            Text = "设置快捷键";
            Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            // Direct-output device names can be much longer than a command name.
            // Keep the complete action visible instead of clipping it to the dialog.
            ClientSize = new Size(820, 274);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(14, 25, 44);
            ForeColor = Color.FromArgb(234, 243, 252);
            KeyPreview = true;
            DoubleBuffered = true;
            ResultModifiers = currentModifiers;
            ResultKey = currentKey;

            Label title = new Label();
            title.Text = "为“" + actionName + "”设置全局快捷键";
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.AutoSize = false;
            title.AutoEllipsis = false;
            title.Size = new Size(772, 58);
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.Location = new Point(24, 20);
            Controls.Add(title);

            Label current = new Label();
            current.Text = "当前：" + Hotkeys.Display(currentModifiers, currentKey);
            current.AutoSize = true;
            current.ForeColor = Color.FromArgb(116, 211, 243);
            current.Location = new Point(26, 90);
            Controls.Add(current);

            Label prompt = new Label();
            prompt.Text = "请直接按下新的组合键，例如 Ctrl + Alt + 1。";
            prompt.AutoSize = true;
            prompt.Location = new Point(26, 122);
            Controls.Add(prompt);

            _hint = new Label();
            _hint.Text = _canClear ? "需包含 Ctrl 或 Alt。Esc 取消；Backspace / Delete 清除绑定。" : "需包含 Ctrl 或 Alt。Esc 取消。";
            _hint.AutoSize = false;
            _hint.Size = new Size(768, 42);
            _hint.ForeColor = Color.FromArgb(168, 190, 214);
            _hint.Location = new Point(26, 152);
            Controls.Add(_hint);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Size = new Size(102, 34);
            cancel.Location = new Point(694, 224);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(82, 108, 143);
            cancel.BackColor = Color.FromArgb(28, 46, 74);
            cancel.ForeColor = ForeColor;
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;

            _clear = new Button();
            _clear.Text = "清除绑定";
            _clear.Size = new Size(112, 34);
            _clear.Location = new Point(570, 224);
            _clear.FlatStyle = FlatStyle.Flat;
            _clear.FlatAppearance.BorderColor = Color.FromArgb(82, 108, 143);
            _clear.BackColor = Color.FromArgb(28, 46, 74);
            _clear.ForeColor = ForeColor;
            _clear.Visible = _canClear && currentKey != 0;
            _clear.Click += delegate
            {
                Cleared = true;
                ResultModifiers = 0;
                ResultKey = 0;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_clear);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            e.Handled = true;
            e.SuppressKeyPress = true;
            Keys key = e.KeyCode;
            if (key == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return; }
            if (key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey || key == Keys.ShiftKey || key == Keys.LShiftKey
                || key == Keys.RShiftKey || key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu || key == Keys.LWin || key == Keys.RWin)
                return;
            if ((key == Keys.Back || key == Keys.Delete) && e.Modifiers == Keys.None && _canClear)
            {
                Cleared = true; ResultModifiers = 0; ResultKey = 0; DialogResult = DialogResult.OK; Close(); return;
            }
            uint mods = 0;
            if ((e.Modifiers & Keys.Control) != 0) mods |= NativeMethods.MOD_CONTROL;
            if ((e.Modifiers & Keys.Alt) != 0) mods |= NativeMethods.MOD_ALT;
            if ((e.Modifiers & Keys.Shift) != 0) mods |= NativeMethods.MOD_SHIFT;
            int code = (int)key;
            if (!Hotkeys.IsValid(mods, code))
            {
                _hint.Text = "这个组合不可用：请同时按住 Ctrl 或 Alt，再按一个主键。";
                _hint.ForeColor = Color.FromArgb(255, 166, 118);
                return;
            }
            ResultModifiers = mods;
            ResultKey = code;
            Cleared = false;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
