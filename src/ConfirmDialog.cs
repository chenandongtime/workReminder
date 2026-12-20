using System;
using System.Drawing;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Small branded confirmation dialog for destructive or data-replacing actions.</summary>
    public class ConfirmDialog : Form
    {
        private readonly string _title;
        private readonly string _message;
        private readonly bool _danger;
        private readonly int _icon;

        private ConfirmDialog(string title, string message, string confirmText, bool danger, int icon)
        {
            _title = title;
            _message = message;
            _danger = danger;
            _icon = icon;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Card;
            ClientSize = new Size(448, 238);
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = title;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

            UiButton cancel = new UiButton();
            cancel.Kind = UiButtonKind.Secondary;
            cancel.Text = "取消";
            cancel.BackColor = Theme.Card;
            cancel.Size = new Size(92, 42);
            cancel.Location = new Point(ClientSize.Width - 36 - 128 - 10 - 92, ClientSize.Height - 62);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            UiButton ok = new UiButton();
            ok.Kind = danger ? UiButtonKind.Warm : UiButtonKind.Primary;
            ok.Text = confirmText;
            ok.BackColor = Theme.Card;
            ok.Size = new Size(128, 42);
            ok.Location = new Point(ClientSize.Width - 36 - 128, ClientSize.Height - 62);
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(ok);
        }

        public static bool Ask(IWin32Window owner, string title, string message, string confirmText, bool danger, int icon = Theme.IcoInfo)
        {
            using (ConfirmDialog d = new ConfirmDialog(title, message, confirmText, danger, icon))
            {
                return d.ShowDialog(owner) == DialogResult.OK;
            }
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
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }
            if (keyData == Keys.Enter)
            {
                DialogResult = DialogResult.OK;
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            Color tone = _danger ? Theme.Danger : Theme.Green;
            Color soft = _danger ? Theme.DangerSoft : Theme.GreenSoft;
            Ui.Circle(g, 62f, 60f, 27f, soft);
            Ui.Icon(g, _icon, 15f, tone, 35f, 33f, 54f, 54f);
            Ui.Text(g, _title, Theme.Ui(15f, true), Theme.Text, new RectangleF(104, 29, ClientSize.Width - 136, 34), StringAlignment.Near, StringAlignment.Center, true);
            Ui.Text(g, _message, Theme.Ui(9.4f), Theme.TextSoft, new RectangleF(104, 70, ClientSize.Width - 140, 100), StringAlignment.Near, StringAlignment.Near, true, true);
            using (Pen p = new Pen(Theme.Divider, 1f)) g.DrawLine(p, 0, ClientSize.Height - 86, ClientSize.Width, ClientSize.Height - 86);
            Ui.DrawRounded(g, new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f), 16f, Theme.FieldBorder, 1f);
        }
    }
}
