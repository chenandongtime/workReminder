using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WorkReminder
{
    public enum PopupAction
    {
        None,
        Completed,
        Snoozed,
        Dismissed
    }

    public class PopupResult
    {
        public PopupAction Action;
        public int SnoozeMinutes;
    }

    /// <summary>Top-most reminder card shown at the corner of the desktop when a schedule is due.</summary>
    public class ReminderPopup : Form
    {
        private readonly AlertInstance _alert;
        private readonly UiButton _snooze;
        private readonly UiButton _complete;
        private readonly Timer _fade;
        private bool _hoverClose;
        private bool _finished;
        private DropdownPopup _snoozeMenu;
        private const int HeaderHeight = 102;

        public PopupResult Result { get; private set; }

        public ReminderPopup(AlertInstance alert)
        {
            _alert = alert;
            Result = new PopupResult();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.Card;
            ClientSize = new Size(440, 286);
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Opacity = 0.01;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

            Rectangle wa = Screen.FromPoint(Control.MousePosition).WorkingArea;
            Location = new Point(wa.Right - Width - 24, wa.Bottom - Height - 24);

            _snooze = new UiButton();
            _snooze.Kind = UiButtonKind.Secondary;
            _snooze.Text = "稍后提醒";
            _snooze.IconCode = Theme.IcoClock;
            _snooze.FontSize = 9.2f;
            _snooze.BackColor = Theme.Card;
            _snooze.Location = new Point(134, ClientSize.Height - 62);
            _snooze.Size = new Size(138, 42);
            _snooze.Click += delegate { OpenSnoozeMenu(); };
            Controls.Add(_snooze);

            _complete = new UiButton();
            _complete.Kind = UiButtonKind.Primary;
            _complete.Text = "完成";
            _complete.IconCode = Theme.IcoCheck;
            _complete.FontSize = 9.4f;
            _complete.BackColor = Theme.Card;
            _complete.Location = new Point(284, ClientSize.Height - 62);
            _complete.Size = new Size(132, 42);
            _complete.Click += delegate { Finish(PopupAction.Completed, 0); };
            Controls.Add(_complete);

            _fade = new Timer();
            _fade.Interval = 16;
            _fade.Tick += delegate
            {
                double next = Opacity + 0.14;
                if (next >= 1.0) { Opacity = 1.0; _fade.Stop(); }
                else Opacity = next;
            };
        }

        private Rectangle CloseRect { get { return new Rectangle(ClientSize.Width - 48, 18, 32, 32); } }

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
            _fade.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_finished && e.CloseReason == CloseReason.UserClosing)
            {
                Result = new PopupResult();
                Result.Action = PopupAction.Dismissed;
                _finished = true;
            }
            _fade.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _fade.Dispose();
            base.OnFormClosed(e);
        }

        private void Finish(PopupAction action, int minutes)
        {
            if (_finished) return;
            _finished = true;
            Result = new PopupResult();
            Result.Action = action;
            Result.SnoozeMinutes = minutes;
            _fade.Stop();
            Close();
        }

        private void OpenSnoozeMenu()
        {
            if (_snoozeMenu != null) return;
            int[] mins = new int[] { 5, 10, 15, 30, 60 };
            System.Collections.Generic.List<SelectOption> opts = new System.Collections.Generic.List<SelectOption>();
            for (int i = 0; i < mins.Length; i++) opts.Add(new SelectOption(mins[i] + " 分钟后再提醒"));
            DropdownPopup pop = new DropdownPopup(opts, -1, 168, 5);
            Rectangle scr = _snooze.RectangleToScreen(_snooze.ClientRectangle);
            Rectangle wa = Screen.FromRectangle(scr).WorkingArea;
            int x = scr.Left;
            int y = scr.Top - pop.Height - 6;
            if (y < wa.Top) y = scr.Bottom + 6;
            pop.Location = new Point(x, y);
            pop.ItemChosen += delegate(int idx) { Finish(PopupAction.Snoozed, mins[idx]); };
            pop.FormClosed += delegate { _snoozeMenu = null; };
            _snoozeMenu = pop;
            pop.Show(this);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool h = CloseRect.Contains(e.Location);
            if (h != _hoverClose)
            {
                _hoverClose = h;
                Cursor = h ? Cursors.Hand : Cursors.Default;
                Invalidate(CloseRect);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverClose) { _hoverClose = false; Invalidate(CloseRect); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && CloseRect.Contains(e.Location))
            {
                Finish(PopupAction.Dismissed, 0);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (_snoozeMenu == null) Finish(PopupAction.Dismissed, 0);
                return true;
            }
            if (keyData == Keys.Enter)
            {
                if (_snoozeMenu == null) Finish(PopupAction.Completed, 0);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            g.Clear(Theme.Card);
            RectangleF header = new RectangleF(0, 0, ClientSize.Width, HeaderHeight);
            using (GraphicsPath hp = Ui.Rounded(new RectangleF(-18, -18, ClientSize.Width + 36, HeaderHeight + 36), 28f))
            using (LinearGradientBrush b = new LinearGradientBrush(header, Theme.Hex("#155044"), Theme.Hex("#0E3A32"), 8f))
            {
                g.SetClip(new RectangleF(0, 0, ClientSize.Width, HeaderHeight));
                g.FillPath(b, hp);
                g.ResetClip();
            }
            // Decorative translucent rings on the header.
            using (Pen p = new Pen(Color.FromArgb(24, 255, 255, 255), 18f))
            {
                g.DrawEllipse(p, ClientSize.Width - 106, -64, 150, 150);
                g.DrawEllipse(p, ClientSize.Width - 48, 46, 86, 86);
            }
            Ui.DrawAppBadge(g, new RectangleF(24, 25, 49, 49));
            Ui.Text(g, _alert.FromSnooze ? "日程提醒 · 再次提醒" : "日程提醒", Theme.Ui(8.5f, true), Theme.Hex("#B9E5D6"),
                new RectangleF(89, 20, 260, 20), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, _alert.Item.Title, Theme.Ui(14.5f, true), Color.White, new RectangleF(89, 43, ClientSize.Width - 89 - 56, 34), StringAlignment.Near, StringAlignment.Center, true);
            if (_hoverClose) Ui.Circle(g, CloseRect.X + CloseRect.Width / 2f, CloseRect.Y + CloseRect.Height / 2f, 15f, Color.FromArgb(48, 255, 255, 255));
            Ui.Icon(g, Theme.IcoClose, 9.5f, Color.White, CloseRect.X, CloseRect.Y, CloseRect.Width, CloseRect.Height);

            // Time line.
            Ui.Icon(g, Theme.IcoClock, 11.5f, Theme.Coral, 24, 122, 24, 24);
            string when = Catalog.FriendlyDate(_alert.Occurrence, DateTime.Today) + " " + Catalog.WeekShort[(int)_alert.Occurrence.DayOfWeek] + " · " + _alert.Occurrence.ToString("HH:mm") + " 开始";
            Ui.Text(g, when, Theme.Ui(10f, true), Theme.Text, new RectangleF(55, 121, 270, 26), StringAlignment.Near, StringAlignment.Center, true);
            Theme.CatColor cc = Theme.Cat(_alert.Item.Category);
            string cname = Catalog.CategoryName(_alert.Item.Category);
            float pillW = 28f + Ui.Measure(g, cname, Theme.Ui(8.3f, true));
            if (pillW < 64f) pillW = 64f;
            RectangleF pill = new RectangleF(ClientSize.Width - 24 - pillW, 121, pillW, 26);
            Ui.FillRounded(g, pill, 13f, cc.Soft);
            Ui.Circle(g, pill.X + 14, pill.Y + 13, 3.4f, cc.Main);
            Ui.Text(g, cname, Theme.Ui(8.3f, true), cc.Dark, new RectangleF(pill.X + 22, pill.Y, pill.Width - 26, pill.Height), StringAlignment.Near, StringAlignment.Center, false);

            string notes = (_alert.Item.Notes ?? "").Trim();
            if (notes.Length > 0)
            {
                Ui.Text(g, notes, Theme.Ui(9.2f), Theme.TextSoft, new RectangleF(24, 158, ClientSize.Width - 48, 46), StringAlignment.Near, StringAlignment.Near, true, true);
            }
            else
            {
                string hint = _alert.Item.Important ? "重要日程 · 处理后点击「完成」，或稍后再提醒你。" : "处理好后点击「完成」，也可以稍后再提醒你。";
                Ui.Text(g, hint, Theme.Ui(9.1f), Theme.TextMuted, new RectangleF(24, 158, ClientSize.Width - 48, 42), StringAlignment.Near, StringAlignment.Near, true, true);
            }
            Ui.DrawRounded(g, new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f), 16f, Theme.FieldBorder, 1f);
        }
    }
}
