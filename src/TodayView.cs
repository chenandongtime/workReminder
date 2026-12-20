using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Dashboard: greeting, next-up hero, today's timeline and focus stats.</summary>
    public class TodayView : Control
    {
        private readonly MainForm _host;
        private readonly ToolTip _tip;
        private readonly UiSelect _homeTopSelect;
        private bool _syncingHomeTop;
        private readonly List<HitRegion> _hits = new List<HitRegion>();
        private string _hoverId;
        private HitRegion _pressedRegion;
        private readonly Timer _homeDragTimer;
        private string _homeDragId;
        private Point _homeDragStart;
        private Point _homeDragLastPoint;
        private bool _homeDragging;
        private bool _homePhysicalHold;
        private int _homeDragTarget = -1;
        private List<string> _homeDragIds;
        private List<Rectangle> _homeDragTiles = new List<Rectangle>();
        private int _scroll;
        private int _maxScroll;
        private Rectangle _viewport;
        private const int RowH = 68;
        private const int RowGap = 8;

        private class HitRegion
        {
            public Rectangle Rect;
            public string Id;
            public string Tip;
            public Action Click;
        }

        private class RowModel
        {
            public OccurrenceView View;
            public bool PreviousOverdue;
            public bool IsGroup;
            public string GroupText;
            public int Y;
            public int Height;
        }

        public TodayView(MainForm host)
        {
            _host = host;
            BackColor = Theme.Bg;
            Dock = DockStyle.Fill;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _tip = new ToolTip();
            _tip.InitialDelay = 450;
            _tip.ReshowDelay = 180;
            _tip.AutoPopDelay = 4000;
            _tip.ShowAlways = false;
            _homeTopSelect = new UiSelect();
            _homeTopSelect.MaxDropdownRows = 8;
            _homeTopSelect.Size = new Size(96, 30);
            _homeTopSelect.BackColor = Theme.Card;
            _homeTopSelect.AccessibleName = "首页持续跟踪显示数量";
            for (int i = 1; i <= 8; i++) _homeTopSelect.Items.Add(new SelectOption("TOP " + i + " 项"));
            _homeTopSelect.SelectedIndexChanged += delegate
            {
                if (_syncingHomeTop) return;
                int count = _homeTopSelect.SelectedIndex + 1;
                if (count >= 1 && count <= 8) _host.SetHomeTrackingTop(count);
            };
            Controls.Add(_homeTopSelect);
            SyncHomeTopSelector();
            _homeDragTimer = new Timer();
            _homeDragTimer.Interval = 35;
            _homeDragTimer.Tick += HomeDragTimer_Tick;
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
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                if (_hits[i].Rect.Contains(p)) return _hits[i];
            }
            return null;
        }

        public void RefreshData()
        {
            SyncHomeTopSelector();
            ClampScroll();
            Invalidate();
        }

        private void SyncHomeTopSelector()
        {
            int top = _host.Data.Settings.HomeTrackingTop;
            if (top < 1 || top > 8) top = 5;
            _syncingHomeTop = true;
            _homeTopSelect.SelectedIndex = top - 1;
            _syncingHomeTop = false;
        }

        private void ClampScroll()
        {
            if (_scroll > _maxScroll) _scroll = _maxScroll;
            if (_scroll < 0) _scroll = 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_homeDragId != null)
            {
                if (!_homeDragging)
                {
                    if (Math.Max(Math.Abs(e.X - _homeDragStart.X), Math.Abs(e.Y - _homeDragStart.Y)) < 5) return;
                    _homeDragging = true;
                    _hoverId = null;
                    Cursor = Cursors.SizeNS;
                    _tip.SetToolTip(this, "");
                    UpdateHomeDragTarget(e.Location);
                    Invalidate();
                    return;
                }
                _homeDragLastPoint = e.Location;
                UpdateHomeDragTarget(e.Location);
                Invalidate();
                return;
            }
            HitRegion h = HitAt(e.Location);
            string id = h != null ? h.Id : null;
            if (id != _hoverId)
            {
                _hoverId = id;
                if (h == null) Cursor = Cursors.Default;
                else if (id.StartsWith("home-track:")) Cursor = Cursors.SizeAll;
                else Cursor = Cursors.Hand;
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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _homeDragId != null) return;
            HitRegion h = HitAt(e.Location);
            if (h != null && h.Id.StartsWith("home-track:"))
            {
                _homeDragId = h.Id.Substring("home-track:".Length);
                _homeDragStart = e.Location;
                _homeDragLastPoint = e.Location;
                _homeDragging = false;
                _homePhysicalHold = false;
                _homeDragTarget = -1;
                _homeDragIds = new List<string>();
                List<ScheduleItem> homeActive = GetActiveOrderedForHome(_host.Data);
                for (int i = 0; i < homeActive.Count; i++) _homeDragIds.Add(homeActive[i].Id);
                Cursor = Cursors.SizeAll;
                try { Capture = true; } catch { }
                _homeDragTimer.Start();
                _tip.SetToolTip(this, "");
            }
            _pressedRegion = h;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_homeDragId != null)
            {
                string id = _homeDragId;
                bool moved = _homeDragging;
                int target = _homeDragTarget;
                _homeDragId = null;
                _homeDragging = false;
                _homeDragTimer.Stop();
                _homePhysicalHold = false;
                try { Capture = false; } catch { }
                Cursor = Cursors.Default;
                _hoverId = null;
                HitRegion homePressed = _pressedRegion;
                _pressedRegion = null;
                if (moved) CommitHomeDrag(id, target);
                else
                {
                    HitRegion homeReleased = HitAt(e.Location);
                    if (homePressed != null && homeReleased != null && homeReleased.Id == homePressed.Id && homePressed.Click != null) homePressed.Click();
                    Invalidate();
                }
                return;
            }
            HitRegion pressed = _pressedRegion;
            _pressedRegion = null;
            if (e.Button != MouseButtons.Left || pressed == null || pressed.Click == null) return;
            HitRegion released = HitAt(e.Location);
            if (released != null && released.Id == pressed.Id) pressed.Click();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_viewport.Contains(e.Location) || _maxScroll <= 0) return;
            int delta = -(e.Delta / 120) * 84;
            if (delta == 0) delta = e.Delta > 0 ? -20 : 20;
            int next = Math.Max(0, Math.Min(_maxScroll, _scroll + delta));
            if (next != _scroll)
            {
                _scroll = next;
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            // Do not abort an armed card drag if capture is revoked. Real mouse input is
            // followed by the polling fallback below, and synthetic messages still arrive.
        }

        private List<ScheduleItem> GetActiveOrderedForHome(AppData data)
        {
            List<ScheduleItem> active = new List<ScheduleItem>();
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                if (item.Ongoing && item.TrackingProgress < 100) active.Add(item);
            }
            active.Sort(delegate(ScheduleItem a, ScheduleItem b)
            {
                int c = a.TrackingOrder.CompareTo(b.TrackingOrder);
                if (c != 0) return c;
                c = b.Important.CompareTo(a.Important);
                if (c != 0) return c;
                c = b.TrackingUpdatedAtTicks.CompareTo(a.TrackingUpdatedAtTicks);
                if (c != 0) return c;
                return string.Compare(a.Title, b.Title, StringComparison.CurrentCulture);
            });
            return active;
        }

        private void UpdateHomeDragTarget(Point p)
        {
            if (_homeDragTiles == null || _homeDragTiles.Count == 0) { _homeDragTarget = -1; return; }
            int best = 0;
            long bestDistance = long.MaxValue;
            for (int i = 0; i < _homeDragTiles.Count; i++)
            {
                Rectangle r = _homeDragTiles[i];
                if (r.Contains(p)) { best = i; bestDistance = -1; break; }
                long dx = p.X - (r.X + r.Width / 2);
                long dy = p.Y - (r.Y + r.Height / 2);
                long d = dx * dx + dy * dy;
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            _homeDragTarget = best;
        }

        private void HomeDragTimer_Tick(object sender, EventArgs e)
        {
            PollHomePhysicalPointer();
        }

        private void PollHomePhysicalPointer()
        {
            if (_homeDragId == null) return;
            bool held = (Control.MouseButtons & MouseButtons.Left) != 0;
            if (held)
            {
                _homePhysicalHold = true;
                Point p = PointToClient(Cursor.Position);
                if (!_homeDragging)
                {
                    if (Math.Max(Math.Abs(p.X - _homeDragStart.X), Math.Abs(p.Y - _homeDragStart.Y)) < 5) return;
                    _homeDragging = true;
                    _hoverId = null;
                    Cursor = Cursors.SizeNS;
                    _tip.SetToolTip(this, "");
                }
                _homeDragLastPoint = p;
                UpdateHomeDragTarget(p);
                Invalidate();
                return;
            }
            if (!_homePhysicalHold) return;
            _homePhysicalHold = false;
            string id = _homeDragId;
            bool moved = _homeDragging;
            int target = _homeDragTarget;
            _homeDragId = null;
            _homeDragging = false;
            _homeDragTimer.Stop();
            try { Capture = false; } catch { }
            Cursor = Cursors.Default;
            _hoverId = null;
            _pressedRegion = null;
            if (moved) CommitHomeDrag(id, target);
            Invalidate();
        }

        private void CommitHomeDrag(string id, int target)
        {
            if (_homeDragIds == null) return;
            int from = _homeDragIds.IndexOf(id);
            if (from < 0) return;
            int visible = Math.Min(_homeDragTiles.Count, _homeDragIds.Count);
            if (target < 0) target = 0;
            if (target >= visible) target = visible - 1;
            if (target == from) return;
            List<string> moved = TrackingReorder.MoveId(_homeDragIds, from, target);
            _host.ReorderTrackingTasks(moved);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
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
            const int pad = 36;
            int contentW = Width - pad * 2;
            if (contentW < 500) return;
            List<OccurrenceView> todayOccs = ScheduleEngine.GetOccurrencesOnDate(data, today);
            List<OccurrenceView> prevOverdue = ScheduleEngine.GetPreviousOverdue(data, today);
            int completedToday = 0;
            int overdueNow = prevOverdue.Count;
            for (int i = 0; i < todayOccs.Count; i++)
            {
                if (todayOccs[i].Completed) completedToday++;
                else if (todayOccs[i].When < now) overdueNow++;
            }
            DrawHeader(g, now, today, todayOccs.Count, completedToday, prevOverdue.Count, contentW);
            OccurrenceView next = ScheduleEngine.GetNextUpcoming(data, now);
            int topHeight = 190;
            int top = 90 + topHeight + 18;
            // Wider windows give the tracking board more room; narrower windows keep the
            // timeline usable by scaling the right column down toward its original width.
            int rightW = Math.Max(306, Math.Min(440, contentW * 42 / 100));
            int gap = 22;
            int leftW = contentW - rightW - gap;
            // The top band shares its right column with the statistics below: the next timed
            // appointment on the left, and a live preview of ongoing tasks on the right.
            Rectangle hero = new Rectangle(pad, 90, leftW, topHeight);
            DrawHero(g, hero, now, today, next, todayOccs.Count, completedToday, prevOverdue.Count, data.Items.Count);
            Rectangle homeTracking = new Rectangle(pad + leftW + gap, 90, rightW, topHeight);
            DrawHomeTracking(g, homeTracking, data);
            Rectangle left = new Rectangle(pad, top, leftW, Height - top - 24);
            Rectangle right = new Rectangle(pad + leftW + gap, top, rightW, Height - top - 24);
            DrawTimeline(g, left, now, today, todayOccs, prevOverdue, data);
            int progH = 216;
            Rectangle prog = new Rectangle(right.X, right.Y, right.Width, progH);
            DrawProgress(g, prog, todayOccs.Count, completedToday, overdueNow);
            Rectangle upcoming = new Rectangle(right.X, right.Y + progH + 18, right.Width, right.Height - progH - 18);
            DrawUpcoming(g, upcoming, today, data);
            ClampScroll();
        }

        private void DrawHeader(Graphics g, DateTime now, DateTime today, int todayTotal, int completed, int prevOverdue, int contentW)
        {
            string greet = now.Hour < 5 ? "夜深了" : (now.Hour < 11 ? "早上好" : (now.Hour < 13 ? "中午好" : (now.Hour < 18 ? "下午好" : "晚上好")));
            string title = greet + "，今天也要从容一点";
            Ui.Text(g, title, Theme.Ui(23f, true), Theme.Text, new RectangleF(36, 12, contentW - 160, 40), StringAlignment.Near, StringAlignment.Center, true);
            string summary;
            if (todayTotal == 0)
            {
                summary = "今天暂无安排，享受从容的一天";
            }
            else if (completed == todayTotal)
            {
                summary = "今天的 " + todayTotal + " 项安排已全部完成，真不错";
            }
            else
            {
                summary = "今天有 " + todayTotal + " 项安排，已完成 " + completed + " 项";
            }
            if (prevOverdue > 0) summary += "，另有 " + prevOverdue + " 项逾期未完成";
            string sub = today.ToString("M月d日") + "  " + Catalog.WeekFull[(int)today.DayOfWeek] + "  ·  " + summary;
            Ui.Text(g, sub, Theme.Ui(9.3f), Theme.TextSoft, new RectangleF(37, 51, contentW - 170, 26), StringAlignment.Near, StringAlignment.Center, true);

            Rectangle btn = new Rectangle(36 + contentW - 132, 20, 132, 44);
            bool hover = _hoverId == "new";
            Color c1 = hover ? Theme.Hex("#237E6B") : Theme.Green;
            Color c2 = hover ? Theme.Hex("#1A6554") : Theme.GreenDark;
            Ui.FillGradient(g, btn, 14f, c1, c2, 90f);
            Ui.Icon(g, Theme.IcoAdd, 9.5f, Color.White, btn.X + 20, btn.Y + 11, 22, 22);
            Ui.Text(g, "新建日程", Theme.Ui(9.5f, true), Color.White, new RectangleF(btn.X + 45, btn.Y, 80, btn.Height), StringAlignment.Near, StringAlignment.Center, false);
            AddHit(btn, "new", "新建一项日程", delegate { _host.OpenNew(null); });
        }

        /// <summary>
        /// Live homepage preview of active ongoing tasks. It mirrors the dedicated board's
        /// ordering (important first, then recently updated) without requiring a view switch.
        /// </summary>
        private void DrawHomeTracking(Graphics g, Rectangle card, AppData data)
        {
            _homeDragTiles.Clear();
            Ui.FillRounded(g, card, 20f, Theme.Card);
            Ui.DrawRounded(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f), 20f, Theme.CardBorder, 1f);
            List<ScheduleItem> active = new List<ScheduleItem>();
            int completed = 0;
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                if (!item.Ongoing) continue;
                if (item.TrackingProgress >= 100) completed++;
                else active.Add(item);
            }
            active.Sort(delegate(ScheduleItem a, ScheduleItem b)
            {
                int c = a.TrackingOrder.CompareTo(b.TrackingOrder);
                if (c != 0) return c;
                c = b.Important.CompareTo(a.Important);
                if (c != 0) return c;
                c = b.TrackingUpdatedAtTicks.CompareTo(a.TrackingUpdatedAtTicks);
                if (c != 0) return c;
                return string.Compare(a.Title, b.Title, StringComparison.CurrentCulture);
            });
            // Respect the user's TOP N preference, while still fitting the available panel
            // capacity on narrower windows. The full ranked list always remains one click away.
            int topLimit = data.Settings.HomeTrackingTop;
            if (topLimit < 1 || topLimit > 8) topLimit = 5;
            int cols = card.Width >= 380 ? 2 : 1;
            int capacity = cols == 2 ? 8 : 4;
            int shown = Math.Min(capacity, Math.Min(topLimit, active.Count));

            Ui.Circle(g, card.X + 35f, card.Y + 28f, 14f, Theme.GreenSoft);
            Ui.Icon(g, Theme.IcoSync, 9.8f, Theme.Green, card.X + 21f, card.Y + 14f, 28f, 28f);
            Font tf = Theme.Ui(12.2f, true);
            Ui.Text(g, "持续跟踪", tf, Theme.Text, new RectangleF(card.X + 57, card.Y + 13, 84, 28), StringAlignment.Near, StringAlignment.Center, false);
            float countX = card.X + 57 + Ui.Measure(g, "持续跟踪", tf) + 6;
            _homeTopSelect.Location = new Point((int)Math.Round(countX), card.Y + 14);
            if (active.Count > 0)
            {
                float tailX = _homeTopSelect.Right + 8f;
                float tailW = card.Right - 78 - 8 - tailX;
                if (tailW > 56f)
                {
                    Ui.Text(g, "· 共 " + active.Count + " 项进行中", Theme.Ui(8.1f), Theme.TextMuted,
                        new RectangleF(tailX, card.Y + 16, tailW, 23), StringAlignment.Near, StringAlignment.Center, false);
                }
            }
            Rectangle link = new Rectangle(card.Right - 78, card.Y + 13, 54, 29);
            bool hoverAll = _hoverId == "home-track-all";
            Ui.Text(g, "全部", Theme.Ui(8.3f, true), hoverAll ? Theme.Green : Theme.TextMuted, new RectangleF(link.X, link.Y, 36, link.Height), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Icon(g, Theme.IcoRight, 7.7f, hoverAll ? Theme.Green : Theme.TextMuted, link.X + 32, link.Y + 5, 19, 19);
            AddHit(link, "home-track-all", "打开「持续跟踪」完整列表", delegate { _host.ShowView(ViewKind.Tracking); });

            if (active.Count == 0)
            {
                int emptyY = card.Y + 46 + Math.Max(0, (card.Height - 56 - 82) / 2);
                Ui.Text(g, "当前没有进行中的跟踪任务", Theme.Ui(9.3f, true), Theme.TextSoft, new RectangleF(card.X + 24, emptyY, card.Width - 48, 23), StringAlignment.Near, StringAlignment.Center, false);
                string emptyDesc = completed > 0 ? "已完成的 " + completed + " 项可在完整列表中回顾" : "长期推进的事，也可以不设日期慢慢完成";
                Ui.Text(g, emptyDesc, Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(card.X + 24, emptyY + 22, card.Width - 48, 22), StringAlignment.Near, StringAlignment.Center, true);
                Rectangle nb = new Rectangle(card.X + 24, emptyY + 52, 104, 30);
                bool hoverNew = _hoverId == "home-track-new";
                Ui.FillRounded(g, nb, 10f, hoverNew ? Theme.Green : Theme.GreenSoft);
                Ui.Icon(g, Theme.IcoAdd, 8.2f, hoverNew ? Color.White : Theme.GreenDark, nb.X + 12, nb.Y + 6, 18, 18);
                Ui.Text(g, "新建跟踪", Theme.Ui(8.5f, true), hoverNew ? Color.White : Theme.GreenDark, new RectangleF(nb.X + 33, nb.Y, 67, nb.Height), StringAlignment.Near, StringAlignment.Center, false);
                AddHit(nb, "home-track-new", "新建一项持续跟踪任务", delegate { _host.OpenNewOngoing(); });
                return;
            }

            // The enlarged panel uses two compact columns. It shows the configured TOP N
            // (up to eight here), with full titles still available as tooltips.
            float gapX = 10f;
            float tileW = (card.Width - 32f - gapX * (cols - 1)) / cols;
            int tileH = 30;
            int rowStep = 34;
            int rowCount = (shown + cols - 1) / cols;
            int totalH = rowCount * rowStep - 4;
            int startY = card.Y + 46 + Math.Max(0, (card.Height - 56 - totalH) / 2);
            for (int i = 0; i < shown; i++)
            {
                ScheduleItem item = active[i];
                Theme.CatColor cc = Theme.Cat(item.Category);
                int progress = Math.Max(0, Math.Min(100, item.TrackingProgress));
                int col = i % cols;
                int rowIndex = i / cols;
                RectangleF row = new RectangleF(card.X + 16 + col * (tileW + gapX), startY + rowIndex * rowStep, tileW, tileH);
                _homeDragTiles.Add(Rectangle.Round(row));
                string id = "home-track:" + item.Id;
                bool hover = _hoverId == id;
                if (hover) Ui.FillRounded(g, row, 9f, Theme.Hex("#F3F8F5"));
                Ui.FillRounded(g, new RectangleF(row.X + 7f, row.Y + 6f, 3.2f, 18f), 1.6f, cc.Main);
                float tx = row.X + 16f;
                if (item.Important)
                {
                    Ui.Icon(g, Theme.IcoStar, 7.25f, Theme.Hex("#E4A237"), tx - 1, row.Y - 1, 17, 19);
                    tx += 17;
                }
                Ui.Text(g, item.Title, Theme.Ui(8.6f, true), hover ? cc.Dark : Theme.Text, new RectangleF(tx, row.Y - 1, row.Right - 45 - tx, 20), StringAlignment.Near, StringAlignment.Center, true);
                Ui.Text(g, progress + "%", Theme.Num(9f, true), progress > 0 ? cc.Dark : Theme.TextMuted, new RectangleF(row.Right - 44, row.Y - 2, 35, 21), StringAlignment.Far, StringAlignment.Center, false);
                float barX = row.X + 16f;
                float barY = row.Y + 21f;
                float barW = row.Width - 28f;
                float barH = 4.5f;
                Ui.FillRounded(g, new RectangleF(barX, barY, barW, barH), barH / 2f, Theme.Hex("#E7EFEA"));
                if (progress > 0)
                {
                    float fillW = Math.Max(barH, barW * progress / 100f);
                    if (fillW > barW) fillW = barW;
                    Ui.FillGradient(g, new RectangleF(barX, barY, fillW, barH), barH / 2f, Theme.Mix(cc.Main, Color.White, 0.18f), cc.Main, 0f);
                }
                int draggingFrom = _homeDragId == null || _homeDragIds == null ? -1 : _homeDragIds.IndexOf(_homeDragId);
                if (_homeDragging && _homeDragTarget == i && draggingFrom != i)
                {
                    Ui.DrawRounded(g, new RectangleF(row.X + 1f, row.Y + 1f, row.Width - 2f, row.Height - 2f), 8f, Theme.Green, 2f);
                }
                AddHit(Rectangle.Round(row), id, "按住卡片拖动调整优先级 · 单击更新「" + item.Title + "」的进展", delegate { _host.OpenProgressUpdate(item); });
            }
        }

        private void DrawHero(Graphics g, Rectangle r, DateTime now, DateTime today, OccurrenceView next, int todayTotal, int completed, int prevOverdue, int totalItems)
        {
            RectangleF rf = new RectangleF(r.X, r.Y, r.Width, r.Height);
            Ui.Shadow(g, rf, 22f, 24, 10f, 4.5f);
            // The card is taller now so it can sit beside the larger tracking panel. Keep the
            // original 154 px content composition vertically centred inside the full backdrop.
            int oy = Math.Max(0, (r.Height - 154) / 2);
            r.Y += oy;
            r.Height -= oy * 2;
            using (GraphicsPath clip = Ui.Rounded(rf, 22f))
            {
                g.SetClip(clip, CombineMode.Replace);
                using (LinearGradientBrush b = new LinearGradientBrush(rf, Theme.Hex("#195347"), Theme.Hex("#0E3932"), 4f))
                {
                    g.FillRectangle(b, rf);
                }
                // airy decorative rings on the right
                using (Pen ring = new Pen(Color.FromArgb(20, 255, 255, 255), 26f))
                {
                    g.DrawEllipse(ring, r.Right - 124, r.Top - 86, 222, 222);
                }
                using (Pen ring2 = new Pen(Color.FromArgb(26, Theme.Mint), 2f))
                {
                    g.DrawEllipse(ring2, r.Right - 182, r.Top + 50, 128, 128);
                    g.DrawEllipse(ring2, r.Right - 86, r.Top + 108, 74, 74);
                }
                Ui.Circle(g, r.Right - 122, r.Top + 118, 5f, Color.FromArgb(190, Theme.Coral));
                g.ResetClip();
            }
            float leftX = r.X + 34;
            Ui.Icon(g, Theme.IcoBell, 8.6f, Theme.Mint, leftX - 1, r.Y + 22, 19, 19);
            Ui.Text(g, next != null ? "下一项日程" : "日程速览", Theme.Ui(8.6f, true), Theme.Mint, new RectangleF(leftX + 23, r.Y + 21, 220, 21), StringAlignment.Near, StringAlignment.Center, false);

            int rightArea = 264;
            float titleW = r.Width - 34 - rightArea - 20;
            if (next != null)
            {
                ScheduleItem item = next.Item;
                Ui.Text(g, item.Title, Theme.Ui(19f, true), Color.White, new RectangleF(leftX, r.Y + 45, titleW, 38), StringAlignment.Near, StringAlignment.Center, true);
                Theme.CatColor cc = Theme.Cat(item.Category);
                float mx = leftX;
                Ui.Icon(g, Theme.IcoCalendar, 9.4f, Theme.Hex("#BFE5D8"), mx, r.Y + 97, 19, 19);
                mx += 24;
                string wt = Catalog.FriendlyDate(next.When, today) + " " + Catalog.WeekShort[(int)next.When.DayOfWeek] + "  " + next.When.ToString("HH:mm");
                Ui.Text(g, wt, Theme.Ui(9.4f, true), Theme.Hex("#E3F2EB"), new RectangleF(mx, r.Y + 95, 240, 23), StringAlignment.Near, StringAlignment.Center, false);
                mx += Ui.Measure(g, wt, Theme.Ui(9.4f, true)) + 18;
                string cn = Catalog.CategoryName(item.Category);
                float pillW = 30f + Ui.Measure(g, cn, Theme.Ui(8.3f, true));
                if (pillW < 64f) pillW = 64f;
                if (mx + pillW < r.Right - rightArea)
                {
                    RectangleF pill = new RectangleF(mx, r.Y + 95, pillW, 24);
                    Ui.FillRounded(g, pill, 12f, cc.Soft);
                    Ui.Circle(g, pill.X + 14, pill.Y + 12, 3.4f, cc.Main);
                    Ui.Text(g, cn, Theme.Ui(8.3f, true), cc.Dark, new RectangleF(pill.X + 22, pill.Y, pill.Width - 26, pill.Height), StringAlignment.Near, StringAlignment.Center, false);
                }
                // dotted divider
                using (Pen p = new Pen(Color.FromArgb(42, 255, 255, 255), 1f))
                {
                    p.DashPattern = new float[] { 2f, 3f };
                    g.DrawLine(p, r.Right - rightArea, r.Y + 28, r.Right - rightArea, r.Bottom - 28);
                }
                float cx = r.Right - rightArea / 2f;
                Ui.Text(g, "距离开始还有", Theme.Ui(8.5f), Theme.Hex("#A8D8C9"), new RectangleF(cx - 120, r.Y + 30, 240, 22), StringAlignment.Center, StringAlignment.Center, false);
                TimeSpan diff = next.When - now;
                string cd;
                if (diff.TotalSeconds < 60 && diff.TotalSeconds > -30) cd = "即将开始";
                else
                {
                    int totalMin = (int)Math.Ceiling(diff.TotalMinutes);
                    if (totalMin < 1) totalMin = 1;
                    int days = totalMin / 1440;
                    int hours = (totalMin % 1440) / 60;
                    int mins = totalMin % 60;
                    if (days > 0) cd = days + " 天" + (hours > 0 ? " " + hours + " 小时" : "");
                    else if (hours > 0) cd = hours + " 小时" + (mins > 0 ? " " + mins + " 分钟" : "");
                    else cd = mins + " 分钟";
                }
                Font bigFont = Theme.Ui(cd.Length > 10 ? 17.5f : 21f, true);
                Ui.Text(g, cd, bigFont, Color.White, new RectangleF(cx - 125, r.Y + 55, 250, 44), StringAlignment.Center, StringAlignment.Center, false);
                string tail = item.ReminderMinutes >= 0 ? Catalog.ReminderName(item.ReminderMinutes) : "仅记录，不提醒";
                Ui.Text(g, tail, Theme.Ui(8.1f), Theme.Hex("#9ECFC0"), new RectangleF(cx - 120, r.Y + 105, 240, 22), StringAlignment.Center, StringAlignment.Center, false);
                string heroId = "hero:" + item.Id;
                AddHit(r, heroId, "点击查看或编辑这项日程", delegate { _host.OpenEdit(item); });
            }
            else
            {
                string title, meta;
                int icon = Theme.IcoCheckCircle;
                if (totalItems == 0)
                {
                    title = "开始规划你的一天";
                    meta = "新建第一条日程，到点我会准时提醒你";
                    icon = Theme.IcoBell;
                }
                else if (todayTotal > 0 && completed == todayTotal && prevOverdue == 0)
                {
                    title = "今天的日程都完成了";
                    meta = "做得不错，剩下的时间留给自己吧";
                    icon = Theme.IcoCheckCircle;
                }
                else
                {
                    title = "此刻没有即将开始的安排";
                    meta = "回顾一下今日日程，或为接下来做个小计划";
                    icon = Theme.IcoCheckCircle;
                }
                Ui.Text(g, title, Theme.Ui(19f, true), Color.White, new RectangleF(leftX, r.Y + 45, r.Width - 290, 38), StringAlignment.Near, StringAlignment.Center, true);
                Ui.Text(g, meta, Theme.Ui(9.4f), Theme.Hex("#CDE7DD"), new RectangleF(leftX, r.Y + 93, r.Width - 300, 26), StringAlignment.Near, StringAlignment.Center, true);
                float cx = r.Right - rightArea / 2f + 22;
                Ui.Circle(g, cx, r.Y + r.Height / 2f, 38f, Color.FromArgb(26, 255, 255, 255));
                Ui.CircleOutline(g, cx, r.Y + r.Height / 2f, 38f, Color.FromArgb(80, Theme.Mint), 1.4f);
                Ui.Icon(g, icon, 22f, Theme.Mint, cx - 31, r.Y + r.Height / 2f - 32, 62, 62);
            }
        }

        private void DrawTimeline(Graphics g, Rectangle card, DateTime now, DateTime today, List<OccurrenceView> todayOccs, List<OccurrenceView> prevOverdue, AppData data)
        {
            Ui.Shadow(g, new RectangleF(card.X, card.Y, card.Width, card.Height), 20f, 12, 6f, 3f);
            Ui.FillRounded(g, card, 20f, Theme.Card);
            Ui.DrawRounded(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f), 20f, Theme.CardBorder, 1f);
            Ui.Text(g, "今日日程", Theme.Ui(13f, true), Theme.Text, new RectangleF(card.X + 24, card.Y + 18, 180, 30), StringAlignment.Near, StringAlignment.Center, false);
            int totalShown = todayOccs.Count + prevOverdue.Count;
            Ui.Text(g, totalShown > 0 ? "共 " + totalShown + " 项" : "", Theme.Ui(8.6f), Theme.TextMuted, new RectangleF(card.Right - 132, card.Y + 20, 108, 26), StringAlignment.Far, StringAlignment.Center, false);

            Rectangle view = new Rectangle(card.X + 12, card.Y + 60, card.Width - 28, card.Height - 72);
            _viewport = view;
            int cw = view.Width;
            if (totalShown == 0)
            {
                _maxScroll = 0;
                DrawTodayEmpty(g, view);
                return;
            }
            List<RowModel> rows = new List<RowModel>();
            int y = 0;
            if (prevOverdue.Count > 0)
            {
                RowModel gh = new RowModel();
                gh.IsGroup = true;
                gh.GroupText = "逾期未完成 · " + prevOverdue.Count;
                gh.Y = y;
                gh.Height = 28;
                rows.Add(gh);
                y += 28;
                for (int i = 0; i < prevOverdue.Count; i++)
                {
                    RowModel rm = new RowModel();
                    rm.View = prevOverdue[i];
                    rm.PreviousOverdue = true;
                    rm.Y = y;
                    rm.Height = RowH;
                    rows.Add(rm);
                    y += RowH + RowGap;
                }
            }
            // Actionable items first (unfinished, earliest first), completed ones collected at the bottom.
            List<OccurrenceView> pending = new List<OccurrenceView>();
            List<OccurrenceView> done = new List<OccurrenceView>();
            for (int i = 0; i < todayOccs.Count; i++)
            {
                if (todayOccs[i].Completed) done.Add(todayOccs[i]);
                else pending.Add(todayOccs[i]);
            }
            if (pending.Count > 0)
            {
                if (prevOverdue.Count > 0 || done.Count > 0)
                {
                    RowModel gh2 = new RowModel();
                    gh2.IsGroup = true;
                    gh2.GroupText = "今天 · 待办";
                    gh2.Y = y + 2;
                    gh2.Height = 28;
                    rows.Add(gh2);
                    y += 30;
                }
                for (int i = 0; i < pending.Count; i++)
                {
                    RowModel rm = new RowModel();
                    rm.View = pending[i];
                    rm.PreviousOverdue = false;
                    rm.Y = y;
                    rm.Height = RowH;
                    rows.Add(rm);
                    y += RowH + RowGap;
                }
            }
            if (done.Count > 0)
            {
                RowModel ghd = new RowModel();
                ghd.IsGroup = true;
                ghd.GroupText = "已完成 · " + done.Count;
                ghd.Y = y + 2;
                ghd.Height = 28;
                rows.Add(ghd);
                y += 30;
                for (int i = 0; i < done.Count; i++)
                {
                    RowModel rm = new RowModel();
                    rm.View = done[i];
                    rm.PreviousOverdue = false;
                    rm.Y = y;
                    rm.Height = RowH;
                    rows.Add(rm);
                    y += RowH + RowGap;
                }
            }
            int totalH = y - RowGap;
            _maxScroll = Math.Max(0, totalH - view.Height);
            ClampScroll();

            GraphicsState state = g.Save();
            g.SetClip(view);
            for (int i = 0; i < rows.Count; i++)
            {
                RowModel row = rows[i];
                int ry = view.Y + row.Y - _scroll;
                if (ry + row.Height < view.Top - 2 || ry > view.Bottom + 2) continue;
                if (row.IsGroup)
                {
                    bool overdueGroup = row.GroupText.StartsWith("逾期");
                    bool doneGroup = row.GroupText.StartsWith("已完成");
                    Color gc = overdueGroup ? Theme.CoralDark : (doneGroup ? Theme.Green : Theme.TextMuted);
                    Rectangle hr = new Rectangle(view.X + 8, ry, cw - 16, row.Height);
                    Ui.Text(g, row.GroupText, Theme.Ui(8.5f, true), gc, new RectangleF(hr.X, hr.Y, 260, hr.Height), StringAlignment.Near, StringAlignment.Center, false);
                    if (overdueGroup || doneGroup)
                    {
                        float tw = Ui.Measure(g, row.GroupText, Theme.Ui(8.5f, true));
                        using (Pen p = new Pen(Theme.Divider, 1f)) g.DrawLine(p, hr.X + tw + 16, hr.Y + row.Height / 2f, hr.Right - 4, hr.Y + row.Height / 2f);
                    }
                    continue;
                }
                DrawRow(g, view, ry, row, now, today);
            }
            g.Restore(state);

            if (_maxScroll > 0)
            {
                float trackX = card.Right - 10f;
                float trackTop = view.Top + 4;
                float trackH = view.Height - 8;
                Ui.FillRounded(g, new RectangleF(trackX, trackTop, 3f, trackH), 1.5f, Theme.Hex("#F2EFE8"));
                float thumbH = Math.Max(34f, trackH * view.Height / totalH);
                float thumbY = trackTop + (trackH - thumbH) * _scroll / _maxScroll;
                Ui.FillRounded(g, new RectangleF(trackX, thumbY, 3f, thumbH), 1.5f, Theme.Hex("#BFCAC3"));
            }
        }

        private void DrawTodayEmpty(Graphics g, Rectangle view)
        {
            float cx = view.X + view.Width / 2f;
            float cy = view.Y + view.Height / 2f - 24;
            Ui.Circle(g, cx, cy, 40f, Theme.GreenSoft);
            Ui.Circle(g, cx + 30, cy - 27, 7f, Theme.CoralSoft);
            Ui.Circle(g, cx + 30, cy - 27, 3.1f, Theme.Coral);
            Ui.Icon(g, Theme.IcoCalendar, 21f, Theme.Green, cx - 30, cy - 31, 60, 60);
            Ui.Text(g, "今天还没有安排", Theme.Ui(12f, true), Theme.Text, new RectangleF(cx - 180, cy + 54, 360, 28), StringAlignment.Center, StringAlignment.Center, false);
            Ui.Text(g, "点击「新建日程」，为今天记下一件值得期待的事", Theme.Ui(8.8f), Theme.TextMuted, new RectangleF(cx - 230, cy + 83, 460, 24), StringAlignment.Center, StringAlignment.Center, false);
        }

        private void DrawRow(Graphics g, Rectangle view, int ry, RowModel rm, DateTime now, DateTime today)
        {
            OccurrenceView v = rm.View;
            ScheduleItem item = v.Item;
            bool done = v.Completed;
            bool past = !done && (rm.PreviousOverdue || v.When < now);
            Theme.CatColor cc = Theme.Cat(item.Category);
            Rectangle row = new Rectangle(view.X, ry, view.Width, RowH);
            string baseId = item.Id + ":" + v.When.Ticks.ToString();
            bool hoverRow = _hoverId == "row:" + baseId;
            Color rowBg = done ? Theme.Hex("#FBFBF8") : Theme.Hex("#FAF8F3");
            if (hoverRow) rowBg = done ? Theme.Hex("#F6F6F1") : Theme.Hex("#F3F0E7");
            Ui.FillRounded(g, row, 14f, rowBg);
            AddHit(row, "row:" + baseId, "点击编辑日程", delegate { _host.OpenEdit(item); });

            // Time column
            int timeX = row.X + 16;
            if (rm.PreviousOverdue)
            {
                string dayLabel = v.When.Date == today.AddDays(-1) ? "昨天" : v.When.ToString("M月d日");
                Ui.Text(g, dayLabel, Theme.Ui(9.2f, true), Theme.CoralDark, new RectangleF(timeX, row.Y + 12, 72, 23), StringAlignment.Near, StringAlignment.Center, true);
                Ui.Text(g, v.When.ToString("HH:mm"), Theme.Num(8.2f, true), Theme.TextMuted, new RectangleF(timeX, row.Y + 35, 72, 19), StringAlignment.Near, StringAlignment.Center, false);
            }
            else
            {
                Ui.Text(g, v.When.ToString("HH:mm"), Theme.Num(11f, true), done ? Theme.TextFaint : (past ? Theme.CoralDark : Theme.Text), new RectangleF(timeX, row.Y + 13, 72, 24), StringAlignment.Near, StringAlignment.Center, false);
                if (done) Ui.Text(g, "已完成", Theme.Ui(7.8f), Theme.Green, new RectangleF(timeX, row.Y + 37, 72, 18), StringAlignment.Near, StringAlignment.Center, false);
                else if (past) Ui.Text(g, "已过时", Theme.Ui(7.8f), Theme.CoralDark, new RectangleF(timeX, row.Y + 37, 72, 18), StringAlignment.Near, StringAlignment.Center, false);
                else if (item.Important) Ui.Text(g, "重要", Theme.Ui(7.8f, true), Theme.Hex("#C48725"), new RectangleF(timeX, row.Y + 37, 72, 18), StringAlignment.Near, StringAlignment.Center, false);
            }

            // coloured accent bar
            Color bar = done ? Theme.Hex("#CCD5CF") : cc.Main;
            Ui.FillRounded(g, new RectangleF(row.X + 94, row.Y + 18, 3.5f, 32), 1.7f, bar);

            int contentX = row.X + 110;
            int controlsLeft = row.Right - 124;
            int titleX = contentX;
            if (item.Important)
            {
                Ui.Icon(g, Theme.IcoStar, 9.2f, done ? Theme.TextFaint : Theme.Hex("#E4A237"), contentX - 1, row.Y + 12, 22, 22);
                titleX += 23;
            }
            int titleW = Math.Max(40, controlsLeft - titleX - 8);
            Font titleFont = done ? Theme.Font(10.4f, FontStyle.Strikeout, Theme.UiFamily) : Theme.Ui(10.4f, true);
            Ui.Text(g, item.Title, titleFont, done ? Theme.TextFaint : Theme.Text, new RectangleF(titleX, row.Y + 10, titleW, 25), StringAlignment.Near, StringAlignment.Center, true);
            string meta = Catalog.CategoryName(item.Category);
            if (item.Repeat != RepeatKind.None) meta += " · " + Catalog.DescribeRepeat(item);
            string notes = (item.Notes ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (notes.Length > 0) meta += " · " + notes;
            Ui.Text(g, meta, Theme.Ui(8.4f), done ? Theme.TextFaint : Theme.TextMuted, new RectangleF(contentX, row.Y + 36, Math.Max(40, controlsLeft - contentX - 4), 22), StringAlignment.Near, StringAlignment.Center, true);

            // Round completion control
            float cxBox = row.Right - 36;
            float cyBox = row.Y + RowH / 2f;
            string doneId = "done:" + baseId;
            bool hovDone = _hoverId == doneId;
            Color accent = done ? Theme.Green : (past ? Theme.Coral : Theme.Green);
            Ui.DrawCheckbox(g, cxBox, cyBox, 12f, done, accent, hovDone);
            Rectangle doneRect = new Rectangle((int)cxBox - 18, (int)cyBox - 18, 36, 36);
            if (doneRect.Bottom > view.Bottom + 10) doneRect.Height -= doneRect.Bottom - (view.Bottom + 10);
            AddHit(doneRect, doneId, done ? "标记为未完成" : "标记为已完成", delegate { _host.ToggleCompleted(item, v.When, !v.Completed); });

            DrawMiniIcon(g, view, row.Right - 84, row.Y + 17, "edit:" + baseId, Theme.IcoEdit, "编辑日程", delegate { _host.OpenEdit(item); });
            DrawMiniIcon(g, view, row.Right - 120, row.Y + 17, "del:" + baseId, Theme.IcoDelete, "删除日程", delegate { _host.RequestDelete(item); });
        }

        private void DrawMiniIcon(Graphics g, Rectangle view, int x, int y, string id, int icon, string tip, Action click)
        {
            Rectangle r = new Rectangle(x, y, 34, 34);
            bool hover = _hoverId == id;
            bool danger = id.StartsWith("del:");
            if (hover) Ui.FillRounded(g, r, 10f, danger ? Theme.DangerSoft : Theme.Hex("#EDEAE0"));
            Ui.Icon(g, icon, 9.3f, hover ? (danger ? Theme.Danger : Theme.Text) : Theme.Hex("#A0ABA5"), r.X, r.Y + 1, r.Width, r.Height);
            Rectangle hit = Rectangle.Intersect(r, new Rectangle(view.X, Math.Max(view.Y, r.Y), view.Width, Math.Min(view.Bottom, r.Bottom) - Math.Max(view.Y, r.Y)));
            AddHit(hit, id, tip, click);
        }

        private void DrawProgress(Graphics g, Rectangle card, int total, int completed, int overdue)
        {
            Ui.FillRounded(g, card, 20f, Theme.Card);
            Ui.DrawRounded(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f), 20f, Theme.CardBorder, 1f);
            Ui.Text(g, "今日进度", Theme.Ui(12.5f, true), Theme.Text, new RectangleF(card.X + 24, card.Y + 18, 180, 28), StringAlignment.Near, StringAlignment.Center, false);
            int shift = Math.Max(0, (card.Width - 306) / 2);
            float cx = card.X + 84 + shift;
            float cy = card.Y + 124;
            float radius = 43f;
            using (Pen bgPen = new Pen(Theme.Hex("#E9F1EC"), 9f))
            {
                g.DrawEllipse(bgPen, cx - radius, cy - radius, radius * 2f, radius * 2f);
            }
            float percent = total > 0 ? (float)completed / total : 0f;
            if (percent > 0f)
            {
                using (Pen fg = new Pen(Theme.Green, 9f))
                {
                    fg.StartCap = LineCap.Round;
                    fg.EndCap = LineCap.Round;
                    if (percent >= 0.9999f)
                    {
                        g.DrawEllipse(fg, cx - radius, cy - radius, radius * 2f, radius * 2f);
                    }
                    else
                    {
                        g.DrawArc(fg, cx - radius, cy - radius, radius * 2f, radius * 2f, -90f, 360f * percent);
                    }
                }
            }
            int pct = (int)Math.Round(percent * 100);
            string ptext = pct + "%";
            Font pfont = Theme.Num(15.5f, true);
            SizeF ps = Ui.MeasureBox(g, ptext, pfont);
            Ui.Text(g, ptext, pfont, Theme.Text, new RectangleF(cx - 42, cy - 18, 84, 26), StringAlignment.Center, StringAlignment.Center, false);
            Ui.Text(g, "完成率", Theme.Ui(7.4f), Theme.TextMuted, new RectangleF(cx - 42, cy + 7, 84, 18), StringAlignment.Center, StringAlignment.Center, false);

            int sx = card.X + 158 + shift;
            DrawStat(g, sx, card.Y + 78, Theme.Hex("#2B9C8B"), "已完成", completed);
            DrawStat(g, sx, card.Y + 113, Theme.Amber, "待完成", Math.Max(0, total - completed));
            DrawStat(g, sx, card.Y + 148, Theme.Coral, "已逾期", overdue);
        }

        private void DrawStat(Graphics g, int x, int y, Color dot, string label, int value)
        {
            Ui.Circle(g, x + 4, y + 13, 3.6f, dot);
            Ui.Text(g, label, Theme.Ui(8.8f), Theme.TextSoft, new RectangleF(x + 15, y, 64, 26), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, value + " 项", Theme.Ui(9.4f, true), Theme.Text, new RectangleF(x + 65, y, 68, 26), StringAlignment.Far, StringAlignment.Center, false);
        }

        private void DrawUpcoming(Graphics g, Rectangle card, DateTime today, AppData data)
        {
            Ui.FillRounded(g, card, 20f, Theme.Card);
            Ui.DrawRounded(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f), 20f, Theme.CardBorder, 1f);
            Ui.Text(g, "未来 7 天", Theme.Ui(12.5f, true), Theme.Text, new RectangleF(card.X + 24, card.Y + 18, 170, 28), StringAlignment.Near, StringAlignment.Center, false);
            DateTime from = today.AddDays(1);
            List<OccurrenceView> upcoming = ScheduleEngine.GetUpcomingInstances(data, from, from.AddDays(7));
            if (upcoming.Count == 0)
            {
                float cx = card.X + card.Width / 2f;
                float cy = card.Y + card.Height / 2f + 4;
                Ui.Circle(g, cx, cy - 26, 27f, Theme.AmberSoft);
                Ui.Icon(g, Theme.IcoCalendar, 15f, Theme.Hex("#C68C2F"), cx - 21, cy - 47, 42, 42);
                Ui.Text(g, "接下来 7 天暂无安排", Theme.Ui(9.4f, true), Theme.TextSoft, new RectangleF(cx - 125, cy + 12, 250, 24), StringAlignment.Center, StringAlignment.Center, false);
                Ui.Text(g, "可以提前规划一些事情", Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(cx - 125, cy + 36, 250, 21), StringAlignment.Center, StringAlignment.Center, false);
                return;
            }
            Ui.Text(g, "共 " + upcoming.Count + " 项", Theme.Ui(8.4f), Theme.TextMuted, new RectangleF(card.Right - 118, card.Y + 19, 94, 26), StringAlignment.Far, StringAlignment.Center, false);
            int maxRows = Math.Min(4, Math.Max(1, (card.Height - 84) / 50));
            int shown = Math.Min(maxRows, upcoming.Count);
            for (int i = 0; i < shown; i++)
            {
                OccurrenceView v = upcoming[i];
                ScheduleItem item = v.Item;
                Theme.CatColor cc = Theme.Cat(item.Category);
                Rectangle row = new Rectangle(card.X + 16, card.Y + 56 + i * 50, card.Width - 32, 48);
                string id = "up:" + item.Id + ":" + v.When.Ticks.ToString();
                bool hover = _hoverId == id;
                if (hover) Ui.FillRounded(g, row, 12f, Theme.Hex("#F7F5EF"));
                RectangleF tile = new RectangleF(row.X + 6, row.Y + 4, 46, 40);
                Ui.FillRounded(g, tile, 11f, cc.Soft);
                Ui.Text(g, v.When.ToString("M/d"), Theme.Num(8.2f, true), cc.Dark, new RectangleF(tile.X, tile.Y + 3, tile.Width, 18), StringAlignment.Center, StringAlignment.Center, false);
                Ui.Text(g, Catalog.WeekShort[(int)v.When.DayOfWeek], Theme.Ui(7.1f), cc.Dark, new RectangleF(tile.X, tile.Y + 19, tile.Width, 16), StringAlignment.Center, StringAlignment.Center, false);
                float tx = tile.Right + 12;
                if (item.Important) Ui.Icon(g, Theme.IcoStar, 7.4f, Theme.Hex("#E4A237"), tx - 2, row.Y + 6, 18, 20);
                Ui.Text(g, item.Title, Theme.Ui(9.3f, true), Theme.Text, new RectangleF(tx + (item.Important ? 16 : 0), row.Y + 4, row.Right - tx - 18 - (item.Important ? 16 : 0), 22), StringAlignment.Near, StringAlignment.Center, true);
                string meta = v.When.ToString("HH:mm") + " · " + Catalog.CategoryName(item.Category);
                if (item.Repeat != RepeatKind.None) meta += " · " + Catalog.DescribeRepeat(item);
                Ui.Text(g, meta, Theme.Ui(8.1f), Theme.TextMuted, new RectangleF(tx, row.Y + 25, row.Right - tx - 14, 19), StringAlignment.Near, StringAlignment.Center, true);
                AddHit(row, id, "点击编辑日程", delegate { _host.OpenEdit(item); });
            }
            int hidden = upcoming.Count - shown;
            if (hidden > 0 && card.Height > 228)
            {
                Ui.Text(g, "还有 " + hidden + " 项安排，可在「日历」中查看", Theme.Ui(8f), Theme.TextMuted, new RectangleF(card.X + 24, card.Bottom - 34, card.Width - 48, 22), StringAlignment.Near, StringAlignment.Center, true);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _homeDragTimer.Stop();
                _homeDragTimer.Dispose();
                _tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
