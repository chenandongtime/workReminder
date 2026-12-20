using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Dedicated progress board for ongoing tasks that have no fixed date or time.</summary>
    public class TrackingView : Control
    {
        private readonly MainForm _host;
        private readonly ToolTip _tip;
        private readonly List<HitRegion> _hits = new List<HitRegion>();
        private string _hoverId;
        private HitRegion _pressedRegion;
        private int _tab; // 0 all, 1 active, 2 completed
        private int _scroll;
        private int _maxScroll;
        private Rectangle _viewport;
        private const int RowH = 122;
        private const int RowGap = 12;

        private class HitRegion
        {
            public Rectangle Rect;
            public string Id;
            public string Tip;
            public Action Click;
        }

        public TrackingView(MainForm host)
        {
            _host = host;
            BackColor = Theme.Bg;
            Dock = DockStyle.Fill;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.StandardClick | ControlStyles.Selectable, true);
            _tip = new ToolTip();
            _tip.InitialDelay = 450;
            _tip.AutoPopDelay = 4500;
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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) _pressedRegion = HitAt(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            HitRegion pressed = _pressedRegion;
            _pressedRegion = null;
            if (e.Button != MouseButtons.Left || pressed == null) return;
            HitRegion released = HitAt(e.Location);
            if (released != null && released.Id == pressed.Id && pressed.Click != null) pressed.Click();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_viewport.Contains(e.Location) || _maxScroll <= 0) return;
            int delta = -(e.Delta / 120) * 104;
            if (delta == 0) delta = e.Delta > 0 ? -26 : 26;
            int next = Math.Max(0, Math.Min(_maxScroll, _scroll + delta));
            if (next != _scroll)
            {
                _scroll = next;
                Invalidate();
            }
        }

        private List<ScheduleItem> BuildRows(AppData data, out int activeCount, out int doneCount)
        {
            List<ScheduleItem> active = new List<ScheduleItem>();
            List<ScheduleItem> done = new List<ScheduleItem>();
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                if (!item.Ongoing) continue;
                if (item.TrackingProgress >= 100) done.Add(item);
                else active.Add(item);
            }
            activeCount = active.Count;
            doneCount = done.Count;
            active.Sort(delegate(ScheduleItem a, ScheduleItem b)
            {
                int c = b.Important.CompareTo(a.Important);
                if (c != 0) return c;
                c = b.TrackingUpdatedAtTicks.CompareTo(a.TrackingUpdatedAtTicks);
                if (c != 0) return c;
                return string.Compare(a.Title, b.Title, StringComparison.CurrentCulture);
            });
            done.Sort(delegate(ScheduleItem a, ScheduleItem b)
            {
                int c = b.TrackingUpdatedAtTicks.CompareTo(a.TrackingUpdatedAtTicks);
                if (c != 0) return c;
                return string.Compare(a.Title, b.Title, StringComparison.CurrentCulture);
            });
            List<ScheduleItem> result = new List<ScheduleItem>();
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
            AppData data = _host.Data;
            DateTime now = DateTime.Now;
            DateTime today = now.Date;
            int pad = 36;
            int contentW = Width - pad * 2;
            if (contentW < 500) return;

            Ui.Text(g, "持续跟踪", Theme.Ui(23f, true), Theme.Text, new RectangleF(pad, 12, 420, 40), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "把没有固定期限的长期任务放在这里，持续记录每一次推进", Theme.Ui(9.3f), Theme.TextSoft, new RectangleF(pad + 1, 51, 680, 26), StringAlignment.Near, StringAlignment.Center, true);
            Rectangle btn = new Rectangle(pad + contentW - 132, 20, 132, 44);
            bool hoverNew = _hoverId == "new";
            Ui.FillGradient(g, btn, 14f, hoverNew ? Theme.Hex("#237E6B") : Theme.Green, hoverNew ? Theme.Hex("#1A6554") : Theme.GreenDark, 90f);
            Ui.Icon(g, Theme.IcoAdd, 9.5f, Color.White, btn.X + 20, btn.Y + 11, 22, 22);
            Ui.Text(g, "新建跟踪", Theme.Ui(9.5f, true), Color.White, new RectangleF(btn.X + 45, btn.Y, 82, btn.Height), StringAlignment.Near, StringAlignment.Center, false);
            AddHit(btn, "new", "新建一项持续跟踪任务", delegate { _host.OpenNewOngoing(); });

            int activeCount, doneCount;
            List<ScheduleItem> rows = BuildRows(data, out activeCount, out doneCount);
            int total = activeCount + doneCount;
            string[] names = new string[] { "全部", "进行中", "已完成" };
            int[] counts = new int[] { total, activeCount, doneCount };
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

            Rectangle view = new Rectangle(pad, 138, contentW, Height - 138 - 24);
            _viewport = view;
            if (rows.Count == 0)
            {
                _maxScroll = 0;
                DrawEmpty(g, view, total, activeCount, doneCount);
                return;
            }
            // Two-column board: twice the cards fit at once, while every card keeps its
            // progress bar, latest note and all three actions. Rows fill left to right.
            int cols = 2;
            int colGap = 14;
            int colW = (view.Width - colGap * (cols - 1)) / cols;
            int gridRows = (rows.Count + cols - 1) / cols;
            int totalH = gridRows * RowH + (gridRows - 1) * RowGap;
            _maxScroll = Math.Max(0, totalH - view.Height);
            ClampScroll();
            GraphicsState state = g.Save();
            g.SetClip(view);
            for (int i = 0; i < rows.Count; i++)
            {
                int gridRow = i / cols;
                int col = i % cols;
                int y = view.Y + gridRow * (RowH + RowGap) - _scroll;
                if (y + RowH < view.Top - 2) continue;
                if (y > view.Bottom + 2) break;
                DrawRow(g, view, rows[i], view.X + col * (colW + colGap), y, colW, now, today);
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

        private void DrawEmpty(Graphics g, Rectangle view, int total, int activeCount, int doneCount)
        {
            float cx = view.X + view.Width / 2f;
            float cy = view.Y + view.Height / 2f - 30;
            string title, desc;
            if (total == 0)
            {
                title = "还没有持续跟踪的任务";
                desc = "点击右上角「新建跟踪」，把需要长期推进的事放进来慢慢跟进";
            }
            else if (_tab == 1)
            {
                title = "当前没有进行中的跟踪任务";
                desc = "可以在「已完成」中查看已完成的任务，或把进度调回 100% 以下重新开启";
            }
            else
            {
                title = "还没有已完成的跟踪任务";
                desc = "当一项任务的进度达到 100% 时，它会出现在这里";
            }
            Ui.Circle(g, cx, cy, 46f, Theme.GreenSoft);
            Ui.Icon(g, Theme.IcoSync, 23f, Theme.Green, cx - 32, cy - 33, 64, 64);
            Ui.Circle(g, cx + 34, cy - 30, 7f, Theme.CoralSoft);
            Ui.Circle(g, cx + 34, cy - 30, 3.1f, Theme.Coral);
            Ui.Text(g, title, Theme.Ui(12.5f, true), Theme.Text, new RectangleF(cx - 250, cy + 62, 500, 28), StringAlignment.Center, StringAlignment.Center, false);
            Ui.Text(g, desc, Theme.Ui(8.9f), Theme.TextMuted, new RectangleF(cx - 280, cy + 91, 560, 24), StringAlignment.Center, StringAlignment.Center, true);
        }

        private void DrawRow(Graphics g, Rectangle view, ScheduleItem item, int x, int y, int rowW, DateTime now, DateTime today)
        {
            bool done = item.TrackingProgress >= 100;
            int progress = Math.Max(0, Math.Min(100, item.TrackingProgress));
            Theme.CatColor cc = Theme.Cat(item.Category);
            Rectangle row = new Rectangle(x, y, rowW, RowH);
            string rid = item.Id;
            bool hover = _hoverId == "row:" + rid;
            Color bg = done ? Theme.Hex("#FAFCFA") : Theme.Card;
            if (hover) bg = done ? Theme.Hex("#F5F9F6") : Theme.Hex("#FFFEFB");
            Ui.Shadow(g, new RectangleF(row.X, row.Y, row.Width, row.Height), 17f, hover ? 16 : 9, 4.5f, 2f);
            Ui.FillRounded(g, row, 17f, bg);
            Ui.DrawRounded(g, new RectangleF(row.X + 0.5f, row.Y + 0.5f, row.Width - 1f, row.Height - 1f), 17f, hover ? Theme.Hex("#DED8CA") : Theme.CardBorder, 1f);
            AddHit(Rectangle.Intersect(row, view), "row:" + rid, "点击编辑跟踪任务", delegate { _host.OpenEdit(item); });

            Color accent = done ? Theme.Green : cc.Main;
            Ui.FillRounded(g, new RectangleF(row.X + 14f, row.Y + 20f, 4f, 42f), 2f, accent);

            int titleX = row.X + 30;
            if (item.Important)
            {
                Ui.Icon(g, Theme.IcoStar, 9.2f, done ? Theme.Hex("#8DB9A5") : Theme.Hex("#E4A237"), row.X + 29, row.Y + 15, 22, 24);
                titleX += 23;
            }
            Rectangle updateRect = new Rectangle(row.Right - 204, row.Y + 16, 108, 34);
            int titleW = Math.Max(60, updateRect.X - 14 - titleX);
            Ui.Text(g, item.Title, Theme.Ui(11.2f, true), done ? Theme.TextSoft : Theme.Text, new RectangleF(titleX, row.Y + 14, titleW, 28), StringAlignment.Near, StringAlignment.Center, true);

            // Progress bar
            float barX = row.X + 30f;
            float barY = row.Y + 61f;
            float barH = 10f;
            float barW = row.Right - 100f - barX;
            Ui.FillRounded(g, new RectangleF(barX, barY, barW, barH), barH / 2f, done ? Theme.Hex("#E2F0E9") : Theme.Hex("#E9F0EC"));
            if (progress > 0)
            {
                float fillW = Math.Max(barH, barW * progress / 100f);
                if (fillW > barW) fillW = barW;
                Color fillA = done ? Theme.Hex("#48A98D") : Theme.Mix(accent, Color.White, 0.15f);
                Color fillB = done ? Theme.Green : accent;
                Ui.FillGradient(g, new RectangleF(barX, barY, fillW, barH), barH / 2f, fillA, fillB, 0f);
            }
            // subtle quarter markers on the unfilled track
            for (int q = 1; q <= 3; q++)
            {
                float mx = barX + barW * q / 4f;
                if (mx < barX + barW - 4f)
                {
                    using (SolidBrush mb = new SolidBrush(Color.FromArgb(done ? 120 : 95, Color.White))) g.FillRectangle(mb, mx - 0.6f, barY + 1.2f, 1.2f, barH - 2.4f);
                }
            }
            Ui.Text(g, progress + "%", Theme.Num(16f, true), done ? Theme.Green : (progress <= 0 ? Theme.TextMuted : cc.Dark), new RectangleF(row.Right - 93, row.Y + 48, 69, 34), StringAlignment.Far, StringAlignment.Center, false);

            // Latest journal entry
            string meta;
            bool hasUpdates = item.TrackingUpdates != null && item.TrackingUpdates.Count > 0;
            if (hasUpdates)
            {
                TrackingUpdate last = item.TrackingUpdates[item.TrackingUpdates.Count - 1];
                DateTime at = new DateTime(Math.Max(1, Math.Min(DateTime.MaxValue.Ticks, last.UpdatedAtTicks)), DateTimeKind.Unspecified);
                string noteText = (last.Note ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (noteText.Length == 0) noteText = "进度更新为 " + last.Progress + "%";
                meta = Catalog.FriendlyDate(at, today) + " " + at.ToString("HH:mm") + "  ·  " + noteText;
            }
            else
            {
                meta = "还没有进展记录，点击「更新进展」记录第一步";
            }
            Ui.Icon(g, hasUpdates ? Theme.IcoClock : Theme.IcoRepeat, 8.2f, done ? Theme.Green : cc.Dark, row.X + 29, row.Y + 85, 19, 21);
            Ui.Text(g, meta, Theme.Ui(8.5f), done ? Theme.TextMuted : (hasUpdates ? Theme.TextSoft : Theme.TextMuted), new RectangleF(row.X + 51, row.Y + 84, row.Width - 51 - 24, 24), StringAlignment.Near, StringAlignment.Center, true);

            // Update progress pill button
            bool hovUpd = _hoverId == "update:" + rid;
            Color upBg = hovUpd ? Theme.Green : Theme.GreenSoft;
            Color upFg = hovUpd ? Color.White : Theme.GreenDark;
            Ui.FillRounded(g, updateRect, 10f, upBg);
            string upText = "更新进展";
            Font upFont = Theme.Ui(8.7f, true);
            float tw = Ui.Measure(g, upText, upFont);
            float totalW = 19f + 6f + tw;
            float sx = updateRect.X + (updateRect.Width - totalW) / 2f;
            Ui.Icon(g, Theme.IcoSync, 8.1f, upFg, sx - 1f, updateRect.Y + (updateRect.Height - 19f) / 2f, 19f, 19f);
            Ui.Text(g, upText, upFont, upFg, new RectangleF(sx + 24f, updateRect.Y, tw + 8f, updateRect.Height), StringAlignment.Near, StringAlignment.Center, false);
            AddHit(Rectangle.Intersect(updateRect, view), "update:" + rid, "更新完成进度并记录新的进展", delegate { _host.OpenProgressUpdate(item); });

            DrawAction(g, view, row.Right - 86, row.Y + 16, "edit:" + rid, Theme.IcoEdit, "编辑任务信息", false, delegate { _host.OpenEdit(item); });
            DrawAction(g, view, row.Right - 50, row.Y + 16, "del:" + rid, Theme.IcoDelete, "删除这项跟踪任务", true, delegate { _host.RequestDelete(item); });
        }

        private void DrawAction(Graphics g, Rectangle view, int x, int y, string id, int icon, string tip, bool danger, Action click)
        {
            Rectangle r = new Rectangle(x, y, 34, 34);
            bool hover = _hoverId == id;
            if (hover) Ui.FillRounded(g, r, 10f, danger ? Theme.DangerSoft : Theme.Hex("#EFEDE5"));
            Ui.Icon(g, icon, 9.4f, hover ? (danger ? Theme.Danger : Theme.Text) : Theme.Hex("#9BA7A1"), r.X, r.Y + 1, r.Width, r.Height);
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
