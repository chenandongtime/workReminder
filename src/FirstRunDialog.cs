using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>First-launch storage choice: use the recommended profile folder or pick another folder.</summary>
    public class FirstRunDialog : Form
    {
        private readonly UiButton _useDefault;
        private readonly UiButton _chooseOther;
        private readonly UiButton _close;
        public string ResultDirectory { get; private set; }

        public FirstRunDialog()
        {
            ResultDirectory = "";
            Text = "欢迎使用工作提醒";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            BackColor = Theme.Card;
            ClientSize = new Size(620, 472);
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Ui(9.5f);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

            _close = new UiButton();
            _close.Kind = UiButtonKind.Ghost;
            _close.Text = "";
            _close.IconCode = Theme.IcoClose;
            _close.FontSize = 9.5f;
            _close.Radius = 17f;
            _close.Size = new Size(34, 34);
            _close.Location = new Point(ClientSize.Width - 54, 20);
            _close.BackColor = Theme.Card;
            _close.TabStop = false;
            _close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_close);

            _useDefault = new UiButton();
            _useDefault.Kind = UiButtonKind.Primary;
            _useDefault.Text = "使用默认位置";
            _useDefault.IconCode = Theme.IcoCheck;
            _useDefault.FontSize = 9.3f;
            _useDefault.Size = new Size(168, 44);
            _useDefault.Location = new Point(ClientSize.Width - 38 - _useDefault.Width, 404);
            _useDefault.BackColor = Theme.Card;
            _useDefault.Click += delegate
            {
                ResultDirectory = DataStore.DefaultDataDirectory;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_useDefault);

            _chooseOther = new UiButton();
            _chooseOther.Kind = UiButtonKind.Secondary;
            _chooseOther.Text = "选择其他位置…";
            _chooseOther.IconCode = Theme.IcoFolder;
            _chooseOther.FontSize = 9.2f;
            _chooseOther.Size = new Size(186, 44);
            _chooseOther.Location = new Point(_useDefault.Left - 12 - _chooseOther.Width, 404);
            _chooseOther.BackColor = Theme.Card;
            _chooseOther.Click += delegate { ChooseOtherDirectory(); };
            Controls.Add(_chooseOther);
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _useDefault.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ChooseOtherDirectory()
        {
            string start = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(start) || !Directory.Exists(start)) start = DataStore.DefaultDataDirectory;
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "选择工作提醒保存数据的文件夹（数据只会保存在这台电脑上）";
                fbd.ShowNewFolderButton = true;
                fbd.SelectedPath = start;
                if (fbd.ShowDialog(this) != DialogResult.OK) return;
                string chosen = fbd.SelectedPath;
                string error = DataStore.ValidateDataDirectory(chosen);
                if (error != null)
                {
                    MessageBox.Show(this, error, "无法使用这个位置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ResultDirectory = Path.GetFullPath(chosen.Trim().Trim('"'));
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            Ui.DrawAppBadge(g, new RectangleF(38, 27, 42, 42));
            Ui.Text(g, "欢迎使用工作提醒", Theme.Ui(18f, true), Theme.Text, new RectangleF(96, 22, 430, 34), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "先选一个存放日程的位置。数据只保存在这台电脑上。", Theme.Ui(8.9f), Theme.TextMuted, new RectangleF(96, 54, 460, 22), StringAlignment.Near, StringAlignment.Center, true);
            using (Pen p = new Pen(Theme.Divider, 1f))
            {
                g.DrawLine(p, 0, 92, ClientSize.Width, 92);
                g.DrawLine(p, 0, 390, ClientSize.Width, 390);
            }

            Ui.Text(g, "默认存储位置", Theme.Ui(9.2f, true), Theme.GreenDark, new RectangleF(38, 108, 160, 22), StringAlignment.Near, StringAlignment.Center, false);
            RectangleF recommended = new RectangleF(162, 109, 62, 20);
            Ui.FillRounded(g, recommended, 10f, Theme.GreenSoft);
            Ui.Text(g, "推荐", Theme.Ui(7.7f, true), Theme.GreenDark, recommended, StringAlignment.Center, StringAlignment.Center, false);
            RectangleF def = new RectangleF(38, 138, 544, 102);
            Ui.FillRounded(g, def, 15f, Theme.Hex("#F4F8F5"));
            Ui.DrawRounded(g, new RectangleF(def.X + 0.5f, def.Y + 0.5f, def.Width - 1f, def.Height - 1f), 15f, Theme.GreenBorder, 1f);
            Ui.Circle(g, 73f, 188f, 21f, Theme.GreenSoft);
            Ui.Icon(g, Theme.IcoSave, 12f, Theme.Green, 54f, 169f, 38f, 38f);
            Ui.Text(g, "当前用户的应用数据目录", Theme.Ui(9.8f, true), Theme.Text, new RectangleF(108, 150, 440, 24), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "%APPDATA%\\WorkReminder", Theme.Ui(8.8f, true), Theme.GreenDark, new RectangleF(108, 175, 444, 24), StringAlignment.Near, StringAlignment.Center, true);
            Ui.Text(g, "无需额外设置，推荐大多数用户使用。数据、自动备份都保存在这里。", Theme.Ui(8.4f), Theme.TextSoft, new RectangleF(108, 200, 440, 24), StringAlignment.Near, StringAlignment.Center, true);

            RectangleF custom = new RectangleF(38, 256, 544, 86);
            Ui.FillRounded(g, custom, 15f, Theme.Field);
            Ui.DrawRounded(g, new RectangleF(custom.X + 0.5f, custom.Y + 0.5f, custom.Width - 1f, custom.Height - 1f), 15f, Theme.Hex("#E8E1D4"), 1f);
            Ui.Circle(g, 72f, 298f, 19f, Theme.AmberSoft);
            Ui.Icon(g, Theme.IcoFolder, 11.5f, Theme.Hex("#B37B24"), 54f, 280f, 36f, 36f);
            Ui.Text(g, "也可以自己选择保存位置", Theme.Ui(9.7f, true), Theme.Text, new RectangleF(106, 267, 438, 24), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "适合放到其他磁盘、同步文件夹或便携目录。点击下方「选择其他位置…」指定文件夹；", Theme.Ui(8.4f), Theme.TextSoft, new RectangleF(106, 291, 446, 22), StringAlignment.Near, StringAlignment.Center, true);
            Ui.Text(g, "数据不会上传到网络。已有工作提醒数据的位置也可以直接选用。", Theme.Ui(8.4f), Theme.TextSoft, new RectangleF(106, 311, 446, 22), StringAlignment.Near, StringAlignment.Center, true);

            Ui.Icon(g, Theme.IcoInfo, 8.2f, Theme.TextMuted, 39f, 358f, 20f, 20f);
            Ui.Text(g, "之后可在「设置 → 数据与备份」查看当前数据文件的实际位置。", Theme.Ui(8.3f), Theme.TextMuted, new RectangleF(64, 354, 500, 26), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Circle(g, 46f, 427f, 3.1f, Theme.Green);
            Ui.Text(g, "仅保存在本机 · 不联网", Theme.Ui(8.4f, true), Theme.TextSoft, new RectangleF(57, 404, 156, 44), StringAlignment.Near, StringAlignment.Center, false);
            Ui.DrawRounded(g, new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f), 16f, Theme.FieldBorder, 1f);
        }
    }
}
