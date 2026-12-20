using System;
using System.Drawing;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Quick four-quadrant priority picker. Choosing a tile saves immediately.</summary>
    public class QuadrantDialog : Form
    {
        private readonly ScheduleItem _item;
        private readonly UiButton _cancel;
        private readonly UiButton _close;
        private int _hover = -1;
        public TrackingQuadrant ResultQuadrant { get; private set; }

        public QuadrantDialog(ScheduleItem item)
        {
            _item = item;
            ResultQuadrant = TrackingPriority.Of(item);
            Text = "标记四象限";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Card;
            ClientSize = new Size(540, 456);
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

            _cancel = new UiButton();
            _cancel.Kind = UiButtonKind.Secondary;
            _cancel.Text = "取消";
            _cancel.BackColor = Theme.Card;
            _cancel.Location = new Point(414, 407);
            _cancel.Size = new Size(88, 34);
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancel);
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

        private static Rectangle TileRect(int index)
        {
            int col = index % 2;
            int row = index / 2;
            return new Rectangle(36 + col * 240, 136 + row * 130, 228, 118);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = -1;
            for (int i = 0; i < 4; i++) if (TileRect(i).Contains(e.Location)) hit = i;
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < 4; i++)
            {
                if (!TileRect(i).Contains(e.Location)) continue;
                ResultQuadrant = (TrackingQuadrant)(i + 1);
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            Ui.Circle(g, 59f, 45f, 22f, Theme.AmberSoft);
            Ui.Icon(g, Theme.IcoFlag, 14f, Theme.Hex("#B97819"), 38f, 24f, 42f, 42f);
            Ui.Text(g, "标记四象限", Theme.Ui(17f, true), Theme.Text, new RectangleF(94, 19, 360, 34), StringAlignment.Near, StringAlignment.Center, false);
            TrackingQuadrant current = TrackingPriority.Of(_item);
            Ui.Text(g, _item.Title + "  ·  当前 " + TrackingPriority.Badge(current), Theme.Ui(8.8f), Theme.TextMuted, new RectangleF(94, 51, ClientSize.Width - 150, 22), StringAlignment.Near, StringAlignment.Center, true);
            using (Pen p = new Pen(Theme.Divider, 1f))
            {
                g.DrawLine(p, 0, 92, ClientSize.Width, 92);
                g.DrawLine(p, 0, 402, ClientSize.Width, 402);
            }
            Ui.Text(g, "重要 × 紧急：点击一个象限即可保存，之后可随时重新调整", Theme.Ui(8.8f), Theme.TextSoft, new RectangleF(38, 102, 470, 24), StringAlignment.Near, StringAlignment.Center, true);

            for (int i = 0; i < 4; i++)
            {
                TrackingQuadrant q = (TrackingQuadrant)(i + 1);
                Rectangle r = TileRect(i);
                bool hover = _hover == i;
                bool selected = q == current;
                Color main = TrackingPriority.Accent(q);
                Color dark = TrackingPriority.Dark(q);
                Color soft = TrackingPriority.Soft(q);
                Color bg = hover ? Theme.Mix(soft, main, 0.15f) : soft;
                Ui.FillRounded(g, r, 16f, bg);
                Ui.DrawRounded(g, new RectangleF(r.X + 0.8f, r.Y + 0.8f, r.Width - 1.6f, r.Height - 1.6f), 16f,
                    selected ? main : Theme.Mix(main, Color.White, 0.58f), selected ? 2f : 1.1f);
                Ui.Text(g, "Q" + (i + 1), Theme.Num(10.5f, true), main, new RectangleF(r.X + 18, r.Y + 13, 66, 23), StringAlignment.Near, StringAlignment.Center, false);
                Ui.Text(g, TrackingPriority.Name(q), Theme.Ui(11.3f, true), dark, new RectangleF(r.X + 18, r.Y + 37, r.Width - 36, 28), StringAlignment.Near, StringAlignment.Center, false);
                Ui.Text(g, TrackingPriority.Advice(q), Theme.Ui(8.4f), Theme.TextSoft, new RectangleF(r.X + 18, r.Y + 69, r.Width - 32, 24), StringAlignment.Near, StringAlignment.Center, true);
                if (selected)
                {
                    Ui.Circle(g, r.Right - 29f, r.Y + 26f, 9f, main);
                    Ui.Icon(g, Theme.IcoCheck, 5.8f, Color.White, r.Right - 39f, r.Y + 16f, 20f, 20f);
                }
            }
            Ui.Text(g, "排序由左侧手柄拖动调整，四象限用于标识优先级性质", Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(38, 407, 350, 34), StringAlignment.Near, StringAlignment.Center, true);
            Ui.DrawRounded(g, new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f), 16f, Theme.FieldBorder, 1f);
        }
    }
}
