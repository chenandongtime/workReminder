using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Month calendar with coloured event chips and a selected-day agenda panel.</summary>
    public class CalendarView : Control
    {
        private readonly MainForm _host;
        private DateTime _month;
        private DateTime _selectedDate;
        private DateTime? _hoverDate;
        private string _hoverChipKey;
        private string _hoverAgendaId;
        private int _hoverNav;
        private DateTime _lastBlankDown = DateTime.MinValue;
        private Point _lastBlankPoint;
        private DateTime _lastBlankDate = DateTime.MinValue;
        private int _agendaScroll;
        private int _agendaMaxScroll;
        private Rectangle _agendaViewport;

        private Rectangle _cardRect, _sideRect, _prevRect, _nextRect, _todayRect, _addRect, _newRect;
        private float _gridX, _gridTop, _cellW, _cellH;
        private readonly List<ChipHit> _chips = new List<ChipHit>();
        private readonly List<AgendaHit> _agendaHits = new List<AgendaHit>();
        private const int AgendaRowH = 72;
        private const int AgendaGap = 9;

        private class ChipHit
        {
            public RectangleF Rect;
            public ScheduleItem Item;
            public DateTime When;
            public string Key;
        }

        private class AgendaHit
        {
            public Rectangle Rect;
            public ScheduleItem Item;
            public DateTime When;
            public string Id;
        }

        public CalendarView(MainForm host)
        {
            _host = host;
            BackColor = Theme.Bg;
            Dock = DockStyle.Fill;
            DateTime today = DateTime.Today;
            _month = new DateTime(today.Year, today.Month, 1);
            _selectedDate = today;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.StandardDoubleClick, true);
        }

        public void RefreshData()
        {
            Invalidate();
        }

        public void OnActivated()
        {
            Invalidate();
        }

        private DateTime? DateAt(Point p)
        {
            if (_cellW <= 0 || _cellH <= 0) return null;
            if (p.X < _gridX || p.Y < _gridTop) return null;
            int col = (int)((p.X - _gridX) / _cellW);
            int row = (int)((p.Y - _gridTop) / _cellH);
            if (col < 0 || col > 6 || row < 0 || row > 5) return null;
            DateTime first = _month;
            int offset = ((int)first.DayOfWeek + 6) % 7;
            return first.AddDays(-offset + row * 7 + col);
        }

        private ChipHit ChipAt(Point p)
        {
            for (int i = _chips.Count - 1; i >= 0; i--) if (_chips[i].Rect.Contains(p)) return _chips[i];
            return null;
        }

        private AgendaHit AgendaAt(Point p)
        {
            if (!_agendaViewport.Contains(p)) return null;
            for (int i = _agendaHits.Count - 1; i >= 0; i--) if (_agendaHits[i].Rect.Contains(p)) return _agendaHits[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int nav = 0;
            if (_newRect.Contains(e.Location)) nav = 5;
            else if (_prevRect.Contains(e.Location)) nav = 1;
            else if (_nextRect.Contains(e.Location)) nav = 2;
            else if (_todayRect.Contains(e.Location)) nav = 3;
            else if (_addRect.Contains(e.Location)) nav = 4;
            ChipHit chip = nav == 0 ? ChipAt(e.Location) : null;
            AgendaHit agenda = nav == 0 && chip == null ? AgendaAt(e.Location) : null;
            DateTime? hd = nav == 0 ? DateAt(e.Location) : null;
            string hck = chip != null ? chip.Key : null;
            string hai = agenda != null ? agenda.Id : null;
            bool changed = nav != _hoverNav || hd != _hoverDate || hck != _hoverChipKey || hai != _hoverAgendaId;
            _hoverNav = nav;
            _hoverDate = hd;
            _hoverChipKey = hck;
            _hoverAgendaId = hai;
            Cursor = (nav != 0 || chip != null || agenda != null) ? Cursors.Hand : Cursors.Default;
            if (changed) Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverNav != 0 || _hoverDate.HasValue || _hoverChipKey != null || _hoverAgendaId != null)
            {
                _hoverNav = 0;
                _hoverDate = null;
                _hoverChipKey = null;
                _hoverAgendaId = null;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (_prevRect.Contains(e.Location)) { ChangeMonth(-1); return; }
            if (_nextRect.Contains(e.Location)) { ChangeMonth(1); return; }
            if (_todayRect.Contains(e.Location))
            {
                DateTime t = DateTime.Today;
                _month = new DateTime(t.Year, t.Month, 1);
                _selectedDate = t;
                _agendaScroll = 0;
                Invalidate();
                return;
            }
            if (_addRect.Contains(e.Location)) { _host.OpenNew(_selectedDate); return; }
            if (_newRect.Contains(e.Location)) { _host.OpenNew(null); return; }
            AgendaHit ah = AgendaAt(e.Location);
            if (ah != null) { _host.OpenEdit(ah.Item); return; }
            ChipHit chip = ChipAt(e.Location);
            if (chip != null)
            {
                _selectedDate = chip.When.Date;
                _agendaScroll = 0;
                Invalidate();
                _host.OpenEdit(chip.Item);
                return;
            }
            DateTime? d = DateAt(e.Location);
            if (d.HasValue)
            {
                // Detect a genuine double-click on blank calendar space ourselves. This is resilient to
                // how the two presses are delivered and never fires when clicking event chips or buttons.
                DateTime pressTime = DateTime.Now;
                bool isDouble = _lastBlankDate == d.Value.Date &&
                                (pressTime - _lastBlankDown).TotalMilliseconds <= SystemInformation.DoubleClickTime &&
                                Math.Abs(e.X - _lastBlankPoint.X) <= 6 && Math.Abs(e.Y - _lastBlankPoint.Y) <= 6;
                _selectedDate = d.Value.Date;
                _agendaScroll = 0;
                Invalidate();
                if (isDouble)
                {
                    _lastBlankDate = DateTime.MinValue;
                    _host.OpenNew(d.Value);
                    return;
                }
                _lastBlankDown = pressTime;
                _lastBlankPoint = e.Location;
                _lastBlankDate = d.Value.Date;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_agendaViewport.Contains(e.Location) && _agendaMaxScroll > 0)
            {
                int delta = -(e.Delta / 120) * 72;
                if (delta == 0) delta = e.Delta > 0 ? -18 : 18;
                int next = Math.Max(0, Math.Min(_agendaMaxScroll, _agendaScroll + delta));
                if (next != _agendaScroll)
                {
                    _agendaScroll = next;
                    Invalidate();
                }
            }
        }

        private void ChangeMonth(int delta)
        {
            DateTime nm = _month.AddMonths(delta);
            int day = Math.Min(_selectedDate.Day, DateTime.DaysInMonth(nm.Year, nm.Month));
            _month = nm;
            _selectedDate = new DateTime(nm.Year, nm.Month, day);
            _hoverDate = null;
            _agendaScroll = 0;
            Invalidate();
        }

        private void DrawPrimaryButton(Graphics g, Rectangle btn, string id, string text, int icon, int navCode)
        {
            bool hover = _hoverNav == navCode;
            Ui.FillGradient(g, btn, 14f, hover ? Theme.Hex("#237E6B") : Theme.Green, hover ? Theme.Hex("#1A6554") : Theme.GreenDark, 90f);
            Ui.Icon(g, icon, 9.5f, Color.White, btn.X + 20, btn.Y + 11, 22, 22);
            Ui.Text(g, text, Theme.Ui(9.5f, true), Color.White, new RectangleF(btn.X + 45, btn.Y, 80, btn.Height), StringAlignment.Near, StringAlignment.Center, false);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            g.Clear(BackColor);
            _chips.Clear();
            _agendaHits.Clear();
            DateTime now = DateTime.Now;
            DateTime today = now.Date;
            AppData data = _host.Data;
            int pad = 36;
            int contentW = Width - pad * 2;
            if (contentW < 500) return;

            Ui.Text(g, "日历", Theme.Ui(23f, true), Theme.Text, new RectangleF(pad, 12, 360, 40), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "从容安排每一天，双击空白日期可以快速新建日程", Theme.Ui(9.3f), Theme.TextSoft, new RectangleF(pad + 1, 51, 580, 26), StringAlignment.Near, StringAlignment.Center, true);
            _newRect = new Rectangle(pad + contentW - 132, 20, 132, 44);
            DrawPrimaryButton(g, _newRect, "new", "新建日程", Theme.IcoAdd, 5);

            _cardRect = new Rectangle(pad, 96, contentW, Height - 96 - 24);
            Rectangle card = _cardRect;
            Ui.Shadow(g, new RectangleF(card.X, card.Y, card.Width, card.Height), 22f, 14, 7f, 3.5f);
            Ui.FillRounded(g, card, 22f, Theme.Card);
            Ui.DrawRounded(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f), 22f, Theme.CardBorder, 1f);

            _sideRect = new Rectangle(card.Right - 282, card.Top + 12, 270, card.Height - 24);
            Ui.FillRounded(g, _sideRect, 18f, Theme.CardSoft);
            Ui.DrawRounded(g, new RectangleF(_sideRect.X + 0.5f, _sideRect.Y + 0.5f, _sideRect.Width - 1f, _sideRect.Height - 1f), 18f, Theme.Hex("#F0EBE0"), 1f);

            // ---------- Month header ----------
            _gridX = card.Left + 24;
            float gridRight = _sideRect.Left - 24;
            float gridW = gridRight - _gridX;
            _nextRect = new Rectangle((int)gridRight - 34, card.Top + 22, 34, 34);
            _prevRect = new Rectangle(_nextRect.X - 8 - 34, card.Top + 22, 34, 34);
            _todayRect = new Rectangle(_prevRect.X - 10 - 62, card.Top + 22, 62, 34);
            Ui.Text(g, _month.ToString("yyyy年M月"), Theme.Ui(15.5f, true), Theme.Text, new RectangleF(_gridX + 2, card.Top + 20, _todayRect.X - _gridX - 16, 38), StringAlignment.Near, StringAlignment.Center, true);
            Color todayBg = _hoverNav == 3 ? Theme.Hex("#D9EEE4") : Theme.GreenSoft;
            Ui.FillRounded(g, _todayRect, 17f, todayBg);
            Ui.Text(g, "今天", Theme.Ui(8.8f, true), Theme.GreenDark, _todayRect, StringAlignment.Center, StringAlignment.Center, false);
            DrawNavButton(g, _prevRect, Theme.IcoLeft, _hoverNav == 1);
            DrawNavButton(g, _nextRect, Theme.IcoRight, _hoverNav == 2);

            int weekdayY = card.Top + 76;
            _cellW = gridW / 7f;
            _gridTop = card.Top + 110;
            float gridBottom = card.Bottom - 18;
            _cellH = (gridBottom - _gridTop) / 6f;
            Color[] wdColor = new Color[] { Theme.TextMuted, Theme.TextMuted, Theme.TextMuted, Theme.TextMuted, Theme.TextMuted, Theme.Hex("#B58A76"), Theme.Coral };
            for (int col = 0; col < 7; col++)
            {
                int dow = (col + 1) % 7;
                Ui.Text(g, Catalog.WeekShort[dow], Theme.Ui(8.7f, true), wdColor[col], new RectangleF(_gridX + col * _cellW, weekdayY, _cellW, 28), StringAlignment.Center, StringAlignment.Center, false);
            }

            // ---------- Month grid ----------
            DateTime first = _month;
            int offset = ((int)first.DayOfWeek + 6) % 7;
            DateTime start = first.AddDays(-offset);
            for (int row = 0; row < 6; row++)
            {
                for (int col = 0; col < 7; col++)
                {
                    int idx = row * 7 + col;
                    DateTime d = start.AddDays(idx);
                    float cx0 = _gridX + col * _cellW;
                    float cy0 = _gridTop + row * _cellH;
                    RectangleF cell = new RectangleF(cx0, cy0, _cellW, _cellH);
                    RectangleF inner = new RectangleF(cx0 + 2.5f, cy0 + 2.5f, _cellW - 5f, _cellH - 5f);
                    bool inMonth = d.Month == _month.Month && d.Year == _month.Year;
                    bool sel = d.Date == _selectedDate.Date;
                    bool isToday = d.Date == today;
                    bool hover = _hoverDate.HasValue && _hoverDate.Value.Date == d.Date;
                    if (sel) Ui.FillRounded(g, inner, 12f, Theme.Hex("#EAF4EF"));
                    else if (hover) Ui.FillRounded(g, inner, 12f, Theme.Hex("#FAF9F5"));
                    if (sel) Ui.DrawRounded(g, new RectangleF(inner.X + 0.5f, inner.Y + 0.5f, inner.Width - 1f, inner.Height - 1f), 12f, Theme.Hex("#C5E0D3"), 1.1f);

                    float circleCx = cx0 + 26f;
                    float circleCy = cy0 + 23f;
                    float radius = 14.5f;
                    Color dayColor;
                    bool bold = false;
                    if (isToday)
                    {
                        Ui.Circle(g, circleCx, circleCy, radius, Theme.Green);
                        dayColor = Color.White;
                        bold = true;
                    }
                    else if (sel)
                    {
                        Ui.Circle(g, circleCx, circleCy, radius, Theme.GreenSoft);
                        dayColor = Theme.GreenDark;
                        bold = true;
                    }
                    else if (!inMonth) dayColor = Theme.Hex("#B9C1BB");
                    else if (d.DayOfWeek == DayOfWeek.Sunday) dayColor = Theme.Coral;
                    else dayColor = Theme.Text;
                    Ui.Text(g, d.Day.ToString(), Theme.Num(9.1f, bold || isToday), dayColor, new RectangleF(circleCx - 16, circleCy - 12, 32, 24), StringAlignment.Center, StringAlignment.Center, false);

                    List<OccurrenceView> occs = ScheduleEngine.GetOccurrencesOnDate(data, d);
                    int maxChips = _cellH >= 80f ? 2 : 2;
                    int visibleCount = occs.Count <= maxChips ? occs.Count : maxChips - 1;
                    float chipStart = cy0 + 39.5f;
                    for (int k = 0; k < visibleCount; k++)
                    {
                        OccurrenceView ov = occs[k];
                        Theme.CatColor cc = Theme.Cat(ov.Item.Category);
                        RectangleF cr = new RectangleF(cx0 + 7f, chipStart + k * 21f, _cellW - 14f, 18f);
                        string key = d.Ticks.ToString() + "|" + ov.Item.Id + "|" + ov.When.Ticks.ToString();
                        Color fill = ov.Completed ? Theme.Hex("#F0EFEA") : cc.Soft;
                        Color fg = ov.Completed ? Theme.TextMuted : cc.Dark;
                        Color dot = ov.Completed ? Theme.Hex("#AAB6AF") : cc.Main;
                        if (!inMonth)
                        {
                            fill = Theme.Mix(fill, Theme.Card, 0.52f);
                            fg = Theme.Mix(fg, Theme.Card, 0.50f);
                            dot = Theme.Mix(dot, Theme.Card, 0.50f);
                        }
                        Ui.FillRounded(g, cr, 6f, fill);
                        if (_hoverChipKey == key) Ui.DrawRounded(g, cr, 6f, cc.Main, 1.1f);
                        Ui.Circle(g, cr.X + 8f, cr.Y + cr.Height / 2f, 2.3f, dot);
                        Font cf = ov.Completed ? Theme.Font(7.5f, FontStyle.Strikeout, Theme.UiFamily) : Theme.Ui(7.5f, true);
                        Ui.Text(g, ov.Item.Title, cf, fg, new RectangleF(cr.X + 14f, cr.Y, cr.Width - 18f, cr.Height), StringAlignment.Near, StringAlignment.Center, true);
                        ChipHit ch = new ChipHit();
                        ch.Rect = cr;
                        ch.Item = ov.Item;
                        ch.When = ov.When;
                        ch.Key = key;
                        _chips.Add(ch);
                    }
                    if (occs.Count > visibleCount)
                    {
                        int hidden = occs.Count - visibleCount;
                        RectangleF or = new RectangleF(cx0 + 9f, chipStart + visibleCount * 21f, _cellW - 18f, 17f);
                        Ui.Text(g, "还有 " + hidden + " 项安排", Theme.Ui(7.15f), inMonth ? Theme.TextMuted : Theme.Hex("#C6CCC7"), new RectangleF(or.X, or.Y, or.Width, or.Height), StringAlignment.Near, StringAlignment.Center, true);
                    }
                }
            }

            // ---------- Selected-day agenda ----------
            DrawSidePanel(g, now, data, today);
        }

        private void DrawNavButton(Graphics g, Rectangle r, int icon, bool hover)
        {
            if (hover) Ui.FillRounded(g, r, 10f, Theme.Hex("#F3F0E8"));
            Ui.Icon(g, icon, 9.4f, hover ? Theme.Text : Theme.TextSoft, r.X, r.Y + 1, r.Width, r.Height);
        }

        private void DrawSidePanel(Graphics g, DateTime now, AppData data, DateTime today)
        {
            Rectangle side = _sideRect;
            int x = side.X + 22;
            int w = side.Width - 44;
            DateTime sel = _selectedDate.Date;
            Ui.Text(g, sel.Day.ToString(), Theme.Num(27f, true), Theme.GreenDark, new RectangleF(x - 1, side.Y + 22, 80, 46), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, Catalog.WeekFull[(int)sel.DayOfWeek], Theme.Ui(10.5f, true), Theme.Text, new RectangleF(x + 62, side.Y + 23, 120, 26), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, sel.ToString("yyyy年M月"), Theme.Ui(8.4f), Theme.TextMuted, new RectangleF(x + 62, side.Y + 47, 120, 22), StringAlignment.Near, StringAlignment.Center, false);
            if (sel == today)
            {
                RectangleF pill = new RectangleF(side.Right - 22 - 48, side.Y + 34, 48, 24);
                Ui.FillRounded(g, pill, 12f, Theme.CoralSoft);
                Ui.Text(g, "今天", Theme.Ui(8f, true), Theme.CoralDark, pill, StringAlignment.Center, StringAlignment.Center, false);
            }
            using (Pen p = new Pen(Theme.Divider, 1f)) g.DrawLine(p, x, side.Y + 88, side.Right - 22, side.Y + 88);

            List<OccurrenceView> occs = ScheduleEngine.GetOccurrencesOnDate(data, sel);
            int done = 0;
            for (int i = 0; i < occs.Count; i++) if (occs[i].Completed) done++;
            Ui.Text(g, "当天安排", Theme.Ui(9.6f, true), Theme.Text, new RectangleF(x, side.Y + 100, 120, 24), StringAlignment.Near, StringAlignment.Center, false);
            string countText = occs.Count == 0 ? "" : occs.Count + " 项" + (done > 0 ? " · 已完成 " + done : "");
            Ui.Text(g, countText, Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(side.Right - 160, side.Y + 100, 138, 24), StringAlignment.Far, StringAlignment.Center, false);

            _addRect = new Rectangle(x, side.Bottom - 58, w, 40);
            _agendaViewport = new Rectangle(x, side.Y + 132, w, _addRect.Y - 12 - (side.Y + 132));
            _agendaHits.Clear();
            if (occs.Count == 0)
            {
                _agendaMaxScroll = 0;
                _agendaScroll = 0;
                float cx = x + w / 2f;
                float cy = _agendaViewport.Y + Math.Min(92, _agendaViewport.Height / 2 - 20);
                Ui.Circle(g, cx, cy, 30f, Theme.Card);
                Ui.Icon(g, Theme.IcoCalendar, 16f, Theme.Hex("#A9BEB5"), cx - 22, cy - 24, 44, 44);
                Ui.Text(g, "这一天还没有安排", Theme.Ui(10f, true), Theme.TextSoft, new RectangleF(cx - 105, cy + 42, 210, 26), StringAlignment.Center, StringAlignment.Center, false);
                Ui.Text(g, "留一点空白，或者记下一件想做的事", Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(cx - 112, cy + 68, 224, 22), StringAlignment.Center, StringAlignment.Center, false);
            }
            else
            {
                int totalH = occs.Count * AgendaRowH + (occs.Count - 1) * AgendaGap;
                _agendaMaxScroll = Math.Max(0, totalH - _agendaViewport.Height);
                if (_agendaScroll > _agendaMaxScroll) _agendaScroll = _agendaMaxScroll;
                if (_agendaScroll < 0) _agendaScroll = 0;
                GraphicsState state = g.Save();
                g.SetClip(_agendaViewport);
                for (int i = 0; i < occs.Count; i++)
                {
                    OccurrenceView v = occs[i];
                    ScheduleItem item = v.Item;
                    Theme.CatColor cc = Theme.Cat(item.Category);
                    int ry = _agendaViewport.Y + i * (AgendaRowH + AgendaGap) - _agendaScroll;
                    if (ry + AgendaRowH < _agendaViewport.Top - 2 || ry > _agendaViewport.Bottom + 2) continue;
                    Rectangle row = new Rectangle(x, ry, w, AgendaRowH);
                    string id = item.Id + "|" + v.When.Ticks.ToString();
                    bool hover = _hoverAgendaId == id;
                    Color bg = v.Completed ? Theme.Hex("#F8F7F2") : Theme.Card;
                    if (hover) bg = v.Completed ? Theme.Hex("#F3F1EA") : Theme.Hex("#FFFDF9");
                    Ui.FillRounded(g, row, 14f, bg);
                    Ui.DrawRounded(g, new RectangleF(row.X + 0.5f, row.Y + 0.5f, row.Width - 1f, row.Height - 1f), 14f, hover ? Theme.Hex("#DAD4C6") : Theme.Hex("#ECE7DD"), 1f);
                    Color accent = v.Completed ? Theme.Hex("#B7C4BC") : cc.Main;
                    Ui.FillRounded(g, new RectangleF(row.X + 13f, row.Y + 13f, 3.3f, 46f), 1.6f, accent);
                    float tx = row.X + 26f;
                    Ui.Circle(g, tx + 3f, row.Y + 21f, 3f, accent);
                    string first = v.When.ToString("HH:mm") + "  ·  " + Catalog.CategoryName(item.Category);
                    if (item.Repeat != RepeatKind.None) first += "  ·  " + Catalog.DescribeRepeat(item);
                    Ui.Text(g, first, Theme.Ui(8.2f, true), v.Completed ? Theme.TextMuted : cc.Dark, new RectangleF(tx + 12f, row.Y + 10f, row.Width - 26f - 12f - 30f, 22f), StringAlignment.Near, StringAlignment.Center, true);
                    Font tf = v.Completed ? Theme.Font(9.4f, FontStyle.Strikeout, Theme.UiFamily) : Theme.Ui(9.4f, true);
                    Ui.Text(g, item.Title, tf, v.Completed ? Theme.TextMuted : Theme.Text, new RectangleF(tx, row.Y + 34f, row.Width - 26f - 12f, 26f), StringAlignment.Near, StringAlignment.Center, true);
                    if (v.Completed) Ui.Icon(g, Theme.IcoCheckCircle, 10f, Theme.Green, row.Right - 36f, row.Y + 14f, 24f, 24f);
                    else if (item.Important) Ui.Icon(g, Theme.IcoStar, 9f, Theme.Hex("#E4A237"), row.Right - 36f, row.Y + 14f, 24f, 24f);
                    AgendaHit ah = new AgendaHit();
                    ah.Rect = row;
                    ah.Item = item;
                    ah.When = v.When;
                    ah.Id = id;
                    _agendaHits.Add(ah);
                }
                g.Restore(state);
                if (_agendaMaxScroll > 0)
                {
                    float trackX = side.Right - 11f;
                    float trackTop = _agendaViewport.Top + 2f;
                    float trackH = _agendaViewport.Height - 4f;
                    Ui.FillRounded(g, new RectangleF(trackX, trackTop, 2.6f, trackH), 1.3f, Theme.Hex("#ECE8DD"));
                    float thumbH = Math.Max(26f, trackH * _agendaViewport.Height / totalH);
                    float thumbY = trackTop + (trackH - thumbH) * _agendaScroll / _agendaMaxScroll;
                    Ui.FillRounded(g, new RectangleF(trackX, thumbY, 2.6f, thumbH), 1.3f, Theme.Hex("#BAC5BE"));
                }
            }

            // Pinned add button
            bool addHover = _hoverNav == 4;
            Ui.FillRounded(g, _addRect, 12f, addHover ? Theme.Hex("#D9EFE5") : Theme.GreenSoft);
            Ui.DrawRounded(g, new RectangleF(_addRect.X + 0.5f, _addRect.Y + 0.5f, _addRect.Width - 1f, _addRect.Height - 1f), 12f, addHover ? Theme.Hex("#A9D3C2") : Theme.Hex("#D3E7DD"), 1f);
            string addText = "在这一天添加";
            Font af = Theme.Ui(9.2f, true);
            float tw = Ui.Measure(g, addText, af);
            float totalW = 20f + 7f + tw;
            float startX = _addRect.X + (_addRect.Width - totalW) / 2f;
            Ui.Icon(g, Theme.IcoAdd, 8.9f, Theme.GreenDark, startX - 1f, _addRect.Y + (_addRect.Height - 20f) / 2f, 20f, 20f);
            Ui.Text(g, addText, af, Theme.GreenDark, new RectangleF(startX + 25f, _addRect.Y, tw + 8f, _addRect.Height), StringAlignment.Near, StringAlignment.Center, false);
        }
    }
}
