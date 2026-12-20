using System;
using System.Drawing;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Preferences, Windows startup/tray behaviour and local backup controls.</summary>
    public class SettingsView : Control
    {
        private readonly MainForm _host;
        private readonly UiSelect _defaultReminder;
        private readonly UiSelect _homeTop;
        private readonly UiToggle _sound;
        private readonly UiToggle _tray;
        private readonly UiToggle _autoStart;
        private readonly UiButton _openFolder;
        private readonly UiButton _export;
        private readonly UiButton _import;
        private bool _loading;
        private static readonly int[] DefaultValues = new int[] { 0, 5, 15, 30, 60, 1440 };
        private static readonly string[] DefaultNames = new string[] { "准时提醒", "提前 5 分钟", "提前 15 分钟", "提前 30 分钟", "提前 1 小时", "提前 1 天" };

        private Rectangle _cardPrefs, _cardStartup, _cardData;

        public SettingsView(MainForm host)
        {
            _host = host;
            BackColor = Theme.Bg;
            Dock = DockStyle.Fill;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _defaultReminder = new UiSelect();
            _defaultReminder.BackColor = Theme.Card;
            _defaultReminder.MaxDropdownRows = 6;
            _defaultReminder.Size = new Size(224, 42);
            for (int i = 0; i < DefaultNames.Length; i++) _defaultReminder.Items.Add(new SelectOption(DefaultNames[i]));
            Controls.Add(_defaultReminder);

            _homeTop = new UiSelect();
            _homeTop.BackColor = Theme.Card;
            _homeTop.MaxDropdownRows = 8;
            _homeTop.Size = new Size(160, 42);
            for (int i = 1; i <= 8; i++) _homeTop.Items.Add(new SelectOption("TOP " + i + " 项"));
            Controls.Add(_homeTop);

            _sound = new UiToggle();
            _sound.BackColor = Theme.Card;
            Controls.Add(_sound);
            _tray = new UiToggle();
            _tray.BackColor = Theme.Card;
            Controls.Add(_tray);
            _autoStart = new UiToggle();
            _autoStart.BackColor = Theme.Card;
            Controls.Add(_autoStart);

            _openFolder = new UiButton();
            _openFolder.Kind = UiButtonKind.Soft;
            _openFolder.Text = "打开数据文件夹";
            _openFolder.FontSize = 9f;
            _openFolder.Size = new Size(156, 40);
            _openFolder.BackColor = Theme.Card;
            Controls.Add(_openFolder);

            _export = new UiButton();
            _export.Kind = UiButtonKind.Secondary;
            _export.Text = "导出备份";
            _export.IconCode = Theme.IcoDownload;
            _export.FontSize = 9f;
            _export.Size = new Size(126, 40);
            _export.BackColor = Theme.Card;
            Controls.Add(_export);

            _import = new UiButton();
            _import.Kind = UiButtonKind.Secondary;
            _import.Text = "导入备份";
            _import.IconCode = Theme.IcoUpload;
            _import.FontSize = 9f;
            _import.Size = new Size(126, 40);
            _import.BackColor = Theme.Card;
            Controls.Add(_import);

            _defaultReminder.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                int idx = _defaultReminder.SelectedIndex;
                if (idx >= 0 && idx < DefaultValues.Length) _host.SetDefaultReminder(DefaultValues[idx]);
            };
            _sound.CheckedChanged += delegate
            {
                if (_loading) return;
                _host.SetSoundEnabled(_sound.Checked);
            };
            _homeTop.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                int count = _homeTop.SelectedIndex + 1;
                if (count >= 1 && count <= 8) _host.SetHomeTrackingTop(count);
            };
            _tray.CheckedChanged += delegate
            {
                if (_loading) return;
                _host.SetMinimizeToTray(_tray.Checked);
            };
            _autoStart.CheckedChanged += delegate
            {
                if (_loading) return;
                bool requested = _autoStart.Checked;
                try
                {
                    StartupManager.SetEnabled(requested);
                }
                catch (Exception ex)
                {
                    _loading = true;
                    _autoStart.Checked = !requested;
                    _loading = false;
                    MessageBox.Show(FindForm(), "无法修改开机启动设置：\n" + ex.Message, "工作提醒", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            _openFolder.Click += delegate { _host.OpenDataFolder(); };
            _export.Click += delegate { _host.ExportBackup(); };
            _import.Click += delegate { _host.ImportBackup(); };
            LayoutControls();
        }

        public void Rebind()
        {
            _loading = true;
            int idx = Array.IndexOf(DefaultValues, _host.Data.Settings.DefaultReminderMinutes);
            if (idx < 0) idx = 2;
            _defaultReminder.SelectedIndex = idx;
            int top = _host.Data.Settings.HomeTrackingTop;
            if (top < 1 || top > 8) top = 5;
            _homeTop.SelectedIndex = top - 1;
            _sound.Checked = _host.Data.Settings.SoundEnabled;
            _tray.Checked = _host.Data.Settings.MinimizeToTrayOnClose;
            _autoStart.Checked = StartupManager.IsEnabled();
            _loading = false;
            Invalidate();
        }

        public void RefreshSettings()
        {
            Rebind();
        }

        private int CardX { get { return 36; } }
        private int CardW { get { return Math.Max(560, Width - 72); } }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutControls();
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            LayoutControls();
        }

        private void LayoutControls()
        {
            if (_defaultReminder == null) return;
            int x = CardX;
            int w = CardW;
            _cardPrefs = new Rectangle(x, 94, w, 172);
            _cardStartup = new Rectangle(x, 280, w, 172);
            _cardData = new Rectangle(x, 466, w, 198);
            _defaultReminder.Location = new Point(_cardPrefs.Right - 28 - _defaultReminder.Width, _cardPrefs.Y + 62);
            _homeTop.Location = new Point(CardX + w - 30 - _homeTop.Width, 22);
            _sound.Location = new Point(_cardPrefs.Right - 30 - _sound.Width, _cardPrefs.Y + 119);
            _tray.Location = new Point(_cardStartup.Right - 30 - _tray.Width, _cardStartup.Y + 119);
            _autoStart.Location = new Point(_cardStartup.Right - 30 - _autoStart.Width, _cardStartup.Y + 62);
            _openFolder.Location = new Point(_cardData.X + 68, _cardData.Y + 136);
            _export.Location = new Point(_openFolder.Right + 10, _cardData.Y + 136);
            _import.Location = new Point(_export.Right + 10, _cardData.Y + 136);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            g.Clear(BackColor);
            int w = CardW;
            Ui.Text(g, "设置", Theme.Ui(23f, true), Theme.Text, new RectangleF(CardX, 12, 300, 40), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "让提醒更贴合你的工作节奏，所有偏好都会自动保存", Theme.Ui(9.3f), Theme.TextSoft, new RectangleF(CardX + 1, 51, w - 2, 26), StringAlignment.Near, StringAlignment.Center, true);
            Ui.Text(g, "首页持续跟踪显示", Theme.Ui(9f, true), Theme.TextSoft,
                new RectangleF(_homeTop.Left - 140, _homeTop.Top, 130, _homeTop.Height), StringAlignment.Far, StringAlignment.Center, false);

            DrawSection(g, _cardPrefs, Theme.IcoBell, Theme.Green, Theme.GreenSoft, "提醒偏好");
            DrawSection(g, _cardStartup, Theme.IcoSettings, Theme.Hex("#4E61B5"), Theme.Hex("#EBEEFA"), "启动与托盘");
            DrawSection(g, _cardData, Theme.IcoSave, Theme.Hex("#B37B24"), Theme.AmberSoft, "数据与备份");

            // Preferences rows
            int px = _cardPrefs.X + 68;
            DrawRowText(g, px, _cardPrefs.Y + 60, w - 68 - 28 - 244, "默认提醒时间", "新建日程时自动选中，之后可在每个日程里单独调整");
            DrawSeparator(g, px, _cardPrefs.Right - 28, _cardPrefs.Y + 111);
            DrawRowText(g, px, _cardPrefs.Y + 115, w - 68 - 28 - 70, "提醒声音", "日程到点时播放系统提示音");

            // Startup rows
            int sx = _cardStartup.X + 68;
            DrawRowText(g, sx, _cardStartup.Y + 60, w - 68 - 28 - 70, "登录 Windows 后自动启动", "开机后自动在后台守候，不错过每日提醒");
            DrawSeparator(g, sx, _cardStartup.Right - 28, _cardStartup.Y + 111);
            DrawRowText(g, sx, _cardStartup.Y + 115, w - 68 - 28 - 70, "关闭窗口时最小化到托盘", "保持后台运行；需要彻底退出时，请使用托盘菜单");

            // Data card
            int dx = _cardData.X + 68;
            Ui.Text(g, "所有日程仅保存在这台电脑上，不会上传到任何服务器。定期导出备份，换机或重装更安心。", Theme.Ui(8.8f), Theme.TextSoft,
                new RectangleF(dx, _cardData.Y + 51, w - 68 - 28, 24), StringAlignment.Near, StringAlignment.Center, true);
            RectangleF pathBox = new RectangleF(dx, _cardData.Y + 82, w - 68 - 28, 40);
            Ui.FillRounded(g, pathBox, 10f, Theme.Field);
            Ui.DrawRounded(g, new RectangleF(pathBox.X + 0.5f, pathBox.Y + 0.5f, pathBox.Width - 1f, pathBox.Height - 1f), 10f, Theme.Hex("#ECE7DC"), 1f);
            Ui.Icon(g, Theme.IcoSave, 9.5f, Theme.Green, pathBox.X + 12, pathBox.Y + 9, 22, 22);
            Ui.Text(g, DataStore.DataFile, Theme.Ui(8.6f), Theme.TextSoft, new RectangleF(pathBox.X + 40, pathBox.Y, pathBox.Width - 144, pathBox.Height), StringAlignment.Near, StringAlignment.Center, true);
            RectangleF localPill = new RectangleF(pathBox.Right - 92, pathBox.Y + 9, 78, 22);
            Ui.FillRounded(g, localPill, 11f, Theme.GreenSoft);
            Ui.Circle(g, localPill.X + 12, localPill.Y + 11, 2.4f, Theme.Green);
            Ui.Text(g, "仅本机", Theme.Ui(7.8f, true), Theme.GreenDark, new RectangleF(localPill.X + 19, localPill.Y, localPill.Width - 22, localPill.Height), StringAlignment.Near, StringAlignment.Center, false);

            // Footer
            Ui.Text(g, "工作提醒  v" + Program.Version + "   ·   把重要的事，放在心上", Theme.Ui(8.2f), Theme.TextMuted,
                new RectangleF(CardX, _cardData.Bottom + 12, w, 24), StringAlignment.Center, StringAlignment.Center, false);
        }

        private void DrawSection(Graphics g, Rectangle card, int icon, Color iconColor, Color iconBg, string title)
        {
            Ui.FillRounded(g, card, 20f, Theme.Card);
            Ui.DrawRounded(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f), 20f, Theme.CardBorder, 1f);
            Ui.Circle(g, card.X + 41, card.Y + 34, 17f, iconBg);
            Ui.Icon(g, icon, 10.5f, iconColor, card.X + 24, card.Y + 17, 34, 34);
            Ui.Text(g, title, Theme.Ui(12.3f, true), Theme.Text, new RectangleF(card.X + 68, card.Y + 19, 360, 30), StringAlignment.Near, StringAlignment.Center, false);
        }

        private void DrawRowText(Graphics g, int x, int y, int width, string title, string desc)
        {
            Ui.Text(g, title, Theme.Ui(9.3f, true), Theme.Text, new RectangleF(x, y, Math.Max(80, width), 22), StringAlignment.Near, StringAlignment.Center, true);
            Ui.Text(g, desc, Theme.Ui(8.3f), Theme.TextMuted, new RectangleF(x, y + 20, Math.Max(80, width), 20), StringAlignment.Near, StringAlignment.Center, true);
        }

        private void DrawSeparator(Graphics g, int x1, int x2, int y)
        {
            using (Pen p = new Pen(Theme.Divider, 1f)) g.DrawLine(p, x1, y, x2, y);
        }
    }
}
