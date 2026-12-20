using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Searchable master list of every schedule template, with status tabs and category filters.</summary>
    public class AllEventsView : Control
    {
        private readonly MainForm _host;
        private readonly UiTextInput _search;
        private readonly ToolTip _tip;
        private readonly List<HitRegion> _hits = new List<HitRegion>();
        private string _hoverId;
        private int _tab; // 0 all, 1 active, 2 completed
        private int _scroll;
        private int _maxScroll;
        private Rectangle _viewport;
        private const int RowH = 80;
        private const int RowGap = 10;

        private class HitRegion
        {
            public Rectangle Rect;
            public string Id;
            public string Tip;
            public Action Click;
        }

        private class EventRow
        {
            public ScheduleItem Item;
            public DateTime When;
            public bool Completed;
            public bool Overdue;
            public bool OneTime;
        }

        public AllEventsView(MainForm host)
        {
            _host = host;
            BackColor = Theme.Bg;
            Dock = DockStyle.Fill;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _tip = new ToolTip();
            _tip.InitialDelay = 450;
            _tip.AutoPopDelay = 4000;
            _search = new UiTextInput(false);
            _search.BackColor = Theme.Bg;
            _search.Placeholder = "搜索标题或备注…";
            _search.LeadingIcon = Theme.IcoSearch;
            _search.MaxLength = 80;
            _search.Size = new Size(250, 42);
            _search.ValueChanged += delegate { _scroll = 0; Invalidate(); };
            Controls.Add(_search);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_search == null) return;
            _search.Location = new Point(Math.Max(36, Width - 36 - 132 - 12 - 250), 22);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
            Invalidate();
        }

        public void RefreshData()
        {
            ClampScroll();
            Invalidate();
        }

        public void OnActivated()
        {
            ClampScroll();
            Invalidate();
        }

        public void OnFilterChanged()
        {
            _scroll = 0;
            Invalidate();
        }

        public void ResetFilters()
        {
            _tab = 0;
            _scroll = 0;
            _search.Value = "";
            Invalidate();
        }

        public void FocusSearch()
        {
            _search.FocusInput(true);
        }

        private void ClampScroll()
        {
            if (_scroll > _maxScroll) _scroll = _maxScroll;
            if (_scroll < 0) _scroll = 0;
        }

        private void ClearHits() { _hits.Clear(); }

        private void AddHit(Rectangle r, string id, string tip, Action click)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            HitRegion h = new HitRegion();
            h.Rect = r;
            h.Id = id;
            h.Tip = tip;
            h.Click = click;
            _hits.Add(h);
        }

        private HitRegion HitAt(Point p)
        {
            for (int i = _hits.Count - 1; i >= 0; i--) if (_hits[i].Rect.Contains(p)) return _hits[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HitRegion h = HitAt(e.Location);
            string id = h != null ? h.Id : null;
            if (id != _hoverId)
            {
                _hoverId = id;
                Cursor = h != null ? Cursors.Hand : Cursors.Default;
                _tip.SetToolTip(this, h != null ? (h.Tip ?? "") : "");
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverId != null)
            {
                _hoverId = null;
                Cursor = Cursors.Default;
                _tip.SetToolTip(this, "");
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            HitRegion h = HitAt(e.Location);
            if (h != null && h.Click != null) h.Click();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_viewport.Contains(e.Location) || _maxScroll <= 0) return;
            int delta = -(e.Delta / 120) * 96;
            if (delta == 0) delta = e.Delta > 0 ? -24 : 24;
            int next = Math.Max(0, Math.Min(_maxScroll, _scroll + delta));
            if (next != _scroll)
            {
                _scroll = next;
                Invalidate();
            }
        }

        private List<EventRow> BuildRows(AppData data, DateTime now, out int countAll, out int countTodo, out int countDone)
        {
            countAll = countTodo = countDone = 0;
            string category = _host.CategoryFilter;
            string query = _search.Value.Trim();
            List<EventRow> active = new List<EventRow>();
            List<EventRow> done = new List<EventRow>();
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                if (item.Ongoing) continue;
                if (category != null && item.Category != category) continue;
                if (query.Length > 0)
                {
                    bool hit = item.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               (item.Notes ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hit) continue;
                }
                EventRow row = new EventRow();
                row.Item = item;
                row.OneTime = item.Repeat == RepeatKind.None;
                if (row.OneTime)
                {
                    row.When = item.Start;
                    row.Completed = ScheduleEngine.IsCompleted(data, item, item.Start);
                    row.Overdue = !row.Completed && item.Start < now;
                    if (row.Completed) done.Add(row);
                    else active.Add(row);
                }
                else
                {
                    DateTime? next = ScheduleEngine.GetNextOccurrence(item, now);
                    if (!next.HasValue) continue;
                    row.When = next.Value;
                    row.Completed = false;
                    row.Overdue = false;
                    active.Add(row);
                }
            }
            countTodo = active.Count;
            countDone = done.Count;
            countAll = countTodo + countDone;
            active.Sort(delegate(EventRow a, EventRow b)
            {
                int c = a.When.CompareTo(b.When);
                if (c != 0) return c;
                c = b.Item.Important.CompareTo(a.Item.Important);
                if (c != 0) return c;
                return string.Compare(a.Item.Title, b.Item.Title, StringComparison.CurrentCulture);
            });
            done.Sort(delegate(EventRow a, EventRow b)
            {
                int c = b.When.CompareTo(a.When);
                if (c != 0) return c;
                return string.Compare(a.Item.Title, b.Item.Title, StringComparison.CurrentCulture);
            });
            List<EventRow> result = new List<EventRow>();
            if (_tab == 0 || _tab == 1) result.AddRange(active);
            if (_tab == 0 || _tab == 2) result.AddRange(done);
            return result;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            g.Clear(BackColor);
            ClearHits();
            DateTime now = DateTime.Now;
            DateTime today = now.Date;
            AppData data = _host.Data;
            int pad = 36;
            int contentW = Width - pad * 2;
            Ui.Text(g, "全部日程", Theme.Ui(23f, true), Theme.Text, new RectangleF(pad, 12, 420, 40), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "集中管理每一项安排，可按状态、分类或关键词筛选", Theme.Ui(9.3f), Theme.TextSoft, new RectangleF(pad + 1, 51, 560, 26), StringAlignment.Near, StringAlignment.Center, true);

            // Primary new button
            Rectangle btn = new Rectangle(pad + contentW - 132, 20, 132, 44);
            bool hoverNew = _hoverId == "new";
            Ui.FillGradient(g, btn, 14f, hoverNew ? Theme.Hex("#237E6B") : Theme.Green, hoverNew ? Theme.Hex("#1A6554") : Theme.GreenDark, 90f);
            Ui.Icon(g, Theme.IcoAdd, 9.5f, Color.White, btn.X + 20, btn.Y + 11, 22, 22);
            Ui.Text(g, "新建日程", Theme.Ui(9.5f, true), Color.White, new RectangleF(btn.X + 45, btn.Y, 80, btn.Height), StringAlignment.Near, StringAlignment.Center, false);
            AddHit(btn, "new", "新建一项日程", delegate { _host.OpenNew(null); });

            int countAll, countTodo, countDone;
            List<EventRow> rows = BuildRows(data, now, out countAll, out countTodo, out countDone);
            string[] names = new string[] { "全部", "待办", "已完成" };
            int[] counts = new int[] { countAll, countTodo, countDone };
            float x = pad;
            int tabY = 89;
            for (int i = 0; i < 3; i++)
            {
                string label = names[i] + " " + counts[i];
                Font f = Theme.Ui(9f, true);
                float w = Math.Max(72f, Ui.Measure(g, label, f) + 34f);
                RectangleF tr = new RectangleF(x, tabY, w, 34f);
                bool active = _tab == i;
                bool hov = _hoverId == "tab:" + i;
                if (active) Ui.FillRounded(g, tr, 17f, Theme.Green);
                else if (hov) Ui.FillRounded(g, tr, 17f, Theme.Hex("#EAE6DC"));
                Ui.Text(g, label, f, active ? Color.White : Theme.TextSoft, tr, StringAlignment.Center, StringAlignment.Center, false);
                int idx = i;
                AddHit(Rectangle.Round(tr), "tab:" + i, "", delegate { _tab = idx; _scroll = 0; Invalidate(); });
                x += w + 8;
            }
            string category = _host.CategoryFilter;
            if (category != null)
            {
                Theme.CatColor cc = Theme.Cat(category);
                string label = "分类：" + Catalog.CategoryName(category);
                Font cf = Theme.Ui(8.7f, true);
                float cw = 20f + Ui.Measure(g, label, cf) + 34f;
                RectangleF chip = new RectangleF(x + 6, tabY, cw, 34f);
                bool ch = _hoverId == "clearCat";
                Ui.FillRounded(g, chip, 17f, ch ? Theme.Hex("#F7E2DB") : cc.Soft);
                Ui.Circle(g, chip.X + 16, chip.Y + 17, 3.6f, cc.Main);
                Ui.Text(g, label, cf, cc.Dark, new RectangleF(chip.X + 26, chip.Y, cw - 54, chip.Height), StringAlignment.Near, StringAlignment.Center, false);
                Ui.Icon(g, Theme.IcoClose, 7.2f, cc.Dark, chip.Right - 27, chip.Y + 8, 18, 18);
                AddHit(Rectangle.Round(chip), "clearCat", "点击清除分类筛选", delegate { _host.ClearCategoryFilter(); });
            }

            Rectangle view = new Rectangle(pad, 138, contentW, Height - 138 - 24);
            _viewport = view;
            if (rows.Count == 0)
            {
                _maxScroll = 0;
                DrawEmpty(g, view, data, category, now);
                return;
            }
            int totalH = rows.Count * RowH + (rows.Count - 1) * RowGap;
            _maxScroll = Math.Max(0, totalH - view.Height);
            ClampScroll();
            GraphicsState state = g.Save();
            g.SetClip(view);
            for (int i = 0; i < rows.Count; i++)
            {
                int y = view.Y + i * (RowH + RowGap) - _scroll;
                if (y + RowH < view.Top - 2) continue;
                if (y > view.Bottom + 2) break;
                DrawRow(g, view, rows[i], y, contentW, now, today);
            }
            g.Restore(state);
            if (_maxScroll > 0)
            {
                float trackX = view.Right + 6f;
                float trackTop = view.Top + 4;
                float trackH = view.Height - 8;
                Ui.FillRounded(g, new RectangleF(trackX, trackTop, 3f, trackH), 1.5f, Theme.Hex("#EBE7DC"));
                float thumbH = Math.Max(34f, trackH * view.Height / totalH);
                float thumbY = trackTop + (trackH - thumbH) * _scroll / _maxScroll;
                Ui.FillRounded(g, new RectangleF(trackX, thumbY, 3f, thumbH), 1.5f, Theme.Hex("#BCC7C0"));
            }
        }

        private void DrawEmpty(Graphics g, Rectangle view, AppData data, string category, DateTime now)
        {
            float cx = view.X + view.Width / 2f;
            float cy = view.Y + view.Height / 2f - 30;
            bool reallyEmpty = data.Items.Count == 0;
            bool doneTabEmpty = !reallyEmpty && _tab == 2 && _search.Value.Trim().Length == 0 && category == null;
            Ui.Circle(g, cx, cy, 46f, reallyEmpty ? Theme.GreenSoft : Theme.AmberSoft);
            Ui.Icon(g, reallyEmpty ? Theme.IcoCalendar : (doneTabEmpty ? Theme.IcoCheckCircle : Theme.IcoSearch), 23f, reallyEmpty ? Theme.Green : Theme.Hex("#B9842D"), cx - 32, cy - 33, 64, 64);
            string title, desc;
            if (reallyEmpty)
            {
                title = "还没有日程";
                desc = "点击右上角「新建日程」，记录你的第一项安排";
            }
            else if (doneTabEmpty)
            {
                title = "还没有已完成的日程";
                desc = "完成一项日程后，它会出现在这里";
            }
            else
            {
                title = "没有找到符合条件的日程";
                desc = "试试更换关键词，或清除分类筛选后再看看";
            }
            Ui.Text(g, title, Theme.Ui(12.5f, true), Theme.Text, new RectangleF(cx - 220, cy + 62, 440, 28), StringAlignment.Center, StringAlignment.Center, false);
            Ui.Text(g, desc, Theme.Ui(8.9f), Theme.TextMuted, new RectangleF(cx - 260, cy + 91, 520, 24), StringAlignment.Center, StringAlignment.Center, false);
        }

        private void DrawRow(Graphics g, Rectangle view, EventRow r, int y, int contentW, DateTime now, DateTime today)
        {
            ScheduleItem item = r.Item;
            Theme.CatColor cc = Theme.Cat(item.Category);
            Rectangle row = new Rectangle(view.X, y, view.Width, RowH);
            string rid = item.Id;
            bool hover = _hoverId == "row:" + rid;
            Color bg = r.Completed ? Theme.Hex("#FBFAF6") : Theme.Card;
            if (hover) bg = r.Completed ? Theme.Hex("#F8F7F2") : Theme.Hex("#FFFEFB");
            Ui.Shadow(g, new RectangleF(row.X, row.Y, row.Width, row.Height), 16f, hover ? 16 : 9, 4.5f, 2f);
            Ui.FillRounded(g, row, 17f, bg);
            Ui.DrawRounded(g, new RectangleF(row.X + 0.5f, row.Y + 0.5f, row.Width - 1f, row.Height - 1f), 17f, hover ? Theme.Hex("#DED8CA") : Theme.CardBorder, 1f);
            AddHit(row, "row:" + rid, "点击编辑日程", delegate { _host.OpenEdit(item); });

            // Date tile
            RectangleF tile = new RectangleF(row.X + 15, row.Y + 11, 62, 58);
            Color tbg = cc.Soft;
            Color tfg = cc.Dark;
            if (r.Completed) { tbg = Theme.Hex("#F1EFE9"); tfg = Theme.TextMuted; }
            else if (r.Overdue) { tbg = Theme.DangerSoft; tfg = Theme.CoralDark; }
            Ui.FillRounded(g, tile, 14f, tbg);
            Ui.Text(g, r.When.ToString("M月"), Theme.Ui(7.2f, true), tfg, new RectangleF(tile.X, tile.Y + 6, tile.Width, 16), StringAlignment.Center, StringAlignment.Center, false);
            Ui.Text(g, r.When.Day.ToString(), Theme.Num(15.5f, true), tfg, new RectangleF(tile.X, tile.Y + 20, tile.Width, 32), StringAlignment.Center, StringAlignment.Center, false);

            bool hasCheck = r.OneTime;
            int controlsLeft = row.Right - (hasCheck ? 160 : 106);
            int contentX = row.X + 94;
            int titleX = contentX;
            if (item.Important)
            {
                Ui.Icon(g, Theme.IcoStar, 9.4f, r.Completed ? Theme.TextFaint : Theme.Hex("#E4A237"), contentX - 1, row.Y + 14, 22, 22);
                titleX += 23;
            }
            int titleW = Math.Max(50, controlsLeft - titleX - 6);
            Font tf = r.Completed ? Theme.Font(10.7f, FontStyle.Strikeout, Theme.UiFamily) : Theme.Ui(10.7f, true);
            Ui.Text(g, item.Title, tf, r.Completed ? Theme.TextFaint : Theme.Text, new RectangleF(titleX, row.Y + 13, titleW, 26), StringAlignment.Near, StringAlignment.Center, true);

            // Meta line with small colored status accent
            float mx = contentX;
            Font mf = Theme.Ui(8.5f);
            Font mfb = Theme.Ui(8.5f, true);
            if (r.Completed)
            {
                Ui.Text(g, "已完成", mfb, Theme.Green, new RectangleF(mx, row.Y + 41, 60, 22), StringAlignment.Near, StringAlignment.Center, false);
                mx += Ui.Measure(g, "已完成", mfb) + 6;
                Ui.Circle(g, mx + 7, row.Y + 52, 1.7f, Theme.TextFaint);
                mx += 19;
            }
            else if (r.Overdue)
            {
                Ui.Text(g, "已逾期", mfb, Theme.CoralDark, new RectangleF(mx, row.Y + 41, 60, 22), StringAlignment.Near, StringAlignment.Center, false);
                mx += Ui.Measure(g, "已逾期", mfb) + 6;
                Ui.Circle(g, mx + 7, row.Y + 52, 1.7f, Theme.TextFaint);
                mx += 19;
            }
            Ui.Icon(g, Theme.IcoClock, 8.3f, r.Completed ? Theme.TextMuted : cc.Dark, mx - 1, row.Y + 42, 19, 19);
            mx += 21;
            string timeText = (item.Repeat != RepeatKind.None ? r.When.ToString("HH:mm") : r.When.ToString("HH:mm"));
            Ui.Text(g, timeText, mfb, r.Completed ? Theme.TextMuted : Theme.TextSoft, new RectangleF(mx, row.Y + 41, 52, 22), StringAlignment.Near, StringAlignment.Center, false);
            mx += Ui.Measure(g, timeText, mfb) + 7;
            Ui.Circle(g, mx + 4, row.Y + 52, 1.7f, Theme.TextFaint);
            mx += 14;
            string catName = Catalog.CategoryName(item.Category);
            Ui.Text(g, catName, mfb, r.Completed ? Theme.TextMuted : cc.Dark, new RectangleF(mx, row.Y + 41, 70, 22), StringAlignment.Near, StringAlignment.Center, false);
            mx += Ui.Measure(g, catName, mfb);
            string tail = "";
            if (!r.OneTime)
            {
                tail = Catalog.DescribeRepeat(item);
            }
            else if (r.When.Year != now.Year)
            {
                tail = r.When.ToString("yyyy年M月d日");
            }
            else if (r.When.Date != today)
            {
                tail = r.When.ToString("M月d日") + " " + Catalog.WeekShort[(int)r.When.DayOfWeek];
            }
            if (!r.Completed && item.ReminderMinutes >= 0)
            {
                if (tail.Length > 0) tail += "  ·  ";
                tail += Catalog.ReminderName(item.ReminderMinutes);
            }
            string notes = (item.Notes ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (notes.Length > 0)
            {
                if (tail.Length > 0) tail += "  ·  ";
                tail += notes;
            }
            float remain = controlsLeft - mx - 8;
            if (tail.Length > 0 && remain > 32)
            {
                Ui.Circle(g, mx + 9, row.Y + 52, 1.7f, Theme.TextFaint);
                Ui.Text(g, tail, mf, Theme.TextMuted, new RectangleF(mx + 18, row.Y + 41, remain - 18, 22), StringAlignment.Near, StringAlignment.Center, true);
            }

            if (hasCheck)
            {
                float cxBox = row.Right - 132;
                float cyBox = row.Y + RowH / 2f;
                string did = "done:" + rid;
                bool hd = _hoverId == did;
                Color accent = r.Completed ? Theme.Green : (r.Overdue ? Theme.Coral : Theme.Green);
                Ui.DrawCheckbox(g, cxBox, cyBox, 12f, r.Completed, accent, hd);
                AddHit(new Rectangle((int)cxBox - 18, (int)cyBox - 18, 36, 36), did, r.Completed ? "标记为未完成" : "标记为已完成", delegate { _host.ToggleCompleted(item, r.When, !r.Completed); });
            }
            DrawAction(g, view, row.Right - 88, row.Y + 22, "edit:" + rid, Theme.IcoEdit, "编辑日程", false, delegate { _host.OpenEdit(item); });
            DrawAction(g, view, row.Right - 48, row.Y + 22, "del:" + rid, Theme.IcoDelete, "删除日程", true, delegate { _host.RequestDelete(item); });
        }

        private void DrawAction(Graphics g, Rectangle view, int x, int y, string id, int icon, string tip, bool danger, Action click)
        {
            Rectangle r = new Rectangle(x, y, 36, 36);
            bool hover = _hoverId == id;
            if (hover) Ui.FillRounded(g, r, 10f, danger ? Theme.DangerSoft : Theme.Hex("#EFEDE5"));
            Ui.Icon(g, icon, 9.8f, hover ? (danger ? Theme.Danger : Theme.Text) : Theme.Hex("#9BA7A1"), r.X, r.Y + 1, r.Width, r.Height);
            Rectangle hit = Rectangle.Intersect(r, view);
            AddHit(hit, id, tip, click);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
