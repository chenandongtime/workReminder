using System;
using System.Drawing;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Modal journal editor: set progress 0-100 and optionally record what moved or blocked the task.</summary>
    public class ProgressUpdateDialog : Form
    {
        private readonly ScheduleItem _item;
        private readonly int _initialProgress;
        private readonly UiSlider _slider;
        private readonly UiTextInput _note;
        private readonly UiButton _save;
        private readonly UiButton _cancel;
        private readonly UiButton _close;
        private string _error = "";
        private int _hoverChip = -1;
        private static readonly int[] Presets = new int[] { 0, 25, 50, 75, 100 };
        private Theme.CatColor _cc;

        public int ResultProgress { get; private set; }
        public string ResultNote { get; private set; }

        public ProgressUpdateDialog(ScheduleItem item)
        {
            _item = item;
            _initialProgress = Math.Max(0, Math.Min(100, item.TrackingProgress));
            _cc = Theme.Cat(item.Category);
            ResultNote = "";
            Text = "更新进展";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Card;
            ClientSize = new Size(560, 512);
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

            _slider = new UiSlider();
            _slider.BackColor = Theme.Card;
            _slider.Location = new Point(36, 184);
            _slider.Size = new Size(488, 38);
            _slider.AccentColor = _cc.Main;
            _slider.Value = _initialProgress;
            _slider.ValueChanged += delegate { ClearError(); Invalidate(); };
            Controls.Add(_slider);

            _note = new UiTextInput(true);
            _note.BackColor = Theme.Card;
            _note.Location = new Point(38, 296);
            _note.Size = new Size(484, 88);
            _note.MaxLength = 500;
            _note.Placeholder = "这次推进了什么？遇到了什么阻碍？下一步打算怎么做…";
            _note.ValueChanged += delegate { ClearError(); };
            Controls.Add(_note);

            _cancel = new UiButton();
            _cancel.Kind = UiButtonKind.Secondary;
            _cancel.Text = "取消";
            _cancel.BackColor = Theme.Card;
            _cancel.Location = new Point(280, 448);
            _cancel.Size = new Size(96, 42);
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancel);

            _save = new UiButton();
            _save.Kind = UiButtonKind.Primary;
            _save.Text = "保存进展";
            _save.IconCode = Theme.IcoCheck;
            _save.BackColor = Theme.Card;
            _save.Location = new Point(386, 448);
            _save.Size = new Size(136, 42);
            _save.Click += delegate { TrySave(); };
            Controls.Add(_save);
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
            _slider.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Enter) || keyData == (Keys.Control | Keys.S))
            {
                TrySave();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ClearError()
        {
            if (_error.Length > 0)
            {
                _error = "";
                Invalidate();
            }
        }

        private void TrySave()
        {
            int value = _slider.Value;
            string note = _note.Value.Trim();
            if (value == _initialProgress && note.Length == 0)
            {
                _error = "请调整进度，或填写一条进展说明";
                Invalidate();
                _slider.Focus();
                return;
            }
            ResultProgress = value;
            ResultNote = note;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static Rectangle ChipRect(int index)
        {
            return new Rectangle(38 + index * 65, 230, 58, 28);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = -1;
            for (int i = 0; i < Presets.Length; i++) if (ChipRect(i).Contains(e.Location)) hit = i;
            if (hit != _hoverChip)
            {
                _hoverChip = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverChip != -1) { _hoverChip = -1; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < Presets.Length; i++)
            {
                if (ChipRect(i).Contains(e.Location))
                {
                    _slider.Value = Presets[i];
                    _slider.Focus();
                    return;
                }
            }
        }

        private string StatusText(int value)
        {
            if (value <= 0) return "尚未开始";
            if (value >= 100) return "已完成";
            return "持续推进中";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            Ui.Circle(g, 59f, 45f, 22f, _cc.Soft);
            Ui.Icon(g, Theme.IcoSync, 14f, _cc.Dark, 38f, 24f, 42f, 42f);
            Ui.Text(g, "更新进展", Theme.Ui(17f, true), Theme.Text, new RectangleF(94, 19, 360, 34), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, _item.Title + "  ·  " + Catalog.CategoryName(_item.Category), Theme.Ui(8.8f), Theme.TextMuted,
                new RectangleF(94, 51, ClientSize.Width - 150, 22), StringAlignment.Near, StringAlignment.Center, true);
            using (Pen p = new Pen(Theme.Divider, 1f))
            {
                g.DrawLine(p, 0, 92, ClientSize.Width, 92);
                g.DrawLine(p, 0, 432, ClientSize.Width, 432);
            }

            int value = _slider.Value;
            Ui.Text(g, "完成进度", Theme.Ui(9f, true), Theme.Text, new RectangleF(38, 103, 180, 22), StringAlignment.Near, StringAlignment.Center, false);
            Color bigColor = value >= 100 ? Theme.Green : (value <= 0 ? Theme.TextSoft : _cc.Dark);
            Ui.Text(g, value + "%", Theme.Num(28f, true), bigColor, new RectangleF(37, 124, 220, 48), StringAlignment.Near, StringAlignment.Center, false);
            string status = StatusText(value);
            Font sf = Theme.Ui(8.7f, true);
            float sw = Ui.Measure(g, status, sf) + 28f;
            RectangleF pill = new RectangleF(ClientSize.Width - 38 - sw, 134, sw, 28);
            Color pillBg = value >= 100 ? Theme.GreenSoft : (value <= 0 ? Theme.Hex("#F1EFE9") : _cc.Soft);
            Color pillFg = value >= 100 ? Theme.GreenDark : (value <= 0 ? Theme.TextMuted : _cc.Dark);
            Ui.FillRounded(g, pill, 14f, pillBg);
            Ui.Circle(g, pill.X + 13, pill.Y + 14, 3f, value >= 100 ? Theme.Green : (value <= 0 ? Theme.TextMuted : _cc.Main));
            Ui.Text(g, status, sf, pillFg, new RectangleF(pill.X + 21, pill.Y, pill.Width - 24, pill.Height), StringAlignment.Near, StringAlignment.Center, false);

            for (int i = 0; i < Presets.Length; i++)
            {
                Rectangle r = ChipRect(i);
                bool selected = value == Presets[i];
                bool hover = _hoverChip == i;
                Color bg = selected ? _cc.Soft : (hover ? Theme.Hex("#F2EFE7") : Theme.Field);
                Ui.FillRounded(g, r, 14f, bg);
                if (selected) Ui.DrawRounded(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), 14f, Theme.Mix(_cc.Main, Color.White, 0.25f), 1.1f);
                Ui.Text(g, Presets[i] + "%", Theme.Num(8.5f, selected), selected ? _cc.Dark : Theme.TextSoft, new RectangleF(r.X, r.Y, r.Width, r.Height), StringAlignment.Center, StringAlignment.Center, false);
            }
            Ui.Text(g, "拖动滑块或点击快捷比例", Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(370, 230, 152, 28), StringAlignment.Far, StringAlignment.Center, true);

            Ui.Text(g, "进展说明", Theme.Ui(9f, true), Theme.Text, new RectangleF(38, 273, 120, 20), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "选填 · 记录本次进展、阻碍或下一步计划", Theme.Ui(8.3f), Theme.TextMuted, new RectangleF(116, 273, 380, 20), StringAlignment.Near, StringAlignment.Center, false);
            if (_error.Length > 0)
            {
                Ui.Circle(g, 45f, 402f, 3f, Theme.Coral);
                Ui.Text(g, _error, Theme.Ui(8.7f), Theme.Danger, new RectangleF(54, 391, 440, 22), StringAlignment.Near, StringAlignment.Center, false);
            }
            Ui.Text(g, "每次更新都会自动记录时间", Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(38, 448, 230, 42), StringAlignment.Near, StringAlignment.Center, false);
            Ui.DrawRounded(g, new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f), 16f, Theme.FieldBorder, 1f);
        }
    }
}
