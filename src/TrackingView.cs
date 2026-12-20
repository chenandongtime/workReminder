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
        private readonly Timer _dragTimer;
        private string _dragId;
        private Point _dragStart;
        private bool _dragging;
        private int _dragFromIndex = -1;
        private int _dragTargetIndex = -1;
        private int _dragActiveCount;
        private int _dragLastMouseY;
        private bool _physicalHold;
        private Point _dragLastPoint;
        private float _dragGrabOffsetX;
        private float _dragGrabOffsetY;
        private float _dragDrawX;
        private float _dragDrawY;
        private float _dragGoalX;
        private float _dragGoalY;
        private float[] _rowOffsets;
        private bool _dragSettling;
        private float _dragSettleElapsed;
        private float _dragSettleFromX;
        private float _dragSettleFromY;
        private float _dragSettleToX;
        private float _dragSettleToY;
        private DateTime _dragLastAnim;
        private int _lastDragEventTick;
        private Dictionary<string, Bitmap> _dragRowCache;
        private bool _fineTimerActive;
        private System.Threading.Timer _fineTicker;
        private int _finePostPending;
        private string _armedId;
        private Point _armedStart;
        private int _tab; // 0 all, 1 active, 2 completed
        private int _scroll;
        private int _maxScroll;
        private Rectangle _viewport;
        private const int RowH = 122;
        private const int RowGap = 12;
        private const float DragSettleSeconds = 0.19f;
        private const int RowCacheMargin = 18;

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
            _dragTimer = new Timer();
            _dragTimer.Interval = 15;
            _dragTimer.Tick += DragTimer_Tick;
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
            if (_dragging || _dragSettling) return;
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
            if (_dragId != null || _armedId != null) _lastDragEventTick = Environment.TickCount;
            if (_dragId != null)
            {
                if (_dragSettling) return;
                if (!_dragging)
                {
                    if (!TrackingReorder.CrossedDragThreshold(_dragStart.Y, e.Y)) return;
                    BeginActiveDrag(e.Location);
                    return;
                }
                _dragLastPoint = e.Location;
                _dragLastMouseY = e.Y;
                _dragGoalX = e.X - _dragGrabOffsetX;
                _dragGoalY = e.Y - _dragGrabOffsetY;
                UpdateDragTarget(e.Y);
                return;
            }
            if (_armedId != null)
            {
                if (TrackingReorder.CrossedDragThreshold(_armedStart.Y, e.Y))
                {
                    string idToDrag = _armedId;
                    Point startPoint = _armedStart;
                    _armedId = null;
                    StartDrag(idToDrag, startPoint);
                    if (_dragId != null) BeginActiveDrag(e.Location);
                    return;
                }
                else
                {
                    return;
                }
            }
            HitRegion h = HitAt(e.Location);
            string id = h != null ? h.Id : null;
            if (id != _hoverId)
            {
                _hoverId = id;
                if (h == null) Cursor = Cursors.Default;
                else if (id.StartsWith("drag:")) Cursor = Cursors.SizeNS;
                else if (id.StartsWith("row:") && IsActiveTracking(id.Substring(4))) Cursor = Cursors.SizeAll;
                else Cursor = Cursors.Hand;
                _tip.SetToolTip(this, h != null ? (h.Tip ?? "") : "");
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragId != null) return;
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
            if (e.Button != MouseButtons.Left || _dragId != null) return;
            HitRegion h = HitAt(e.Location);
            _armedId = null;
            _lastDragEventTick = Environment.TickCount;
            if (h != null && h.Id.StartsWith("drag:"))
            {
                StartDrag(h.Id.Substring(5), e.Location);
                return;
            }
            if (h != null && h.Id.StartsWith("row:"))
            {
                string rid = h.Id.Substring(4);
                if (IsActiveTracking(rid))
                {
                    _armedId = rid;
                    _armedStart = e.Location;
                    _physicalHold = false;
                    Cursor = Cursors.SizeAll;
                    Invalidate();
                    try { Capture = true; } catch { }
                    _dragTimer.Start();
                }
            }
            _pressedRegion = h;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_dragId != null)
            {
                _physicalHold = false;
                _armedId = null;
                _pressedRegion = null;
                try { Capture = false; } catch { }
                _hoverId = null;
                if (!_dragging)
                {
                    // A plain click on the six-dot grip does not open the editor.
                    _dragId = null;
                    _dragTimer.Stop();
                    EndFineTimer();
                    ClearDragRowCache();
                    _rowOffsets = null;
                    _dragFromIndex = -1;
                    _dragTargetIndex = -1;
                    Cursor = Cursors.Default;
                    Invalidate();
                    return;
                }
                // Keep the lifted card alive and let it glide into the target gap before data
                // is committed; the final frame then matches the settled row exactly.
                BeginDragSettle(_dragTargetIndex);
                return;
            }
            _armedId = null;
            _physicalHold = false;
            _dragTimer.Stop();
            HitRegion pressed = _pressedRegion;
            _pressedRegion = null;
            try { Capture = false; } catch { }
            Cursor = Cursors.Default;
            Invalidate();
            if (e.Button != MouseButtons.Left || pressed == null) return;
            HitRegion released = HitAt(e.Location);
            if (released != null && released.Id == pressed.Id && pressed.Click != null) pressed.Click();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_dragId != null || _armedId != null) return;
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

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            // Losing capture can happen for benign reasons (a tooltip, focus change or the
            // pointer briefly leaving the child). Keep the pending drag alive: the polling
            // timer below reads the physical button and cursor and can finish the gesture.
        }

        private void StartDrag(string id, Point start)
        {
            List<ScheduleItem> active = GetActiveOrdered(_host.Data);
            _dragFromIndex = active.FindIndex(delegate(ScheduleItem x) { return x.Id == id; });
            _dragActiveCount = active.Count;
            _dragId = _dragFromIndex >= 0 ? id : null;
            _dragStart = start;
            _dragging = false;
            _dragSettling = false;
            _dragLastMouseY = start.Y;
            _dragLastPoint = start;
            _dragTargetIndex = -1;
            _pressedRegion = null;
            if (_dragId == null) return;
            float rowTop = _viewport.Top + _dragFromIndex * (RowH + RowGap) - _scroll;
            _dragGrabOffsetX = start.X - _viewport.X;
            _dragGrabOffsetY = start.Y - rowTop;
            _dragDrawX = _viewport.X;
            _dragDrawY = rowTop;
            _rowOffsets = new float[_dragActiveCount];
            _dragSettleElapsed = 0f;
            _dragLastAnim = DateTime.MinValue;
            try { Capture = true; } catch { }
            BeginFineTimer();
            _dragTimer.Start();
            _tip.SetToolTip(this, "");
        }

        private void BeginActiveDrag(Point pointer)
        {
            _dragging = true;
            _dragSettling = false;
            _dragLastPoint = pointer;
            _dragLastMouseY = pointer.Y;
            _dragDrawX = pointer.X - _dragGrabOffsetX;
            _dragDrawY = pointer.Y - _dragGrabOffsetY;
            _dragGoalX = _dragDrawX;
            _dragGoalY = _dragDrawY;
            _dragLastAnim = DateTime.MinValue;
            _hoverId = null;
            Cursor = Cursors.SizeNS;
            _tip.SetToolTip(this, "");
            UpdateDragTarget(pointer.Y);
            BuildDragRowCache();
            _dragTimer.Start();
            Invalidate();
        }

        private void BeginFineTimer()
        {
            if (_fineTimerActive) return;
            _fineTimerActive = true;
            Native.BeginFineTimer();
            // WinForms Timer is still quantised to the ~15.6 ms WM_TIMER tick even when the
            // multimedia resolution is raised. A lightweight Threading.Timer posts one
            // coalesced UI callback every 8 ms during the gesture for a much steadier cadence.
            _dragTimer.Stop();
            _fineTicker = new System.Threading.Timer(FineTickerSignal, null, 0, 8);
        }

        private void EndFineTimer()
        {
            if (!_fineTimerActive) return;
            _fineTimerActive = false;
            System.Threading.Timer ticker = _fineTicker;
            _fineTicker = null;
            if (ticker != null) { try { ticker.Dispose(); } catch { } }
            Native.EndFineTimer();
        }

        private void FineTickerSignal(object state)
        {
            if (!_fineTimerActive) return;
            if (System.Threading.Interlocked.Exchange(ref _finePostPending, 1) != 0) return;
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new MethodInvoker(FineTickerPump));
                else System.Threading.Interlocked.Exchange(ref _finePostPending, 0);
            }
            catch { System.Threading.Interlocked.Exchange(ref _finePostPending, 0); }
        }

        private void FineTickerPump()
        {
            System.Threading.Interlocked.Exchange(ref _finePostPending, 0);
            if (!_fineTimerActive || IsDisposed) return;
            DragTimer_Tick(this, EventArgs.Empty);
        }

        /// <summary>
        /// Cache every non-dragged row once when picking up a card. During the 60+fps animation
        /// they are then alpha-blitted at sliding positions instead of re-rendering fonts,
        /// gradients and five shadow layers several times per frame. The lifted card itself is
        /// still drawn live so its scale, tilt and shadow can change continuously.
        /// </summary>
        private void BuildDragRowCache()
        {
            ClearDragRowCache();
            try
            {
                int activeCount, doneCount;
                List<ScheduleItem> rows = BuildRows(_host.Data, out activeCount, out doneCount);
                DateTime now = DateTime.Now;
                DateTime today = now.Date;
                int w = _viewport.Width + RowCacheMargin * 2;
                int h = RowH + RowCacheMargin * 2;
                if (w <= 0 || h <= 0) return;
                _dragRowCache = new Dictionary<string, Bitmap>();
                for (int i = 0; i < rows.Count; i++)
                {
                    ScheduleItem item = rows[i];
                    if (item.Id == _dragId) continue;
                    Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    try
                    {
                        using (Graphics cg = Graphics.FromImage(bmp))
                        {
                            cg.Clear(Color.Transparent);
                            Ui.Prepare(cg);
                            cg.TranslateTransform(RowCacheMargin - _viewport.X, RowCacheMargin - _viewport.Y);
                            DrawRow(cg, _viewport, item, _viewport.X, _viewport.Y, _viewport.Width, now, today, 0f);
                        }
                        _dragRowCache[item.Id] = bmp;
                    }
                    catch { try { bmp.Dispose(); } catch { } }
                }
            }
            catch { ClearDragRowCache(); }
        }

        private void ClearDragRowCache()
        {
            if (_dragRowCache == null) return;
            foreach (Bitmap bmp in _dragRowCache.Values) { try { bmp.Dispose(); } catch { } }
            _dragRowCache = null;
        }

        private bool IsActiveTracking(string id)
        {
            for (int i = 0; i < _host.Data.Items.Count; i++)
            {
                ScheduleItem item = _host.Data.Items[i];
                if (item.Ongoing && item.TrackingProgress < 100 && item.Id == id) return true;
            }
            return false;
        }

        private static int CompareActive(ScheduleItem a, ScheduleItem b)
        {
            // Manual drag order is the primary priority. Legacy items all default to zero and
            // fall back to the previous importance/recency ordering until first reorder.
            int c = a.TrackingOrder.CompareTo(b.TrackingOrder);
            if (c != 0) return c;
            c = b.Important.CompareTo(a.Important);
            if (c != 0) return c;
            c = b.TrackingUpdatedAtTicks.CompareTo(a.TrackingUpdatedAtTicks);
            if (c != 0) return c;
            return string.Compare(a.Title, b.Title, StringComparison.CurrentCulture);
        }

        private List<ScheduleItem> GetActiveOrdered(AppData data)
        {
            List<ScheduleItem> active = new List<ScheduleItem>();
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem it = data.Items[i];
                if (it.Ongoing && it.TrackingProgress < 100) active.Add(it);
            }
            active.Sort(CompareActive);
            return active;
        }

        private void UpdateDragTarget(int y)
        {
            _dragTargetIndex = TrackingReorder.TargetIndex(y, _viewport.Top, _scroll, RowH, RowGap, _dragActiveCount);
        }

        private void DragTimer_Tick(object sender, EventArgs e)
        {
            PollPhysicalPointer();
            DateTime now = DateTime.UtcNow;
            float dt = 0.015f;
            if (_dragLastAnim != DateTime.MinValue)
            {
                double sec = (now - _dragLastAnim).TotalSeconds;
                if (sec > 0.001 && sec < 0.08) dt = (float)sec;
            }
            _dragLastAnim = now;
            UpdateDragAnimations(dt);
            if (_dragSettling)
            {
                AdvanceDragSettle(dt);
                return;
            }
            if (!_dragging || _dragId == null || _dragActiveCount <= 0)
            {
                return;
            }
            Invalidate();
            int delta = 0;
            int scrollStep = Math.Max(1, (int)Math.Round(650.0 * dt));
            if (_dragLastMouseY < _viewport.Top + 54 && _scroll > 0)
            {
                delta = -Math.Min(scrollStep, _scroll);
            }
            else if (_dragLastMouseY > _viewport.Bottom - 54 && _scroll < _maxScroll)
            {
                delta = Math.Min(scrollStep, _maxScroll - _scroll);
            }
            if (delta == 0) return;
            _scroll += delta;
            UpdateDragTarget(_dragLastMouseY);
            Invalidate();
        }

        /// <summary>
        /// Fallback for physical mouse input: Windows can drop mouse-move messages or revoke
        /// capture during a gesture. Poll the actual left-button state and pointer position
        /// while a drag is armed or active so it still starts and commits. Synthetic
        /// window-message input does not change Control.MouseButtons and is left untouched.
        /// </summary>
        private void PollPhysicalPointer()
        {
            if (_dragSettling || (_armedId == null && _dragId == null)) return;
            bool held = (Control.MouseButtons & MouseButtons.Left) != 0;
            if (held)
            {
                // While real mouse-move messages are still arriving they are authoritative.
                // Polling only takes over after ~90 ms of silence (lost capture/messages).
                if (unchecked(Environment.TickCount - _lastDragEventTick) < 90) return;
                _physicalHold = true;
                Point p = PointToClient(Cursor.Position);
                if (_armedId != null && _dragId == null)
                {
                    if (!TrackingReorder.CrossedDragThreshold(_armedStart.Y, p.Y)) return;
                    string id = _armedId;
                    Point start = _armedStart;
                    _armedId = null;
                    StartDrag(id, start);
                }
                if (_dragId == null) return;
                if (!_dragging)
                {
                    if (TrackingReorder.CrossedDragThreshold(_dragStart.Y, p.Y)) BeginActiveDrag(p);
                }
                else
                {
                    _dragLastPoint = p;
                    _dragLastMouseY = p.Y;
                    _dragGoalX = p.X - _dragGrabOffsetX;
                    _dragGoalY = p.Y - _dragGrabOffsetY;
                    UpdateDragTarget(p.Y);
                    Invalidate();
                }
                return;
            }
            if (!_physicalHold) return;
            _physicalHold = false;
            if (_dragId != null)
            {
                _armedId = null;
                _pressedRegion = null;
                try { Capture = false; } catch { }
                _hoverId = null;
                if (!_dragging)
                {
                    _dragId = null;
                    _dragTimer.Stop();
                    EndFineTimer();
                    ClearDragRowCache();
                    _rowOffsets = null;
                    _dragFromIndex = -1;
                    _dragTargetIndex = -1;
                    Cursor = Cursors.Default;
                    Invalidate();
                    return;
                }
                BeginDragSettle(_dragTargetIndex);
                return;
            }
            _armedId = null;
            _pressedRegion = null;
            _dragTimer.Stop();
            try { Capture = false; } catch { }
            Cursor = Cursors.Default;
            Invalidate();
        }

        private float DesiredRowOffset(int index)
        {
            if (_dragFromIndex < 0 || _dragTargetIndex < 0) return 0f;
            float stride = RowH + RowGap;
            if (_dragTargetIndex > _dragFromIndex && index > _dragFromIndex && index <= _dragTargetIndex) return -stride;
            if (_dragTargetIndex < _dragFromIndex && index >= _dragTargetIndex && index < _dragFromIndex) return stride;
            return 0f;
        }

        /// <summary>Rows glide out of the way, leaving an animated gap at the insertion slot.</summary>
        private void UpdateDragAnimations(float dt)
        {
            if (_rowOffsets == null) return;
            if (_dragging && _dragId != null)
            {
                // A short spring-like follow gives the card a little weight while keeping it
                // tightly under the pointer. Enlargement, tilt and shadow are applied at draw.
                float follow = 1f - (float)Math.Exp(-dt / 0.018f);
                _dragDrawX += (_dragGoalX - _dragDrawX) * follow;
                _dragDrawY += (_dragGoalY - _dragDrawY) * follow;
            }
            bool active = _dragging || _dragSettling;
            float alpha = 1f - (float)Math.Exp(-dt / 0.050f);
            for (int i = 0; i < _rowOffsets.Length; i++)
            {
                float desired = active ? DesiredRowOffset(i) : 0f;
                float diff = desired - _rowOffsets[i];
                if (Math.Abs(diff) < 0.08f) _rowOffsets[i] = desired;
                else _rowOffsets[i] += diff * alpha;
            }
        }

        private void BeginDragSettle(int target)
        {
            if (_dragId == null) return;
            if (target < 0) target = _dragFromIndex;
            if (target >= _dragActiveCount) target = _dragActiveCount - 1;
            _dragTargetIndex = target;
            _dragging = false;
            _dragSettling = true;
            _physicalHold = false;
            _dragSettleElapsed = 0f;
            _dragSettleFromX = _dragDrawX;
            _dragSettleFromY = _dragDrawY;
            _dragSettleToX = _viewport.X;
            _dragSettleToY = _viewport.Top + target * (RowH + RowGap) - _scroll;
            _dragLastAnim = DateTime.MinValue;
            Cursor = Cursors.Default;
            _hoverId = null;
            _armedId = null;
            _pressedRegion = null;
            try { Capture = false; } catch { }
            _dragTimer.Start();
            Invalidate();
        }

        private void AdvanceDragSettle(float dt)
        {
            _dragSettleElapsed += dt;
            float p = Math.Min(1f, _dragSettleElapsed / DragSettleSeconds);
            float inv = 1f - p;
            float eased = 1f - inv * inv * inv;
            _dragDrawX = _dragSettleFromX + (_dragSettleToX - _dragSettleFromX) * eased;
            _dragDrawY = _dragSettleFromY + (_dragSettleToY - _dragSettleFromY) * eased;
            Invalidate();
            if (p >= 1f) CompleteDragSettle();
        }

        private void CompleteDragSettle()
        {
            string id = _dragId;
            int target = _dragTargetIndex;
            int from = _dragFromIndex;
            _dragSettling = false;
            _dragId = null;
            _dragging = false;
            _dragTimer.Stop();
            EndFineTimer();
            ClearDragRowCache();
            _physicalHold = false;
            _rowOffsets = null;
            _dragFromIndex = -1;
            _dragTargetIndex = -1;
            _dragActiveCount = 0;
            _armedId = null;
            _pressedRegion = null;
            _hoverId = null;
            Cursor = Cursors.Default;
            if (target != from) CommitDrag(id, target);
            Invalidate();
        }

        private void CommitDrag(string id, int target)
        {
            List<ScheduleItem> active = GetActiveOrdered(_host.Data);
            int from = active.FindIndex(delegate(ScheduleItem x) { return x.Id == id; });
            if (from < 0) return;
            if (target < 0) target = 0;
            if (target >= active.Count) target = active.Count - 1;
            if (target == from) return;
            List<string> ids = new List<string>();
            for (int i = 0; i < active.Count; i++) ids.Add(active[i].Id);
            _host.ReorderTrackingTasks(TrackingReorder.MoveId(ids, from, target));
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
            active.Sort(CompareActive);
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
            string hint = _dragging ? "松开放置到绿色高亮位置" : "按住卡片拖动排序  ·  单击编辑  ·  点击象限标签标记优先级";
            Ui.Text(g, hint, Theme.Ui(8.3f, true), _dragging ? Theme.Green : Theme.GreenDark,
                new RectangleF(pad, tabY, contentW - 4, 34), StringAlignment.Far, StringAlignment.Center, false);

            Rectangle view = new Rectangle(pad, 138, contentW, Height - 138 - 24);
            _viewport = view;
            if (rows.Count == 0)
            {
                _maxScroll = 0;
                DrawEmpty(g, view, total, activeCount, doneCount);
                return;
            }
            // Ordered list: one full-width task per row. Active rows can be dragged by their
            // left handle; completed rows stay below them without drag handles.
            int totalH = rows.Count * RowH + (rows.Count - 1) * RowGap;
            _maxScroll = Math.Max(0, totalH - view.Height);
            ClampScroll();
            GraphicsState state = g.Save();
            g.SetClip(view);
            bool animating = _dragging || _dragSettling;
            int stride = RowH + RowGap;
            if (animating && _dragFromIndex >= 0 && _dragTargetIndex >= 0 && _dragTargetIndex != _dragFromIndex)
            {
                // Soft target slot behind the sliding rows; it grows into the gap where the
                // lifted card will land.
                float gy = view.Y + _dragTargetIndex * stride - _scroll;
                if (gy + RowH >= view.Top && gy <= view.Bottom)
                {
                    Ui.FillRounded(g, new RectangleF(view.X + 2, gy + 3, view.Width - 4, RowH - 6), 17f, Theme.Hex("#EDF5F0"));
                    Ui.DrawRounded(g, new RectangleF(view.X + 3, gy + 4, view.Width - 6, RowH - 8), 16f, Theme.GreenBorder, 1.2f);
                    Ui.Text(g, "放到这里", Theme.Ui(9f, true), Theme.Green, new RectangleF(view.X + 3, gy + 4, view.Width - 6, RowH - 8), StringAlignment.Center, StringAlignment.Center, false);
                }
            }
            for (int i = 0; i < rows.Count; i++)
            {
                int y = view.Y + i * (RowH + RowGap) - _scroll;
                if (animating && _rowOffsets != null && i < _rowOffsets.Length && i < activeCount) y += (int)Math.Round(_rowOffsets[i]);
                bool isDragged = animating && _dragId != null && i < activeCount && rows[i].Id == _dragId;
                if (isDragged) continue;
                if (y + RowH < view.Top - 2 || y > view.Bottom + 2) continue;
                Bitmap cachedRow;
                if (animating && _dragRowCache != null && _dragRowCache.TryGetValue(rows[i].Id, out cachedRow))
                {
                    g.DrawImageUnscaled(cachedRow, view.X - RowCacheMargin, y - RowCacheMargin);
                    continue;
                }
                DrawRow(g, view, rows[i], view.X, y, view.Width, now, today, 0f);
            }
            g.Restore(state);
            // The lifted card is drawn outside the viewport clip so its 102.8% scale and
            // enlarged shadow can spill a few pixels over the card margin instead of being cut.
            if (animating && _dragId != null && _dragFromIndex >= 0)
            {
                ScheduleItem dragged = null;
                for (int i = 0; i < rows.Count && i < activeCount; i++)
                    if (rows[i].Id == _dragId) { dragged = rows[i]; break; }
                if (dragged != null)
                {
                    float lift = 1f;
                    if (_dragSettling)
                    {
                        float p = Math.Min(1f, _dragSettleElapsed / DragSettleSeconds);
                        float inv = 1f - p;
                        lift = inv * inv * inv;
                    }
                    float tilt = Math.Max(-1.8f, Math.Min(1.8f, (_dragDrawX - view.X) * 0.015f));
                    if (_dragSettling) tilt *= lift;
                    GraphicsState overlay = g.Save();
                    g.TranslateTransform(_dragDrawX + view.Width / 2f, _dragDrawY + RowH / 2f);
                    if (Math.Abs(tilt) > 0.02f) g.RotateTransform(tilt);
                    float scale = 1f + 0.028f * lift;
                    g.ScaleTransform(scale, scale);
                    g.TranslateTransform(-view.Width / 2f, -RowH / 2f);
                    DrawRow(g, view, dragged, 0, 0, view.Width, now, today, lift);
                    g.Restore(overlay);
                }
            }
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

        private void DrawRow(Graphics g, Rectangle view, ScheduleItem item, int x, int y, int rowW, DateTime now, DateTime today, float lift)
        {
            bool done = item.TrackingProgress >= 100;
            int progress = Math.Max(0, Math.Min(100, item.TrackingProgress));
            Theme.CatColor cc = Theme.Cat(item.Category);
            Rectangle row = new Rectangle(x, y, rowW, RowH);
            string rid = item.Id;
            bool hover = _hoverId == "row:" + rid;
            bool lifted = lift > 0.01f;
            Color bg = done ? Theme.Hex("#FAFCFA") : Theme.Card;
            if (hover || lifted) bg = done ? Theme.Hex("#F5F9F6") : Theme.Hex("#FFFEFB");
            int shadowAlpha = (int)Math.Round((hover ? 16 : 9) + lift * 19f);
            Ui.Shadow(g, new RectangleF(row.X, row.Y, row.Width, row.Height), 17f + lift * 2.5f, shadowAlpha, 4.5f + lift * 7.5f, 2f + lift * 2f);
            Ui.FillRounded(g, row, 17f, bg);
            Color borderColor = lifted ? Theme.Mix(Theme.GreenBorder, Theme.Green, lift * 0.55f) : (hover ? Theme.Hex("#DED8CA") : Theme.CardBorder);
            Ui.DrawRounded(g, new RectangleF(row.X + 0.5f, row.Y + 0.5f, row.Width - 1f, row.Height - 1f), 17f, borderColor, 1f + lift * 0.35f);
            AddHit(Rectangle.Intersect(row, view), "row:" + rid,
                done ? "点击编辑跟踪任务" : "按住卡片空白处拖动调整顺序，点击编辑跟踪任务", delegate { _host.OpenEdit(item); });

            if (!done)
            {
                Rectangle grip = new Rectangle(row.X + 8, row.Y + 15, 31, 48);
                bool hovDrag = _hoverId == "drag:" + rid || _hoverId == "row:" + rid || _dragId == rid;
                if (hovDrag) Ui.FillRounded(g, grip, 10f, _dragging && _dragId == rid ? Theme.GreenSoft : Theme.Hex("#EFF5F1"));
                Color dotColor = hovDrag ? Theme.Green : Theme.Hex("#A7B3AD");
                for (int gy = 0; gy < 3; gy++)
                {
                    Ui.Circle(g, grip.X + 11f, grip.Y + 15f + gy * 8.5f, 1.75f, dotColor);
                    Ui.Circle(g, grip.X + 19f, grip.Y + 15f + gy * 8.5f, 1.75f, dotColor);
                }
                AddHit(Rectangle.Intersect(grip, view), "drag:" + rid, "按住手柄上下拖动，调整任务优先级", null);
            }
            else
            {
                Ui.Circle(g, row.X + 24f, row.Y + 40f, 9f, Theme.GreenSoft);
                Ui.Icon(g, Theme.IcoCheck, 6.2f, Theme.Green, row.X + 15f, row.Y + 31f, 18f, 18f);
            }
            Color accent = done ? Theme.Green : cc.Main;
            Ui.FillRounded(g, new RectangleF(row.X + 42f, row.Y + 20f, 4f, 42f), 2f, accent);

            TrackingQuadrant quadrant = TrackingPriority.Of(item);
            string qText = TrackingPriority.Badge(quadrant);
            Font qFont = Theme.Ui(8.2f, true);
            float qW = Math.Max(88f, Ui.Measure(g, qText, qFont) + 28f);
            Rectangle updateRect = new Rectangle(row.Right - 204, row.Y + 16, 108, 34);
            RectangleF qPill = new RectangleF(updateRect.X - 12 - qW, row.Y + 20, qW, 24);
            Ui.FillRounded(g, qPill, 12f, TrackingPriority.Soft(quadrant));
            Ui.Circle(g, qPill.X + 14f, qPill.Y + 12f, 3.3f, TrackingPriority.Accent(quadrant));
            Ui.Text(g, qText, qFont, TrackingPriority.Dark(quadrant), new RectangleF(qPill.X + 23f, qPill.Y, qPill.Width - 27f, qPill.Height), StringAlignment.Near, StringAlignment.Center, false);
            AddHit(Rectangle.Round(qPill), "quad:" + rid, "当前：" + qText + "。点击重新标记四象限", delegate { _host.OpenQuadrantPicker(item); });

            int titleX = row.X + 56;
            if (item.Important)
            {
                Ui.Icon(g, Theme.IcoStar, 9.2f, done ? Theme.Hex("#8DB9A5") : Theme.Hex("#E4A237"), titleX - 1, row.Y + 15, 22, 24);
                titleX += 23;
            }
            int titleW = Math.Max(60, (int)Math.Floor(qPill.X) - 14 - titleX);
            Ui.Text(g, item.Title, Theme.Ui(11.2f, true), done ? Theme.TextSoft : Theme.Text, new RectangleF(titleX, row.Y + 14, titleW, 28), StringAlignment.Near, StringAlignment.Center, true);

            // Progress bar
            float barX = row.X + 56f;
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
            Ui.Icon(g, hasUpdates ? Theme.IcoClock : Theme.IcoRepeat, 8.2f, done ? Theme.Green : cc.Dark, row.X + 55, row.Y + 85, 19, 21);
            Ui.Text(g, meta, Theme.Ui(8.5f), done ? Theme.TextMuted : (hasUpdates ? Theme.TextSoft : Theme.TextMuted), new RectangleF(row.X + 77, row.Y + 84, row.Width - 77 - 24, 24), StringAlignment.Near, StringAlignment.Center, true);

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
            if (disposing)
            {
                _dragTimer.Stop();
                EndFineTimer();
                ClearDragRowCache();
                _dragTimer.Dispose();
                _tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
