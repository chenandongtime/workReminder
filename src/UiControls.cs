using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WorkReminder
{
    public enum UiButtonKind
    {
        Primary,
        Soft,
        Secondary,
        Ghost,
        Danger,
        Warm
    }

    /// <summary>Owner-drawn rounded button with hover/pressed states and an optional icon.</summary>
    public class UiButton : Control
    {
        private bool _hover;
        private bool _pressed;
        public UiButtonKind Kind { get; set; }
        public int IconCode { get; set; }
        public float Radius { get; set; }
        public float FontSize { get; set; }

        public UiButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            ForeColor = Color.White;
            Font = Theme.Ui(9.5f, true);
            Kind = UiButtonKind.Primary;
            Radius = 12f;
            FontSize = 9.5f;
            Cursor = Cursors.Hand;
            TabStop = true;
            Size = new Size(120, 44);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                if (Enabled) OnClick(EventArgs.Empty);
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            Color back, fore, border = Color.Empty;
            switch (Kind)
            {
                case UiButtonKind.Primary:
                    back = _pressed ? Theme.GreenDark : (_hover ? Theme.GreenHover : Theme.Green);
                    fore = Color.White;
                    break;
                case UiButtonKind.Warm:
                    back = _pressed ? Theme.Hex("#D85C41") : (_hover ? Theme.Hex("#F07C5F") : Theme.Coral);
                    fore = Color.White;
                    break;
                case UiButtonKind.Soft:
                    back = _pressed ? Theme.Hex("#D3E9DF") : (_hover ? Theme.Hex("#DDF0E8") : Theme.GreenSoft);
                    fore = Theme.GreenDark;
                    break;
                case UiButtonKind.Secondary:
                    back = _pressed ? Theme.Hex("#F0EDE5") : (_hover ? Theme.CardSoft : Theme.Card);
                    fore = Theme.Text;
                    border = _hover ? Theme.Hex("#D6D0C3") : Theme.FieldBorder;
                    break;
                case UiButtonKind.Danger:
                    back = _pressed ? Theme.Hex("#F6DAD4") : (_hover ? Theme.Hex("#FCE3DE") : Color.Empty);
                    fore = Theme.Danger;
                    break;
                default:
                    back = _pressed ? Theme.Hex("#ECE8DE") : (_hover ? Theme.Hex("#F1EEE6") : Color.Empty);
                    fore = Theme.TextSoft;
                    break;
            }
            if (!Enabled)
            {
                back = Kind == UiButtonKind.Primary || Kind == UiButtonKind.Warm ? Theme.Hex("#9DB6AE") : Theme.Hex("#EEECE6");
                fore = Kind == UiButtonKind.Primary || Kind == UiButtonKind.Warm ? Color.White : Theme.TextFaint;
                border = Color.Empty;
            }
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (back != Color.Empty) Ui.FillRounded(g, r, Radius, back);
            if (border != Color.Empty) Ui.DrawRounded(g, r, Radius, border, 1f);
            if (Focused && ShowFocusCues)
            {
                Ui.DrawRounded(g, RectangleF.Inflate(r, -3f, -3f), Math.Max(2f, Radius - 2f), Theme.Alpha(fore, 95), 1f);
            }
            Font f = Theme.Ui(FontSize, true);
            SizeF ts = Text.Length > 0 ? Ui.MeasureBox(g, Text, f) : SizeF.Empty;
            float iconSize = IconCode != 0 ? f.GetHeight(g) * 1.02f : 0f;
            float gap = (IconCode != 0 && Text.Length > 0) ? 7f : 0f;
            float total = iconSize + gap + ts.Width;
            float sx = (Width - total) / 2f;
            if (IconCode != 0)
            {
                Ui.Icon(g, IconCode, FontSize + 0.5f, fore, sx - 1f, (Height - iconSize) / 2f - 0.5f, iconSize + 2f, iconSize + 1f);
                sx += iconSize + gap;
            }
            if (Text.Length > 0)
            {
                float th = f.GetHeight(g);
                Ui.Text(g, Text, f, fore, new RectangleF(sx - 0.5f, (Height - th) / 2f - 0.5f, ts.Width + 4f, th + 2f),
                    StringAlignment.Near, StringAlignment.Center, false);
            }
        }
    }

    /// <summary>Small iOS-style switch drawn without native theme dependencies.</summary>
    public class UiToggle : Control
    {
        private bool _checked;
        private bool _hover;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                EventHandler h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public UiToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            Size = new Size(48, 28);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            if (Enabled) Checked = !Checked;
            base.OnClick(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                if (Enabled) Checked = !Checked;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            float pillH = 24f;
            float pillY = (Height - pillH) / 2f;
            RectangleF pill = new RectangleF((Width - 46f) / 2f, pillY, 46f, pillH);
            Color track = _checked ? (_hover ? Theme.GreenLight : Theme.Green) : (_hover ? Theme.Hex("#C5CEC7") : Theme.Hex("#D5DBD5"));
            if (!Enabled) track = _checked ? Theme.Hex("#A9C6BC") : Theme.Hex("#E4E6E2");
            Ui.FillRounded(g, pill, pillH / 2f, track);
            float knobR = 9f;
            float knobX = _checked ? pill.Right - pillH / 2f : pill.X + pillH / 2f;
            float knobY = pill.Y + pillH / 2f;
            Ui.Circle(g, knobX, knobY + 1.2f, knobR, Color.FromArgb(38, 20, 40, 34));
            Ui.Circle(g, knobX, knobY, knobR, Color.White);
            if (Focused && ShowFocusCues)
            {
                using (Pen p = new Pen(Theme.Alpha(Theme.Green, 110), 1f)) g.DrawEllipse(p, pill.X - 2, pill.Y - 2, pill.Width + 4, pill.Height + 4);
            }
        }
    }

    /// <summary>A rounded text input wrapping a native TextBox (IME friendly) with placeholder support.</summary>
    public class UiTextInput : Control
    {
        private readonly TextBox _box;
        private bool _placeholderShown;
        private bool _setting;
        private bool _hover;
        private string _placeholder = "";
        private int _leadingIcon;
        private readonly bool _multiline;

        public event EventHandler ValueChanged;

        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? "";
                if (_placeholderShown) ShowPlaceholder();
            }
        }

        public int LeadingIcon
        {
            get { return _leadingIcon; }
            set { _leadingIcon = value; LayoutBox(); Invalidate(); }
        }

        public string Value
        {
            get { return _placeholderShown ? "" : _box.Text; }
            set
            {
                string v = value ?? "";
                _setting = true;
                _placeholderShown = false;
                _box.ForeColor = Theme.Text;
                _box.Text = v;
                _setting = false;
                if (v.Length == 0 && !_box.Focused) ShowPlaceholder();
            }
        }

        public int MaxLength
        {
            get { return _box.MaxLength; }
            set { _box.MaxLength = value; }
        }

        public TextBox InnerBox { get { return _box; } }

        public UiTextInput(bool multiline = false)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            _multiline = multiline;
            BackColor = Theme.Card;
            TabStop = false;
            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.BackColor = Theme.Field;
            _box.ForeColor = Theme.Text;
            _box.Font = Theme.Ui(10f);
            _box.Multiline = multiline;
            _box.AutoSize = false;
            if (multiline)
            {
                _box.AcceptsReturn = true;
                // The native arrow scrollbar clashes with the airy design; the multiline edit still
                // scrolls automatically with the caret and mouse wheel, and stays visually clean.
                _box.ScrollBars = ScrollBars.None;
                _box.MaxLength = 4000;
            }
            else
            {
                _box.AcceptsReturn = false;
                _box.MaxLength = 160;
            }
            _box.TextChanged += BoxTextChanged;
            _box.Enter += BoxEnter;
            _box.Leave += BoxLeave;
            _box.GotFocus += delegate { Invalidate(); };
            _box.LostFocus += delegate { Invalidate(); };
            _box.MouseEnter += delegate { _hover = true; Invalidate(); };
            _box.MouseLeave += delegate { _hover = false; Invalidate(); };
            Controls.Add(_box);
            _placeholderShown = true;
        }

        private void ShowPlaceholder()
        {
            _setting = true;
            _placeholderShown = true;
            _box.ForeColor = Theme.TextMuted;
            _box.Text = _placeholder;
            _box.SelectionStart = 0;
            _setting = false;
            Invalidate();
        }

        private void BoxEnter(object sender, EventArgs e)
        {
            if (_placeholderShown)
            {
                _setting = true;
                _box.Text = "";
                _placeholderShown = false;
                _box.ForeColor = Theme.Text;
                _setting = false;
            }
            Invalidate();
        }

        private void BoxLeave(object sender, EventArgs e)
        {
            if (!_placeholderShown && _box.TextLength == 0) ShowPlaceholder();
            Invalidate();
        }

        private void BoxTextChanged(object sender, EventArgs e)
        {
            if (_setting) return;
            if (!_placeholderShown)
            {
                EventHandler h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
            Invalidate();
        }

        public void FocusInput(bool selectAll = false)
        {
            _box.Focus();
            if (selectAll) _box.SelectAll();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            LayoutBox();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); FocusInput(); }

        private void LayoutBox()
        {
            if (_box == null) return;
            if (_multiline)
            {
                _box.SetBounds(14, 10, Math.Max(10, Width - 28), Math.Max(10, Height - 20));
            }
            else
            {
                int h = _box.Font.Height + 3;
                int x = _leadingIcon != 0 ? 39 : 15;
                _box.SetBounds(x, Math.Max(1, (Height - h) / 2), Math.Max(10, Width - x - 12), h);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            bool focused = _box.Focused;
            Color border = focused ? Theme.Green : (_hover ? Theme.Hex("#C9D3CC") : Theme.FieldBorder);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Ui.FillRounded(g, r, 10f, Theme.Field);
            using (Pen p = new Pen(border, focused ? 1.6f : 1f)) g.DrawPath(p, Ui.Rounded(RectangleF.Inflate(r, -0.4f, -0.4f), 10f));
            if (_leadingIcon != 0 && !_multiline)
            {
                Ui.Icon(g, _leadingIcon, 10.5f, focused ? Theme.Green : Theme.TextMuted, 12f, (Height - 22f) / 2f, 22f, 22f);
            }
        }
    }

    public class SelectOption
    {
        public string Text;
        public Color? Swatch;
        public SelectOption(string text) { Text = text; }
        public SelectOption(string text, Color swatch) { Text = text; Swatch = swatch; }
    }

    /// <summary>Rounded dropdown; the popup is a separate owned borderless window for crisp hover states.</summary>
    public class UiSelect : Control
    {
        private readonly List<SelectOption> _items = new List<SelectOption>();
        private int _selectedIndex = -1;
        private bool _hover;
        private DropdownPopup _popup;

        public event EventHandler SelectedIndexChanged;
        public int MaxDropdownRows { get; set; }

        public IList<SelectOption> Items { get { return _items; } }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int v = _items.Count == 0 ? -1 : Math.Max(0, Math.Min(_items.Count - 1, value));
                if (_selectedIndex == v) return;
                _selectedIndex = v;
                Invalidate();
            }
        }

        public SelectOption SelectedOption
        {
            get { return _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null; }
        }

        public UiSelect()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(220, 44);
            MaxDropdownRows = 6;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                OpenDropdown();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || (e.KeyCode == Keys.Down && (e.Modifiers & Keys.Alt) == Keys.Alt) || e.KeyCode == Keys.F4)
            {
                e.Handled = true;
                OpenDropdown();
            }
            else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                if (_items.Count > 0)
                {
                    e.Handled = true;
                    int next = Math.Max(0, Math.Min(_items.Count - 1, _selectedIndex + (e.KeyCode == Keys.Up ? -1 : 1)));
                    if (next != _selectedIndex)
                    {
                        _selectedIndex = next;
                        Invalidate();
                        EventHandler h = SelectedIndexChanged;
                        if (h != null) h(this, EventArgs.Empty);
                    }
                }
            }
            base.OnKeyDown(e);
        }

        private void OpenDropdown()
        {
            if (_popup != null || _items.Count == 0) return;
            Form owner = FindForm();
            if (owner == null) return;
            DropdownPopup pop = new DropdownPopup(_items, Math.Max(0, _selectedIndex), Width, MaxDropdownRows);
            Rectangle scr = RectangleToScreen(ClientRectangle);
            Rectangle wa = Screen.FromRectangle(scr).WorkingArea;
            int x = scr.Left;
            int y = scr.Bottom + 6;
            if (x + pop.Width > wa.Right) x = wa.Right - pop.Width;
            if (y + pop.Height > wa.Bottom) y = scr.Top - pop.Height - 6;
            if (y < wa.Top) y = wa.Top + 4;
            pop.Location = new Point(x, y);
            pop.ItemChosen += delegate(int index)
            {
                _selectedIndex = index;
                Invalidate();
                EventHandler h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            };
            pop.FormClosed += delegate
            {
                _popup = null;
                Invalidate();
                if (!IsDisposed && Visible) Focus();
            };
            _popup = pop;
            pop.Show(owner);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            bool active = _popup != null;
            Color border = active ? Theme.Green : (_hover || Focused ? Theme.Hex("#C5D1C9") : Theme.FieldBorder);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Ui.FillRounded(g, r, 10f, active ? Theme.Card : Theme.Field);
            using (Pen p = new Pen(border, active ? 1.6f : 1f)) g.DrawPath(p, Ui.Rounded(RectangleF.Inflate(r, -0.4f, -0.4f), 10f));
            SelectOption opt = SelectedOption;
            float textX = 15f;
            if (opt != null)
            {
                if (opt.Swatch.HasValue)
                {
                    Ui.Circle(g, 20f, Height / 2f, 4.5f, opt.Swatch.Value);
                    textX = 32f;
                }
                Ui.Text(g, opt.Text, Theme.Ui(9.5f), Theme.Text, new RectangleF(textX, 0, Width - textX - 30f, Height), StringAlignment.Near, StringAlignment.Center, false);
            }
            Ui.Icon(g, Theme.IcoDown, 8.5f, Theme.TextMuted, Width - 29f, (Height - 20f) / 2f + 0.5f, 20f, 20f);
        }
    }

    public class DropdownPopup : Form
    {
        private readonly List<SelectOption> _items;
        private readonly int _selected;
        private int _hover;
        private int _scroll;
        private readonly int _itemHeight = 36;
        private readonly int _padding = 6;
        private readonly int _maxRows;
        private bool _chosen;
        public event Action<int> ItemChosen;

        public DropdownPopup(List<SelectOption> items, int selected, int width, int maxRows)
        {
            _items = items;
            _selected = selected;
            _hover = selected;
            _maxRows = Math.Max(1, maxRows);
            int visible = Math.Min(_items.Count, _maxRows);
            Width = Math.Max(80, width);
            Height = visible * _itemHeight + _padding * 2 + 2;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            BackColor = Theme.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            EnsureVisible();
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!_chosen && !IsDisposed) Close();
        }

        private void EnsureVisible()
        {
            if (_hover < _scroll) _scroll = _hover;
            if (_hover >= _scroll + _maxRows) _scroll = _hover - _maxRows + 1;
            _scroll = Math.Max(0, Math.Min(Math.Max(0, _items.Count - _maxRows), _scroll));
        }

        private int IndexAt(int y)
        {
            int idx = _scroll + (int)Math.Floor((y - _padding) / (double)_itemHeight);
            if (idx < 0 || idx >= _items.Count) return -1;
            return idx;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexAt(e.Y);
            if (idx >= 0 && idx != _hover)
            {
                _hover = idx;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                int idx = IndexAt(e.Y);
                if (idx >= 0) Choose(idx);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_items.Count <= _maxRows) return;
            int delta = e.Delta > 0 ? -1 : 1;
            _scroll = Math.Max(0, Math.Min(_items.Count - _maxRows, _scroll + delta));
            _hover = Math.Max(_scroll, Math.Min(_scroll + _maxRows - 1, _hover));
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            else if (e.KeyCode == Keys.Enter) { e.Handled = true; if (_hover >= 0 && _hover < _items.Count) Choose(_hover); }
            else if (e.KeyCode == Keys.Down) { e.Handled = true; _hover = Math.Min(_items.Count - 1, _hover + 1); EnsureVisible(); Invalidate(); }
            else if (e.KeyCode == Keys.Up) { e.Handled = true; _hover = Math.Max(0, _hover - 1); EnsureVisible(); Invalidate(); }
            else if (e.KeyCode == Keys.Home) { e.Handled = true; _hover = 0; EnsureVisible(); Invalidate(); }
            else if (e.KeyCode == Keys.End) { e.Handled = true; _hover = _items.Count - 1; EnsureVisible(); Invalidate(); }
        }

        private void Choose(int index)
        {
            if (_chosen) return;
            _chosen = true;
            Action<int> h = ItemChosen;
            if (h != null) h(index);
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            g.Clear(Theme.Card);
            for (int i = _scroll; i < _items.Count && i < _scroll + _maxRows; i++)
            {
                RectangleF rr = new RectangleF(5, _padding + (i - _scroll) * _itemHeight, Width - 10, _itemHeight - 2);
                bool sel = i == _selected;
                bool hov = i == _hover;
                if (sel) Ui.FillRounded(g, rr, 8f, Theme.GreenSoft);
                else if (hov) Ui.FillRounded(g, rr, 8f, Theme.Hex("#F5F3ED"));
                SelectOption opt = _items[i];
                float tx = rr.X + 12f;
                if (opt.Swatch.HasValue)
                {
                    Ui.Circle(g, rr.X + 19f, rr.Y + rr.Height / 2f, 4.5f, opt.Swatch.Value);
                    tx = rr.X + 32f;
                }
                bool hasCheck = sel;
                float tw = rr.Right - tx - (hasCheck ? 26f : 6f);
                Ui.Text(g, opt.Text, Theme.Ui(9.5f, sel), sel ? Theme.GreenDark : Theme.Text,
                    new RectangleF(tx, rr.Y, tw, rr.Height), StringAlignment.Near, StringAlignment.Center, true);
                if (sel) Ui.Icon(g, Theme.IcoCheck, 8.5f, Theme.Green, rr.Right - 26f, rr.Y + (rr.Height - 20f) / 2f, 20f, 20f);
            }
            if (_items.Count > _maxRows)
            {
                float trackX = Width - 4.5f;
                float trackTop = _padding + 3f;
                float trackH = Height - _padding * 2 - 6f;
                Ui.FillRounded(g, new RectangleF(trackX, trackTop, 2.5f, trackH), 1.2f, Theme.Hex("#F0EDE5"));
                float thumbH = Math.Max(20f, trackH * _maxRows / _items.Count);
                float thumbY = trackTop + (trackH - thumbH) * _scroll / Math.Max(1, _items.Count - _maxRows);
                Ui.FillRounded(g, new RectangleF(trackX, thumbY, 2.5f, thumbH), 1.2f, Theme.Hex("#BFCAC2"));
            }
            Ui.DrawRounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 10f, Theme.FieldBorder, 1f);
        }
    }

    public class UiDateButton : Control
    {
        private DateTime _date = DateTime.Today;
        private bool _hover;
        public DateTime Date
        {
            get { return _date; }
            set { _date = value.Date; Invalidate(); }
        }

        public UiDateButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            TabStop = true;
            Cursor = Cursors.Hand;
            Height = 44;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            Color border = Focused ? Theme.Green : (_hover ? Theme.Hex("#C5D1C9") : Theme.FieldBorder);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Ui.FillRounded(g, r, 10f, Theme.Field);
            using (Pen p = new Pen(border, Focused ? 1.6f : 1f)) g.DrawPath(p, Ui.Rounded(RectangleF.Inflate(r, -0.4f, -0.4f), 10f));
            Ui.Icon(g, Theme.IcoCalendar, 11f, Theme.Green, 12f, (Height - 22f) / 2f, 22f, 22f);
            string text = _date.ToString("yyyy年M月d日") + " · " + Catalog.WeekShort[(int)_date.DayOfWeek];
            Ui.Text(g, text, Theme.Ui(9.5f), Theme.Text, new RectangleF(39f, 0, Width - 39f - 30f, Height), StringAlignment.Near, StringAlignment.Center, true);
            Ui.Icon(g, Theme.IcoDown, 8.5f, Theme.TextMuted, Width - 29f, (Height - 20f) / 2f + 0.5f, 20f, 20f);
        }
    }

    /// <summary>Compact borderless month picker used by the event editor.</summary>
    public class DatePickerPopup : Form
    {
        private DateTime _selected;
        private DateTime _shownMonth;
        private DateTime? _hoverDate;
        private int _hoverNav; // -1 prev, 1 next, 2 today
        private bool _chosen;
        private readonly int _marginX = 12;
        private readonly int _headerY = 12;
        private readonly int _headerH = 36;
        private readonly int _weekdayY = 52;
        private readonly int _weekdayH = 26;
        private readonly int _gridTop = 82;
        private readonly int _cellH = 38;

        public event Action<DateTime> DateSelected;

        public DatePickerPopup(DateTime selected)
        {
            _selected = selected.Date;
            _shownMonth = new DateTime(selected.Year, selected.Month, 1);
            ClientSize = new Size(324, 360);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            BackColor = Theme.Card;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        private Rectangle PrevRect { get { return new Rectangle(Width - 82, 15, 30, 30); } }
        private Rectangle NextRect { get { return new Rectangle(Width - 46, 15, 30, 30); } }
        private Rectangle TodayRect { get { return new Rectangle(_marginX + 2, 317, 62, 28); } }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!_chosen && !IsDisposed) Close(); }

        private DateTime? DateAt(int x, int y)
        {
            if (y < _gridTop || y >= _gridTop + 6 * _cellH) return null;
            float cw = (Width - _marginX * 2) / 7f;
            int col = (int)((x - _marginX) / cw);
            int row = (y - _gridTop) / _cellH;
            if (col < 0 || col > 6 || row < 0 || row > 5) return null;
            DateTime first = new DateTime(_shownMonth.Year, _shownMonth.Month, 1);
            int offset = ((int)first.DayOfWeek + 6) % 7;
            return first.AddDays(-offset + row * 7 + col);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int nav = PrevRect.Contains(e.Location) ? -1 : (NextRect.Contains(e.Location) ? 1 : (TodayRect.Contains(e.Location) ? 2 : 0));
            DateTime? d = nav == 0 ? DateAt(e.X, e.Y) : null;
            bool changed = nav != _hoverNav || d != _hoverDate;
            _hoverNav = nav;
            _hoverDate = d;
            Cursor = (nav != 0 || d.HasValue) ? Cursors.Hand : Cursors.Default;
            if (changed) Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverNav = 0; _hoverDate = null; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (PrevRect.Contains(e.Location)) { _shownMonth = _shownMonth.AddMonths(-1); _hoverDate = null; _hoverNav = 0; Invalidate(); return; }
            if (NextRect.Contains(e.Location)) { _shownMonth = _shownMonth.AddMonths(1); _hoverDate = null; _hoverNav = 0; Invalidate(); return; }
            if (TodayRect.Contains(e.Location)) { Choose(DateTime.Today); return; }
            DateTime? d = DateAt(e.X, e.Y);
            if (d.HasValue) Choose(d.Value);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            else if (e.KeyCode == Keys.PageUp) { _shownMonth = _shownMonth.AddMonths(-1); Invalidate(); }
            else if (e.KeyCode == Keys.PageDown) { _shownMonth = _shownMonth.AddMonths(1); Invalidate(); }
            else if (e.KeyCode == Keys.Left) { _selected = _selected.AddDays(-1); _shownMonth = new DateTime(_selected.Year, _selected.Month, 1); Invalidate(); }
            else if (e.KeyCode == Keys.Right) { _selected = _selected.AddDays(1); _shownMonth = new DateTime(_selected.Year, _selected.Month, 1); Invalidate(); }
            else if (e.KeyCode == Keys.Enter) { e.Handled = true; Choose(_selected); }
        }

        private void Choose(DateTime d)
        {
            if (_chosen) return;
            _chosen = true;
            Action<DateTime> h = DateSelected;
            if (h != null) h(d.Date);
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            g.Clear(Theme.Card);
            Ui.Text(g, _shownMonth.ToString("yyyy年M月"), Theme.Ui(11.5f, true), Theme.Text, new RectangleF(_marginX + 4, _headerY, Width - 110, _headerH), StringAlignment.Near, StringAlignment.Center, false);
            DrawNav(g, PrevRect, Theme.IcoLeft, _hoverNav == -1);
            DrawNav(g, NextRect, Theme.IcoRight, _hoverNav == 1);
            float cw = (Width - _marginX * 2) / 7f;
            for (int col = 0; col < 7; col++)
            {
                int dow = (col + 1) % 7;
                Color c = dow == 0 ? Theme.Coral : Theme.TextMuted;
                Ui.Text(g, Catalog.WeekShort[dow], Theme.Ui(8f), c, new RectangleF(_marginX + col * cw, _weekdayY, cw, _weekdayH), StringAlignment.Center, StringAlignment.Center, false);
            }
            DateTime first = new DateTime(_shownMonth.Year, _shownMonth.Month, 1);
            int offset = ((int)first.DayOfWeek + 6) % 7;
            DateTime start = first.AddDays(-offset);
            DateTime today = DateTime.Today;
            for (int i = 0; i < 42; i++)
            {
                DateTime d = start.AddDays(i);
                int row = i / 7, col = i % 7;
                float cx = _marginX + col * cw + cw / 2f;
                float cy = _gridTop + row * _cellH + _cellH / 2f;
                bool sel = d.Date == _selected.Date;
                bool isToday = d.Date == today;
                bool hover = _hoverDate.HasValue && _hoverDate.Value.Date == d.Date;
                if (sel) Ui.Circle(g, cx, cy, 15.5f, Theme.Green);
                else if (isToday) { Ui.Circle(g, cx, cy, 15.5f, Theme.GreenSoft); Ui.CircleOutline(g, cx, cy, 15f, Theme.Green, 1.2f); }
                else if (hover) Ui.Circle(g, cx, cy, 15.5f, Theme.Hex("#F1F4F1"));
                Color tc;
                if (sel) tc = Color.White;
                else if (isToday) tc = Theme.GreenDark;
                else if (d.Month != _shownMonth.Month) tc = Theme.TextFaint;
                else if (d.DayOfWeek == DayOfWeek.Sunday) tc = Theme.Coral;
                else tc = Theme.Text;
                Ui.Text(g, d.Day.ToString(), Theme.Num(9f, sel || isToday), tc, new RectangleF(cx - 16, cy - 12, 32, 24), StringAlignment.Center, StringAlignment.Center, false);
            }
            RectangleF tr = TodayRect;
            if (_hoverNav == 2) Ui.FillRounded(g, tr, 8f, Theme.GreenSoft);
            Ui.Text(g, "今天", Theme.Ui(8.8f, true), Theme.Green, tr, StringAlignment.Center, StringAlignment.Center, false);
            Ui.Text(g, "选择日期", Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(Width - 120, 317, 106, 28), StringAlignment.Far, StringAlignment.Center, false);
            Ui.DrawRounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 14f, Theme.FieldBorder, 1f);
        }

        private void DrawNav(Graphics g, Rectangle r, int icon, bool hover)
        {
            if (hover) Ui.FillRounded(g, r, 9f, Theme.Hex("#F3F1EA"));
            Ui.Icon(g, icon, 9f, hover ? Theme.Text : Theme.TextSoft, r.X, r.Y + 1, r.Width, r.Height);
        }
    }

    /// <summary>Owner-drawn 0-100 slider used for manual progress updates.</summary>
    public class UiSlider : Control
    {
        private int _value;
        private bool _hover;
        private bool _dragging;
        private const int Pad = 18;
        public event EventHandler ValueChanged;
        public Color AccentColor { get; set; }

        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(0, Math.Min(100, value));
                if (_value == v) return;
                _value = v;
                Invalidate();
                EventHandler h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public UiSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            AccentColor = Theme.Green;
            Height = 38;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        private void SetFromX(int x)
        {
            float usable = Math.Max(1, Width - Pad * 2);
            int v = (int)Math.Round((x - Pad) / usable * 100f);
            Value = v;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; if (!_dragging) Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            _dragging = true;
            try { Capture = true; } catch { }
            SetFromX(e.X);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) SetFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_dragging) return;
            _dragging = false;
            try { Capture = false; } catch { }
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Focused) return;
            int step = e.Delta > 0 ? 5 : -5;
            Value = _value + step;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value = _value - (e.Shift ? 10 : 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value = _value + (e.Shift ? 10 : 1); e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { Value = _value - 10; e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { Value = _value + 10; e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { Value = 0; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { Value = 100; e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            Color accent = Enabled ? AccentColor : Theme.Hex("#A9C5BA");
            float trackX = Pad;
            float trackW = Math.Max(10, Width - Pad * 2);
            float h = 8f;
            float y = (Height - h) / 2f;
            Ui.FillRounded(g, new RectangleF(trackX, y, trackW, h), h / 2f, Theme.Hex("#E4EDE8"));
            if (_value > 0)
            {
                float fillW = Math.Max(h, trackW * _value / 100f);
                if (fillW > trackW) fillW = trackW;
                Ui.FillGradient(g, new RectangleF(trackX, y, fillW, h), h / 2f, Theme.Mix(accent, Color.White, 0.20f), accent, 0f);
            }
            float cx = trackX + trackW * _value / 100f;
            float cy = Height / 2f;
            float r = _dragging ? 11.5f : (_hover ? 11f : 10.5f);
            Ui.Circle(g, cx, cy + 1.6f, r + 0.8f, Color.FromArgb(34, Theme.GreenDark));
            Ui.Circle(g, cx, cy, r, Color.White);
            Ui.CircleOutline(g, cx, cy, r - 1f, accent, 2.2f);
            if (_value > 0) Ui.Circle(g, cx, cy, 3.6f, accent);
            if (Focused && ShowFocusCues) Ui.DrawRounded(g, new RectangleF(1f, 2f, Width - 2f, Height - 4f), 10f, Theme.Alpha(accent, 80), 1f);
        }
    }
}
