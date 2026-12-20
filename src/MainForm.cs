using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Windows.Forms;

namespace WorkReminder
{
    public enum ViewKind
    {
        Today,
        Calendar,
        All,
        Tracking,
        Settings
    }

    /// <summary>Application shell: custom title bar/sidebar, view switching, tray, reminders and data operations.</summary>
    public class MainForm : Form
    {
        public const int SidebarWidth = 232;
        public const int TitleHeight = 44;

        private readonly Panel _rightHost;
        private readonly TodayView _todayView;
        private readonly CalendarView _calendarView;
        private readonly AllEventsView _allView;
        private readonly TrackingView _trackingView;
        private readonly SettingsView _settingsView;
        private readonly Timer _timer;
        private AppData _data;
        private ReminderScheduler _scheduler;
        private ViewKind _view = ViewKind.Today;
        private string _categoryFilter;
        private readonly string _startupWarning;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ToolStripMenuItem _trayTodayItem;
        private readonly Queue<AlertInstance> _alertQueue = new Queue<AlertInstance>();
        private ReminderPopup _activePopup;
        private AlertInstance _activeAlert;
        private bool _ignorePopupResult;
        private bool _exiting;
        private bool _trayTipShown;
        private DateTime _lastDay;
        private string _hoverId;
        private FloatingOrbForm _orb;
        private OrbMorphOverlay _orbMorph;
        private bool _orbMode;
        private bool _restoringFromOrb;
        private Rectangle _mainBoundsBeforeOrb;
        private FormWindowState _mainStateBeforeOrb;
        private Bitmap _orbSnapshot;
        private Action _afterOrbRestore;
        private bool _liveWindowPrepared;

        public AppData Data { get { return _data; } }
        public string CategoryFilter { get { return _categoryFilter; } }
        public bool IsOrbMode { get { return _orbMode; } }

        public MainForm()
        {
            _data = DataStore.Load(out _startupWarning);
            _scheduler = new ReminderScheduler(_data);
            _lastDay = DateTime.Today;

            Text = "工作提醒";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            // A roomier default lets the Today dashboard show more ongoing work at a glance.
            // On smaller displays fall back smoothly toward the original usable minimum.
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int startW = Math.Min(1400, Math.Max(1180, workArea.Width - 80));
            int startH = Math.Min(920, Math.Max(760, workArea.Height - 80));
            ClientSize = new Size(startW, startH);
            MinimumSize = new Size(1180, 760);
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Ui(9.5f);
            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) Icon = appIcon;
            }
            catch { }
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            _rightHost = new Panel();
            _rightHost.BackColor = Theme.Bg;
            _rightHost.TabStop = false;
            Controls.Add(_rightHost);

            _todayView = new TodayView(this);
            _calendarView = new CalendarView(this);
            _allView = new AllEventsView(this);
            _trackingView = new TrackingView(this);
            _settingsView = new SettingsView(this);
            _rightHost.Controls.Add(_todayView);
            _rightHost.Controls.Add(_calendarView);
            _rightHost.Controls.Add(_allView);
            _rightHost.Controls.Add(_settingsView);
            _todayView.Visible = true;
            _calendarView.Visible = false;
            _allView.Visible = false;
            _trackingView.Visible = false;
            _settingsView.Visible = false;
            _rightHost.Controls.Add(_trackingView);
            _settingsView.Rebind();

            _trayMenu = new ContextMenuStrip();
            _trayMenu.Font = Theme.Ui(9.2f);
            _trayMenu.BackColor = Theme.Card;
            _trayTodayItem = new ToolStripMenuItem("今天暂无待办");
            _trayTodayItem.Enabled = false;
            _trayMenu.Items.Add(_trayTodayItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add("打开工作提醒", null, delegate { RestoreFromTray(); });
            _trayMenu.Items.Add("新建日程", null, delegate
            {
                if (_orbMode) RestoreFromOrb(delegate { OpenNew(null); });
                else { RestoreFromTray(); OpenNew(null); }
            });
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add("退出", null, delegate { ExitApplication(); });
            _trayMenu.Opening += delegate { UpdateTraySummary(); };

            _tray = new NotifyIcon();
            _tray.Icon = Icon ?? SystemIcons.Application;
            _tray.Text = "工作提醒";
            _tray.Visible = true;
            _tray.ContextMenuStrip = _trayMenu;
            _tray.DoubleClick += delegate { RestoreFromTray(); };

            _timer = new Timer();
            _timer.Interval = 400;
            _timer.Tick += OnTimerTick;

            UpdateLayout();
            UpdateTraySummary();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x00010000 | 0x00020000 | 0x00080000; // maximizebox, minimizebox, system menu (native caption double-click)
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
            try { MaximizedBounds = Screen.FromControl(this).WorkingArea; } catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _timer.Start();
            if (!string.IsNullOrEmpty(_startupWarning))
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    MessageBox.Show(this, _startupWarning, "工作提醒 · 数据恢复", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }));
            }
        }

        private void UpdateLayout()
        {
            if (_rightHost == null) return;
            int w = Math.Max(10, ClientSize.Width - SidebarWidth);
            int h = Math.Max(10, ClientSize.Height - TitleHeight);
            _rightHost.Bounds = new Rectangle(SidebarWidth, TitleHeight, w, h);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateLayout();
            Invalidate();
        }

        // ------------------------- Window chrome -------------------------

        private Rectangle CloseRect { get { return new Rectangle(ClientSize.Width - 8 - 40, 6, 40, 32); } }
        private Rectangle MaxRect { get { return new Rectangle(CloseRect.X - 42, 6, 40, 32); } }
        private Rectangle MinRect { get { return new Rectangle(MaxRect.X - 42, 6, 40, 32); } }
        private Rectangle OrbRect { get { return new Rectangle(MinRect.X - 7 - 90, 6, 90, 32); } }
        private Rectangle NewButtonRect { get { return new Rectangle(20, 94, 192, 46); } }
        private Rectangle NavToday { get { return new Rectangle(16, 164, 200, 46); } }
        private Rectangle NavCalendar { get { return new Rectangle(16, 212, 200, 46); } }
        private Rectangle NavAll { get { return new Rectangle(16, 260, 200, 46); } }
        private Rectangle NavTracking { get { return new Rectangle(16, 308, 200, 46); } }
        private Rectangle NavSettings { get { return new Rectangle(16, ClientSize.Height - 134, 200, 46); } }
        private Rectangle CategoryRect(int index) { return new Rectangle(20, 404 + index * 38, 200, 36); }

        private string ParentHitId(Point p)
        {
            if (CloseRect.Contains(p)) return "winclose";
            if (MaxRect.Contains(p)) return "winmax";
            if (MinRect.Contains(p)) return "winmin";
            if (OrbRect.Contains(p)) return "winorb";
            if (p.X >= SidebarWidth) return null;
            if (NewButtonRect.Contains(p)) return "newbtn";
            if (NavToday.Contains(p)) return "navtoday";
            if (NavCalendar.Contains(p)) return "navcalendar";
            if (NavAll.Contains(p)) return "navall";
            if (NavTracking.Contains(p)) return "navtracking";
            if (NavSettings.Contains(p)) return "navsettings";
            for (int i = 0; i < Catalog.Categories.Length; i++)
            {
                if (CategoryRect(i).Contains(p)) return "cat:" + Catalog.Categories[i].Key;
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string id = ParentHitId(e.Location);
            if (id != _hoverId)
            {
                _hoverId = id;
                Cursor = id != null ? Cursors.Hand : Cursors.Default;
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
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (CloseRect.Contains(e.Location)) { Close(); return; }
            if (MaxRect.Contains(e.Location)) { ToggleMaximize(); return; }
            if (MinRect.Contains(e.Location)) { WindowState = FormWindowState.Minimized; return; }
            if (OrbRect.Contains(e.Location)) { CollapseToOrb(); return; }
            if (NewButtonRect.Contains(e.Location)) { OpenNew(null); return; }
            if (NavToday.Contains(e.Location)) { ShowView(ViewKind.Today); return; }
            if (NavCalendar.Contains(e.Location)) { ShowView(ViewKind.Calendar); return; }
            if (NavAll.Contains(e.Location)) { ShowView(ViewKind.All); return; }
            if (NavTracking.Contains(e.Location)) { ShowView(ViewKind.Tracking); return; }
            if (NavSettings.Contains(e.Location)) { ShowView(ViewKind.Settings); return; }
            for (int i = 0; i < Catalog.Categories.Length; i++)
            {
                if (CategoryRect(i).Contains(e.Location))
                {
                    SetCategoryFilter(Catalog.Categories[i].Key);
                    return;
                }
            }
            if (e.X >= SidebarWidth && e.Y < TitleHeight)
            {
                Native.BeginDrag(Handle);
            }
        }

        private void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
            else
            {
                try { MaximizedBounds = Screen.FromControl(this).WorkingArea; } catch { }
                WindowState = FormWindowState.Maximized;
            }
            UpdateLayout();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            if (Program.ShowMainMessage != 0 && (uint)m.Msg == Program.ShowMainMessage)
            {
                BeginInvoke(new MethodInvoker(RestoreFromTray));
                return;
            }
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1)
                {
                    long lp = m.LParam.ToInt64();
                    int sx = (short)(lp & 0xFFFF);
                    int sy = (short)((lp >> 16) & 0xFFFF);
                    Point p = PointToClient(new Point(sx, sy));
                    const int edge = 6;
                    bool left = p.X < edge, right = p.X >= ClientSize.Width - edge;
                    bool top = p.Y < edge, bottom = p.Y >= ClientSize.Height - edge;
                    int hit = 0;
                    if (left && top) hit = 13;
                    else if (right && top) hit = 14;
                    else if (left && bottom) hit = 16;
                    else if (right && bottom) hit = 17;
                    else if (left) hit = 10;
                    else if (right) hit = 11;
                    else if (top) hit = 12;
                    else if (bottom) hit = 15;
                    if (hit != 0) m.Result = (IntPtr)hit;
                }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            g.Clear(Theme.Bg);
            DrawSidebar(g);
            DrawWindowButtons(g);
        }

        private void DrawWindowButtons(Graphics g)
        {
            Color normal = Theme.TextSoft;
            Color ink = Theme.Text;
            DrawOrbChip(g);
            // close
            if (_hoverId == "winclose")
            {
                Ui.FillRounded(g, CloseRect, 10f, Theme.Hex("#E9705B"));
                Ui.Icon(g, Theme.IcoClose, 9f, Color.White, CloseRect.X, CloseRect.Y + 1, CloseRect.Width, CloseRect.Height);
            }
            else Ui.Icon(g, Theme.IcoClose, 9f, normal, CloseRect.X, CloseRect.Y + 1, CloseRect.Width, CloseRect.Height);
            // maximize / restore
            if (_hoverId == "winmax") Ui.FillRounded(g, MaxRect, 10f, Theme.Hex("#EAE6DC"));
            using (Pen p = new Pen(_hoverId == "winmax" ? ink : normal, 1.35f))
            {
                float cx = MaxRect.X + MaxRect.Width / 2f;
                float cy = MaxRect.Y + MaxRect.Height / 2f;
                if (WindowState == FormWindowState.Maximized)
                {
                    g.DrawRectangle(p, cx - 5f, cy - 5f, 8.5f, 8f);
                    using (SolidBrush b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, cx - 2.5f, cy - 2f, 8f, 8f);
                    g.DrawRectangle(p, cx - 2.5f, cy - 2f, 8.5f, 8f);
                }
                else g.DrawRectangle(p, cx - 5f, cy - 4.5f, 10f, 9f);
            }
            // minimize
            if (_hoverId == "winmin") Ui.FillRounded(g, MinRect, 10f, Theme.Hex("#EAE6DC"));
            using (Pen p = new Pen(_hoverId == "winmin" ? ink : normal, 1.4f))
            {
                float cx = MinRect.X + MinRect.Width / 2f;
                float cy = MinRect.Y + MinRect.Height / 2f;
                g.DrawLine(p, cx - 5f, cy + 0.5f, cx + 5f, cy + 0.5f);
            }
        }

        private void DrawOrbChip(Graphics g)
        {
            Rectangle r = OrbRect;
            bool hover = _hoverId == "winorb";
            if (hover)
            {
                Ui.FillGradient(g, r, 16f, Theme.Hex("#F99672"), Theme.Hex("#E9654D"), 0f);
            }
            else
            {
                Ui.FillRounded(g, r, 16f, Theme.Hex("#FBECE3"));
                Ui.DrawRounded(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), 16f, Theme.Hex("#F5D9CB"), 1f);
            }
            // miniature glossy orb preview
            float ox = r.X + 18f;
            float oy = r.Y + r.Height / 2f;
            float rr = hover ? 6.3f : 6.8f;
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(ox - rr, oy - rr, rr * 2f, rr * 2f);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterPoint = new PointF(ox - rr * 0.32f, oy - rr * 0.38f);
                    pg.CenterColor = hover ? Color.FromArgb(255, 255, 248, 233) : Color.FromArgb(255, 255, 224, 178);
                    pg.SurroundColors = new Color[] { hover ? Theme.Hex("#FFE4CF") : Theme.Hex("#EB654E") };
                    g.FillPath(pg, gp);
                }
            }
            Ui.Circle(g, ox - rr * 0.28f, oy - rr * 0.38f, rr * 0.23f, Color.FromArgb(hover ? 190 : 155, 255, 255, 255));
            Ui.Text(g, "悬浮球", Theme.Ui(8.6f, true), hover ? Color.White : Theme.Hex("#AE543B"),
                new RectangleF(r.X + 31, r.Y - 0.5f, 52, r.Height), StringAlignment.Near, StringAlignment.Center, false);
        }

        private int CategoryCount(string key)
        {
            int n = 0;
            for (int i = 0; i < _data.Items.Count; i++) if (!_data.Items[i].Ongoing && _data.Items[i].Category == key) n++;
            return n;
        }

        private int ActiveTrackingCount()
        {
            int n = 0;
            for (int i = 0; i < _data.Items.Count; i++) if (_data.Items[i].Ongoing && _data.Items[i].TrackingProgress < 100) n++;
            return n;
        }

        private void DrawSidebar(Graphics g)
        {
            int H = ClientSize.Height;
            Rectangle sb = new Rectangle(0, 0, SidebarWidth, H);
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, -1, SidebarWidth, H + 2), Theme.SidebarTop, Theme.SidebarBottom, 90f))
            {
                g.FillRectangle(bg, sb);
            }
            // subtle glow and decorative rings
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(15, 159, 224, 203)))
            {
                g.FillEllipse(glow, -96, -124, 262, 262);
            }
            using (Pen p = new Pen(Color.FromArgb(13, 255, 255, 255), 22f))
            {
                g.DrawEllipse(p, -108, H - 118, 200, 200);
            }

            Ui.DrawAppBadge(g, new RectangleF(24, 24, 42, 42));
            Ui.Text(g, "工作提醒", Theme.Ui(14.2f, true), Color.White, new RectangleF(79, 21, 140, 27), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, "把重要的事，放在心上", Theme.Ui(7.3f), Theme.SidebarMuted, new RectangleF(80, 47, 138, 19), StringAlignment.Near, StringAlignment.Center, false);

            // Primary new button
            Rectangle nb = NewButtonRect;
            bool nh = _hoverId == "newbtn";
            Ui.Shadow(g, new RectangleF(nb.X, nb.Y, nb.Width, nb.Height), 14f, nh ? 58 : 38, 10f, 5f);
            Ui.FillGradient(g, nb, 14f, nh ? Theme.Hex("#FFAE7C") : Theme.Hex("#FFA36E"), nh ? Theme.Hex("#F0765B") : Theme.Hex("#EB6D52"), 0f);
            Font nf = Theme.Ui(9.7f, true);
            string nt = "新建日程";
            float tw = Ui.Measure(g, nt, nf);
            float total = 20f + 7f + tw;
            float startX = nb.X + (nb.Width - total) / 2f;
            Ui.Icon(g, Theme.IcoAdd, 9.4f, Color.White, startX - 1f, nb.Y + (nb.Height - 20f) / 2f, 20f, 20f);
            Ui.Text(g, nt, nf, Color.White, new RectangleF(startX + 25f, nb.Y, tw + 8f, nb.Height), StringAlignment.Near, StringAlignment.Center, false);

            DrawNav(g, NavToday, Theme.IcoHome, "今日", _view == ViewKind.Today, _hoverId == "navtoday");
            DrawNav(g, NavCalendar, Theme.IcoCalendar, "日历", _view == ViewKind.Calendar, _hoverId == "navcalendar");
            DrawNav(g, NavAll, Theme.IcoList, "全部日程", _view == ViewKind.All && _categoryFilter == null, _hoverId == "navall");
            int trackingActive = ActiveTrackingCount();
            DrawNav(g, NavTracking, Theme.IcoSync, "持续跟踪", _view == ViewKind.Tracking, _hoverId == "navtracking", trackingActive > 0 ? trackingActive : -1);

            using (Pen p = new Pen(Color.FromArgb(22, 255, 255, 255), 1f)) g.DrawLine(p, 34, 372, 198, 372);
            Ui.Text(g, "日程分类", Theme.Ui(7.9f, true), Theme.SidebarFaint, new RectangleF(34, 382, 160, 20), StringAlignment.Near, StringAlignment.Center, false);
            for (int i = 0; i < Catalog.Categories.Length; i++)
            {
                CategoryInfo ci = Catalog.Categories[i];
                Theme.CatColor cc = Theme.Cat(ci.Key);
                Rectangle r = CategoryRect(i);
                bool active = _view == ViewKind.All && _categoryFilter == ci.Key;
                bool hov = _hoverId == "cat:" + ci.Key;
                if (active) Ui.FillRounded(g, r, 10f, Theme.SidebarActive);
                else if (hov) Ui.FillRounded(g, r, 10f, Theme.SidebarHover);
                Ui.Circle(g, r.X + 19f, r.Y + r.Height / 2f, 4.2f, active ? Theme.Mix(cc.Main, Color.White, 0.18f) : cc.Main);
                Ui.Text(g, ci.Name, Theme.Ui(9.1f, active), active ? Color.White : (hov ? Theme.SidebarText : Theme.Hex("#C2D8D0")), new RectangleF(r.X + 35, r.Y, 110, r.Height), StringAlignment.Near, StringAlignment.Center, false);
                Ui.Text(g, CategoryCount(ci.Key).ToString(), Theme.Num(8.3f, active), active ? Theme.Mint : Theme.SidebarFaint, new RectangleF(r.Right - 46, r.Y, 30, r.Height), StringAlignment.Far, StringAlignment.Center, false);
            }

            DrawNav(g, NavSettings, Theme.IcoSettings, "设置", _view == ViewKind.Settings, _hoverId == "navsettings");

            // privacy note
            string note = "数据仅保存在本机";
            Font pf = Theme.Ui(7.9f);
            float pw = Ui.Measure(g, note, pf);
            float nx = (SidebarWidth - pw - 13f) / 2f;
            float ny = H - 43f;
            Ui.Circle(g, nx + 3f, ny + 8f, 2.8f, Theme.Hex("#6FAE9B"));
            Ui.Text(g, note, pf, Theme.SidebarFaint, new RectangleF(nx + 11f, ny - 4f, pw + 8f, 24f), StringAlignment.Near, StringAlignment.Center, false);
        }

        private void DrawNav(Graphics g, Rectangle r, int icon, string label, bool active, bool hover, int badge = -1)
        {
            if (active) Ui.FillRounded(g, r, 13f, Theme.SidebarActive);
            else if (hover) Ui.FillRounded(g, r, 13f, Theme.SidebarHover);
            if (active)
            {
                // small warm indicator on the active row
                Ui.FillRounded(g, new Rectangle(r.X, r.Y + 15, 3, 16), 1.5f, Theme.Coral);
            }
            Ui.Icon(g, icon, 11.4f, active ? Theme.Mint : (hover ? Theme.SidebarText : Theme.Hex("#8FB5A9")), r.X + 18, r.Y + 12, 23, 23);
            Ui.Text(g, label, Theme.Ui(9.8f, active), active ? Color.White : (hover ? Theme.SidebarText : Theme.Hex("#BFD6CE")), new RectangleF(r.X + 52, r.Y, 132, r.Height), StringAlignment.Near, StringAlignment.Center, false);
            if (badge >= 0)
            {
                string bt = badge > 99 ? "99+" : badge.ToString();
                Ui.Text(g, bt, Theme.Num(8.3f, true), active ? Theme.Mint : Theme.SidebarMuted, new RectangleF(r.Right - 48, r.Y, 32, r.Height), StringAlignment.Far, StringAlignment.Center, false);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_exiting && Visible)
            {
                if (keyData == (Keys.Control | Keys.Shift | Keys.M))
                {
                    CollapseToOrb();
                    return true;
                }
                if (keyData == (Keys.Control | Keys.N))
                {
                    OpenNew(null);
                    return true;
                }
                if (keyData == (Keys.Control | Keys.D1))
                {
                    ShowView(ViewKind.Today);
                    return true;
                }
                if (keyData == (Keys.Control | Keys.D2))
                {
                    ShowView(ViewKind.Calendar);
                    return true;
                }
                if (keyData == (Keys.Control | Keys.D3))
                {
                    ShowView(ViewKind.All);
                    return true;
                }
                if (keyData == (Keys.Control | Keys.D4))
                {
                    ShowView(ViewKind.Settings);
                    return true;
                }
                if (keyData == (Keys.Control | Keys.D5))
                {
                    ShowView(ViewKind.Tracking);
                    return true;
                }
                if (keyData == (Keys.Control | Keys.F))
                {
                    ShowView(ViewKind.All);
                    _allView.FocusSearch();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ------------------------- Navigation -------------------------

        public void ShowView(ViewKind kind)
        {
            _view = kind;
            if (kind != ViewKind.All) _categoryFilter = null;
            ApplyView();
            if (kind == ViewKind.All) _allView.OnActivated();
            if (kind == ViewKind.Today) _todayView.Invalidate();
            if (kind == ViewKind.Calendar) _calendarView.OnActivated();
            if (kind == ViewKind.Tracking) _trackingView.OnActivated();
            Invalidate();
        }

        public void SetCategoryFilter(string key)
        {
            _categoryFilter = key;
            _view = ViewKind.All;
            ApplyView();
            _allView.OnFilterChanged();
            Invalidate();
        }

        public void ClearCategoryFilter()
        {
            _categoryFilter = null;
            _allView.OnFilterChanged();
            Invalidate();
        }

        private void ApplyView()
        {
            _todayView.Visible = _view == ViewKind.Today;
            _calendarView.Visible = _view == ViewKind.Calendar;
            _allView.Visible = _view == ViewKind.All;
            _trackingView.Visible = _view == ViewKind.Tracking;
            _settingsView.Visible = _view == ViewKind.Settings;
            if (_view == ViewKind.Today) _todayView.BringToFront();
            else if (_view == ViewKind.Calendar) _calendarView.BringToFront();
            else if (_view == ViewKind.All) _allView.BringToFront();
            else if (_view == ViewKind.Tracking) _trackingView.BringToFront();
            else _settingsView.BringToFront();
        }

        // ------------------------- Data actions -------------------------

        private bool SaveData()
        {
            try
            {
                DataStore.Save(_data);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存数据时遇到问题：" + ex.Message + "\n\n请检查磁盘空间或数据文件夹的写入权限。", "工作提醒", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private void RefreshDataViews()
        {
            _todayView.RefreshData();
            _calendarView.RefreshData();
            _allView.RefreshData();
            _trackingView.RefreshData();
            UpdateTraySummary();
            if (_orb != null && !_orb.IsDisposed) _orb.SetPendingCount(ComputePendingCount());
            Invalidate();
        }

        private DateTime DefaultStartFor(DateTime? date)
        {
            DateTime now = DateTime.Now;
            DateTime day = date.HasValue ? date.Value.Date : now.Date;
            if (day > now.Date) return day.AddHours(9);
            if (day < now.Date) return day.AddHours(9);
            DateTime c = now.AddMinutes(20);
            int rem = c.Minute % 30;
            if (rem != 0) c = c.AddMinutes(30 - rem);
            c = new DateTime(c.Year, c.Month, c.Day, c.Hour, c.Minute, 0);
            if (c.Date > now.Date)
            {
                // close to midnight: fall back to ten minutes from now, rounded up to five minutes
                c = now.AddMinutes(10);
                int r5 = c.Minute % 5;
                if (r5 != 0) c = c.AddMinutes(5 - r5);
                c = new DateTime(c.Year, c.Month, c.Day, c.Hour, c.Minute, 0);
                if (c.Date > now.Date) c = now.Date.AddHours(23).AddMinutes(58);
                if (c <= now) c = now.AddMinutes(2);
                c = new DateTime(c.Year, c.Month, c.Day, c.Hour, c.Minute, 0);
            }
            return c;
        }

        public void OpenNew(DateTime? date)
        {
            OpenNewCore(date, false);
        }

        public void OpenNewOngoing()
        {
            OpenNewCore(null, true);
        }

        private void OpenNewCore(DateTime? date, bool startOngoing)
        {
            DateTime start = DefaultStartFor(date);
            using (EventDialog dlg = new EventDialog(null, _data.Settings, start, startOngoing))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ResultItem != null)
                {
                    if (dlg.ResultItem.Ongoing) dlg.ResultItem.TrackingOrder = NextTrackingOrderForNew();
                    _data.Items.Add(dlg.ResultItem);
                    ScheduleEngine.PruneRecords(_data, dlg.ResultItem);
                    SaveData();
                    RefreshDataViews();
                    if (dlg.ResultItem.Ongoing) ShowView(ViewKind.Tracking);
                }
            }
        }

        public void OpenEdit(ScheduleItem item)
        {
            if (item == null) return;
            int idx = _data.Items.FindIndex(delegate(ScheduleItem x) { return x.Id == item.Id; });
            if (idx < 0) return;
            ScheduleItem existing = _data.Items[idx];
            using (EventDialog dlg = new EventDialog(existing, _data.Settings, existing.Start))
            {
                DialogResult dr = dlg.ShowDialog(this);
                if (dr == DialogResult.OK && dlg.ResultItem != null)
                {
                    ScheduleItem updated = dlg.ResultItem;
                    if (updated.Ongoing && !existing.Ongoing) updated.TrackingOrder = NextTrackingOrderForNew();
                    _data.Items[idx] = updated;
                    ScheduleEngine.PruneRecords(_data, updated);
                    SaveData();
                    RefreshDataViews();
                    if (updated.Ongoing && !existing.Ongoing) ShowView(ViewKind.Tracking);
                    else if (!updated.Ongoing && existing.Ongoing) ShowView(ViewKind.All);
                }
                else if (dr == DialogResult.Yes && dlg.DeleteRequested)
                {
                    DeleteItem(existing);
                }
            }
        }

        public void RequestDelete(ScheduleItem item)
        {
            if (item == null) return;
            ScheduleItem existing = _data.Items.Find(delegate(ScheduleItem x) { return x.Id == item.Id; });
            if (existing == null) return;
            DeleteItem(existing);
        }

        private void DeleteItem(ScheduleItem existing)
        {
            string title;
            string extra;
            if (existing.Ongoing)
            {
                title = "删除这项跟踪任务？";
                extra = "\n这是一项持续跟踪任务，删除后它的进度和全部进展记录也会一并移除。";
            }
            else
            {
                title = "删除这项日程？";
                extra = existing.Repeat != RepeatKind.None ? "\n这是一项重复日程，删除后所有未来的重复提醒也会一并取消。" : "";
            }
            string msg = "确定要删除「" + existing.Title + "」吗？" + extra + "\n\n删除后无法恢复。";
            if (!ConfirmDialog.Ask(this, title, msg, "确认删除", true, Theme.IcoDelete)) return;
            if (_activeAlert != null && _activeAlert.Item.Id == existing.Id) CloseActivePopupSilently();
            string id = existing.Id;
            _data.Items.RemoveAll(delegate(ScheduleItem x) { return x.Id == id; });
            _data.Records.RemoveAll(delegate(OccurrenceRecord r) { return r.ItemId == id; });
            SaveData();
            RefreshDataViews();
        }

        public void ToggleCompleted(ScheduleItem item, DateTime occurrence, bool completed)
        {
            if (item == null) return;
            _scheduler.SetCompleted(item.Id, occurrence.Ticks, completed, DateTime.Now);
            if (completed && _activeAlert != null && _activeAlert.Item.Id == item.Id && _activeAlert.Occurrence.Ticks == occurrence.Ticks)
            {
                CloseActivePopupSilently();
            }
            SaveData();
            RefreshDataViews();
        }

        public void OpenProgressUpdate(ScheduleItem item)
        {
            if (item == null) return;
            ScheduleItem existing = _data.Items.Find(delegate(ScheduleItem x) { return x.Id == item.Id; });
            if (existing == null || !existing.Ongoing) return;
            using (ProgressUpdateDialog dlg = new ProgressUpdateDialog(existing))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ApplyTrackingUpdate(existing, dlg.ResultProgress, dlg.ResultNote);
                }
            }
        }

        public void ApplyTrackingUpdate(ScheduleItem item, int progress, string note)
        {
            if (item == null) return;
            ScheduleItem existing = _data.Items.Find(delegate(ScheduleItem x) { return x.Id == item.Id; });
            if (existing == null || !existing.Ongoing) return;
            DateTime now = DateTime.Now;
            int value = Math.Max(0, Math.Min(100, progress));
            bool wasCompleted = existing.TrackingProgress >= 100;
            existing.TrackingProgress = value;
            if (wasCompleted && value < 100) existing.TrackingOrder = NextTrackingOrderForNew();
            existing.TrackingUpdatedAtTicks = now.Ticks;
            existing.UpdatedAtTicks = now.Ticks;
            if (existing.TrackingUpdates == null) existing.TrackingUpdates = new List<TrackingUpdate>();
            TrackingUpdate update = new TrackingUpdate();
            update.Progress = value;
            update.Note = (note ?? "").Trim();
            if (update.Note.Length > 1000) update.Note = update.Note.Substring(0, 1000);
            update.UpdatedAtTicks = now.Ticks;
            existing.TrackingUpdates.Add(update);
            if (existing.TrackingUpdates.Count > 500) existing.TrackingUpdates.RemoveRange(0, existing.TrackingUpdates.Count - 500);
            SaveData();
            RefreshDataViews();
        }

        private int NextTrackingOrderForNew()
        {
            int min = int.MaxValue;
            for (int i = 0; i < _data.Items.Count; i++)
            {
                ScheduleItem it = _data.Items[i];
                if (!it.Ongoing || it.TrackingProgress >= 100) continue;
                if (it.TrackingOrder < min) min = it.TrackingOrder;
            }
            if (min == int.MaxValue) return 0;
            if (min == int.MinValue) return int.MinValue;
            return min - 1;
        }

        /// <summary>Persist the manual priority order produced by dragging a tracking row.</summary>
        public void ReorderTrackingTasks(List<string> orderedIds)
        {
            if (orderedIds == null || orderedIds.Count == 0) return;
            Dictionary<string, int> desired = new Dictionary<string, int>();
            for (int i = 0; i < orderedIds.Count; i++)
            {
                string id = orderedIds[i];
                if (!string.IsNullOrEmpty(id) && !desired.ContainsKey(id)) desired[id] = desired.Count;
            }
            if (desired.Count == 0) return;
            bool changed = false;
            int extra = 0;
            for (int i = 0; i < _data.Items.Count; i++)
            {
                ScheduleItem it = _data.Items[i];
                if (!it.Ongoing || it.TrackingProgress >= 100) continue;
                int wanted;
                if (desired.TryGetValue(it.Id, out wanted)) { }
                else wanted = desired.Count + extra++;
                if (it.TrackingOrder != wanted)
                {
                    it.TrackingOrder = wanted;
                    changed = true;
                }
            }
            if (!changed) return;
            SaveData();
            RefreshDataViews();
        }

        public void OpenQuadrantPicker(ScheduleItem item)
        {
            if (item == null) return;
            ScheduleItem existing = _data.Items.Find(delegate(ScheduleItem x) { return x.Id == item.Id; });
            if (existing == null || !existing.Ongoing) return;
            using (QuadrantDialog dlg = new QuadrantDialog(existing))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK) ApplyQuadrant(existing, dlg.ResultQuadrant);
            }
        }

        public void ApplyQuadrant(ScheduleItem item, TrackingQuadrant quadrant)
        {
            if (item == null) return;
            ScheduleItem existing = _data.Items.Find(delegate(ScheduleItem x) { return x.Id == item.Id; });
            if (existing == null || !existing.Ongoing) return;
            bool important = quadrant == TrackingQuadrant.Q1 || quadrant == TrackingQuadrant.Q2;
            bool urgent = quadrant == TrackingQuadrant.Q1 || quadrant == TrackingQuadrant.Q3;
            if (existing.Important == important && existing.Urgent == urgent) return;
            existing.Important = important;
            existing.Urgent = urgent;
            existing.UpdatedAtTicks = DateTime.Now.Ticks;
            SaveData();
            RefreshDataViews();
        }

        // ------------------------- Settings and data tools -------------------------

        public void SetDefaultReminder(int minutes)
        {
            if (Array.IndexOf(Catalog.ReminderValues, minutes) < 0) return;
            _data.Settings.DefaultReminderMinutes = minutes;
            SaveData();
        }

        public void SetSoundEnabled(bool enabled)
        {
            _data.Settings.SoundEnabled = enabled;
            SaveData();
        }

        public void SetMinimizeToTray(bool enabled)
        {
            _data.Settings.MinimizeToTrayOnClose = enabled;
            SaveData();
        }

        public void OpenDataFolder()
        {
            try
            {
                Directory.CreateDirectory(DataStore.DataDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + DataStore.DataDirectory + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开数据文件夹：" + ex.Message + "\n\n路径：" + DataStore.DataDirectory, "工作提醒", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void ExportBackup()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出工作提醒备份";
                dlg.Filter = "工作提醒备份 (*.json)|*.json|所有文件 (*.*)|*.*";
                dlg.FileName = "工作提醒备份_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".json";
                dlg.DefaultExt = "json";
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                dlg.RestoreDirectory = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    DataStore.Export(_data, dlg.FileName);
                    MessageBox.Show(this, "备份已成功导出到：\n" + dlg.FileName + "\n\n共 " + _data.Items.Count + " 项日程。", "导出成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出备份失败：" + ex.Message, "工作提醒", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        public void ImportBackup()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择工作提醒备份文件";
                dlg.Filter = "工作提醒备份 (*.json)|*.json|所有文件 (*.*)|*.*";
                dlg.CheckFileExists = true;
                dlg.Multiselect = false;
                dlg.RestoreDirectory = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                AppData imported;
                try
                {
                    imported = DataStore.Import(dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "无法导入该备份：" + ex.Message + "\n\n请确认选择的是由「工作提醒」导出的备份文件。", "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string msg = "导入后将用备份中的 " + imported.Items.Count + " 项日程（含分类、重复规则和提醒设置）替换当前的 " + _data.Items.Count + " 项日程。\n\n当前数据会由系统自动保留上一版备份，但建议先导出备份。确定继续导入吗？";
                if (!ConfirmDialog.Ask(this, "导入并替换当前数据？", msg, "确认导入", true, Theme.IcoUpload)) return;
                _alertQueue.Clear();
                CloseActivePopupSilently();
                _data = imported;
                _scheduler = new ReminderScheduler(_data);
                SaveData();
                _todayView.RefreshData();
                _calendarView.RefreshData();
                _allView.ResetFilters();
                _settingsView.Rebind();
                UpdateTraySummary();
                Invalidate();
                MessageBox.Show(this, "已成功导入 " + _data.Items.Count + " 项日程。", "导入成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // ------------------------- Reminder engine -------------------------

        private void OnTimerTick(object sender, EventArgs e)
        {
            if (_exiting) return;
            try
            {
                DateTime now = DateTime.Now;
                if (now.Date != _lastDay)
                {
                    _lastDay = now.Date;
                    RefreshDataViews();
                }
                List<AlertInstance> due = _scheduler.Poll(now);
                if (due.Count > 0)
                {
                    SaveData();
                    for (int i = 0; i < due.Count; i++) _alertQueue.Enqueue(due[i]);
                }
                ShowNextPopupIfNeeded();
                if (!_orbMode && _view == ViewKind.Today && _todayView.Visible) _todayView.Invalidate();
                if (!_orbMode && _view == ViewKind.All && _allView.Visible)
                {
                    // keep overdue labels fresh without excessive repainting
                    if (now.Second == 0 && now.Millisecond < 450) _allView.RefreshData();
                }
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(DataStore.DataDirectory, "error.log"), DateTime.Now.ToString("s") + " " + ex + Environment.NewLine); } catch { }
            }
        }

        private void ShowNextPopupIfNeeded()
        {
            if (_exiting || _activePopup != null) return;
            while (_alertQueue.Count > 0)
            {
                AlertInstance a = _alertQueue.Dequeue();
                ScheduleItem current = _data.Items.Find(delegate(ScheduleItem x) { return x.Id == a.Item.Id; });
                if (current == null) continue;
                DateTime occ;
                if (!ScheduleEngine.TryGetOccurrenceOn(current, a.Occurrence.Date, out occ) || occ.Ticks != a.Occurrence.Ticks) continue;
                if (ScheduleEngine.IsCompleted(_data, current, occ) || ScheduleEngine.IsMuted(_data, current, occ)) continue;
                a.Item = current;
                if (_data.Settings.SoundEnabled)
                {
                    try { SystemSounds.Asterisk.Play(); } catch { }
                }
                ReminderPopup pop = new ReminderPopup(a);
                _activePopup = pop;
                _activeAlert = a;
                pop.FormClosed += OnPopupClosed;
                pop.Show();
                // Only one reminder card is shown at a time; remaining due alerts stay queued in order.
                return;
            }
        }

        private void OnPopupClosed(object sender, FormClosedEventArgs e)
        {
            ReminderPopup pop = (ReminderPopup)sender;
            AlertInstance alert = _activeAlert;
            _activePopup = null;
            _activeAlert = null;
            if (_exiting || alert == null)
            {
                try { pop.Dispose(); } catch { }
                return;
            }
            if (_ignorePopupResult)
            {
                _ignorePopupResult = false;
                try { pop.Dispose(); } catch { }
                BeginInvoke(new MethodInvoker(ShowNextPopupIfNeeded));
                return;
            }
            PopupResult result = pop.Result;
            DateTime now = DateTime.Now;
            bool changed = false;
            if (result.Action == PopupAction.Completed)
            {
                _scheduler.SetCompleted(alert.Item.Id, alert.Occurrence.Ticks, true, now);
                changed = true;
            }
            else if (result.Action == PopupAction.Snoozed)
            {
                int mins = result.SnoozeMinutes <= 0 ? 10 : result.SnoozeMinutes;
                _scheduler.Snooze(alert.Item.Id, alert.Occurrence.Ticks, mins, now);
                changed = true;
            }
            else if (result.Action == PopupAction.Dismissed)
            {
                _scheduler.Dismiss(alert.Item.Id, alert.Occurrence.Ticks);
                changed = true;
            }
            try { pop.Dispose(); } catch { }
            if (changed)
            {
                SaveData();
                RefreshDataViews();
            }
            if (!_exiting && !IsDisposed) BeginInvoke(new MethodInvoker(ShowNextPopupIfNeeded));
        }

        private void CloseActivePopupSilently()
        {
            if (_activePopup == null) return;
            _ignorePopupResult = true;
            _activePopup.Close();
        }

        // ------------------------- Floating orb mode -------------------------

        /// <summary>Fold the whole window into the glossy always-on-top floating orb with a shrink animation.</summary>
        public void CollapseToOrb()
        {
            if (_orbMode || _restoringFromOrb || _exiting || !Visible || WindowState == FormWindowState.Minimized) return;
            Rectangle source = Bounds;
            FormWindowState stateBefore = WindowState;
            Bitmap snapshot = CaptureUiSnapshot();
            if (_orbSnapshot != null) { try { _orbSnapshot.Dispose(); } catch { } _orbSnapshot = null; }
            _orbSnapshot = snapshot;
            _mainBoundsBeforeOrb = source;
            _mainStateBeforeOrb = stateBefore;
            _orbMode = true;
            _restoringFromOrb = false;
            _liveWindowPrepared = false;
            Point orbLocation = ResolveOrbLocation(source);

            if (snapshot != null)
            {
                try
                {
                    OrbMorphOverlay morph = new OrbMorphOverlay(snapshot, source,
                        new Point(orbLocation.X + FloatingOrbForm.CanvasSize / 2, orbLocation.Y + FloatingOrbForm.CanvasSize / 2),
                        FloatingOrbForm.RestDiameter, false, OnCollapseAnimationFinished);
                    _orbMorph = morph;
                    // OnShown presents the fully opaque first layered frame synchronously. The real
                    // window is still visible underneath until Show() returns, so hiding it next
                    // can never expose an empty desktop frame.
                    morph.Show();
                }
                catch
                {
                    if (_orbMorph != null) { try { _orbMorph.Close(); _orbMorph.Dispose(); } catch { } _orbMorph = null; }
                }
            }

            Hide();
            _orb = new FloatingOrbForm(this);
            _orb.Location = orbLocation;
            _orb.SetPendingCount(ComputePendingCount());
            _orb.Show();
            if (_orbMorph != null) _orb.BringToFront();
            UpdateTraySummary();
        }

        private void OnCollapseAnimationFinished()
        {
            OrbMorphOverlay morph = _orbMorph;
            _orbMorph = null;
            if (morph != null)
            {
                try { morph.Hide(); morph.Close(); morph.Dispose(); } catch { }
            }
        }

        /// <summary>Bloom the orb into the main window again. Optional callback runs after the UI is restored.</summary>
        public void RestoreFromOrb(Action afterRestore)
        {
            if (!_orbMode || _restoringFromOrb || _exiting) return;
            _restoringFromOrb = true;
            _afterOrbRestore = afterRestore;
            if (_orb == null || _orb.IsDisposed)
            {
                FinishOrbRestore();
                return;
            }
            // Let the click handler return first. The orb stays fully visible while the fresh
            // snapshot is rendered, so there is no blank interval before the expansion starts.
            BeginInvoke(new MethodInvoker(BeginOrbExpansion));
        }

        private void BeginOrbExpansion()
        {
            if (_exiting || !_orbMode) return;
            Point orbCenter = _orb != null && !_orb.IsDisposed ? _orb.CenterScreen : new Point(_mainBoundsBeforeOrb.Right - 100, _mainBoundsBeforeOrb.Top + 100);
            // The window is hidden right now, but GDI+ can still render its complete UI into a bitmap.
            // Refresh the snapshot when possible so countdowns/status changes made while folded are included.
            Bitmap fresh = CaptureUiSnapshot();
            if (fresh != null)
            {
                if (_orbSnapshot != null) { try { _orbSnapshot.Dispose(); } catch { } }
                _orbSnapshot = fresh;
            }
            if (_orbSnapshot == null)
            {
                FinishOrbRestore();
                return;
            }
            // Freeze the orb on its last frame (still visible) so the expansion overlay gets the
            // whole UI thread and can cross-fade smoothly over the ball.
            if (_orb != null && !_orb.IsDisposed) _orb.StopAnimation();
            _liveWindowPrepared = false;
            try
            {
                OrbMorphOverlay morph = new OrbMorphOverlay(_orbSnapshot, _mainBoundsBeforeOrb, orbCenter,
                    FloatingOrbForm.RestDiameter, true, FinishOrbRestore);
                morph.Covered += delegate
                {
                    // The opaque snapshot is now larger than the ball and centred on it. Hide the
                    // real orb underneath at this exact moment so it cannot reappear as a second
                    // trailing ball once the bubble starts travelling toward the main window.
                    if (_orb != null && !_orb.IsDisposed) { try { _orb.Hide(); } catch { } }
                };
                morph.LiveWindowRequested += delegate
                {
                    // The snapshot has reached full-window bounds. Paint the real window beneath
                    // it now, then let the overlay fade its remaining opacity to zero over the
                    // live window. The final handoff is therefore a cross-fade, not a sharp swap.
                    PrepareLiveWindowUnderOverlay();
                };
                _orbMorph = morph;
                morph.Show();
                morph.BringToFront();
            }
            catch
            {
                FinishOrbRestore();
            }
        }

        private void FinishOrbRestore()
        {
            if (_exiting) return;
            OrbMorphOverlay morph = _orbMorph;
            FloatingOrbForm orb = _orb;
            _orb = null;
            if (orb != null)
            {
                try { orb.StopAnimation(); orb.Hide(); } catch { }
            }
            if (!_liveWindowPrepared)
            {
                // Fallback path when no snapshot could be rendered: show the real window directly.
                RestoreMainWindowCore();
            }
            _orbMorph = null;
            // On the normal path the overlay is already fully transparent and the real window
            // has been painted, activated and positioned in the top-most band above/below it.
            // Removing the transparent layer is now visually a no-op.
            if (morph != null)
            {
                try { morph.Hide(); morph.Close(); morph.Dispose(); } catch { }
            }
            if (orb != null)
            {
                try { orb.Close(); orb.Dispose(); } catch { }
            }
            if (_orbSnapshot != null) { try { _orbSnapshot.Dispose(); } catch { } _orbSnapshot = null; }
            _orbMode = false;
            _restoringFromOrb = false;
            _liveWindowPrepared = false;
            UpdateTraySummary();
            Action next = _afterOrbRestore;
            _afterOrbRestore = null;
            BeginInvoke(new MethodInvoker(delegate
            {
                ResetTopMostAfterRestore();
                if (next != null) next();
            }));
        }

        /// <summary>
        /// Called by the morph layer at full-window bounds, before its final fade-out. The live
        /// window is rendered completely while still hidden behind the opaque top-most overlay,
        /// then the overlay is reasserted above it so it can dissolve smoothly into the real UI.
        /// </summary>
        private void PrepareLiveWindowUnderOverlay()
        {
            if (_liveWindowPrepared || _exiting || !_orbMode) return;
            _liveWindowPrepared = true;
            try { TopMost = false; } catch { }
            ShowRestoredWindowAndPaint();
            // Fully painted now: join the top-most band so no other application can cover the
            // final fade, then put the dissolving overlay back above the live window.
            try { TopMost = true; } catch { }
            Activate();
            try { Native.SetForegroundWindow(Handle); } catch { }
            if (_orbMorph != null && !_orbMorph.IsDisposed)
            {
                try { _orbMorph.BringToFront(); } catch { }
            }
        }

        private void RestoreMainWindowCore()
        {
            // The orb and its expansion overlay are top-most. The restored window must join that
            // band before the overlay is removed, otherwise it can be shown behind whichever app
            // currently has focus (which looks like the window flashing away).
            try { TopMost = true; } catch { }
            ShowRestoredWindowAndPaint();
            Activate();
            BringToFront();
            try { Native.SetForegroundWindow(Handle); } catch { }
        }

        private void ShowRestoredWindowAndPaint()
        {
            if (!Visible) Show();
            if (_mainStateBeforeOrb == FormWindowState.Maximized)
            {
                try { MaximizedBounds = Screen.FromRectangle(_mainBoundsBeforeOrb).WorkingArea; } catch { }
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                WindowState = FormWindowState.Normal;
                Bounds = _mainBoundsBeforeOrb;
            }
            ShowInTaskbar = true;
            UpdateLayout();
            UpdateTraySummary();
            Invalidate();
            Refresh();
        }

        private void ResetTopMostAfterRestore()
        {
            if (_exiting || _orbMode || !Visible) return;
            try { TopMost = false; } catch { }
            Activate();
            BringToFront();
            try { Native.SetForegroundWindow(Handle); } catch { }
        }

        private static bool LooksLikeRenderedUi(Bitmap bmp)
        {
            try
            {
                if (bmp == null || bmp.Width < 200 || bmp.Height < 200) return false;
                Color side = bmp.GetPixel(12, 12);
                Color mid = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
                Color body = bmp.GetPixel(bmp.Width - 60, bmp.Height / 2);
                if (side.A < 180 || mid.A < 180 || body.A < 180) return false;
                int diff1 = Math.Abs(side.R - mid.R) + Math.Abs(side.G - mid.G) + Math.Abs(side.B - mid.B);
                int diff2 = Math.Abs(side.R - body.R) + Math.Abs(side.G - body.G) + Math.Abs(side.B - body.B);
                return diff1 > 50 || diff2 > 50;
            }
            catch { return false; }
        }

        /// <summary>Render the full live window (custom-painted views included) into an off-screen bitmap.</summary>
        private Bitmap CaptureUiSnapshot()
        {
            try
            {
                int w = ClientSize.Width, h = ClientSize.Height;
                if (w < 200 || h < 200) return null;
                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                try
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                    if (!LooksLikeRenderedUi(bmp)) { bmp.Dispose(); return null; }
                    return bmp;
                }
                catch { try { bmp.Dispose(); } catch { } return null; }
            }
            catch { return null; }
        }

        private Point ResolveOrbLocation(Rectangle sourceBounds)
        {
            int half = FloatingOrbForm.CanvasSize / 2;
            if (_data.Settings.OrbPositionSaved)
            {
                int x = _data.Settings.OrbX, y = _data.Settings.OrbY;
                Point center = new Point(x + half, y + half);
                for (int i = 0; i < Screen.AllScreens.Length; i++)
                {
                    Rectangle wa = Screen.AllScreens[i].WorkingArea;
                    if (!wa.Contains(center)) continue;
                    int minX = wa.Left + 38 - half, maxX = wa.Right - 38 - half;
                    int minY = wa.Top + 38 - half, maxY = wa.Bottom - 38 - half;
                    x = Math.Max(minX, Math.Min(maxX, x));
                    y = Math.Max(minY, Math.Min(maxY, y));
                    return new Point(x, y);
                }
                // Saved monitor is gone: fall through to a safe default on the current screen.
            }
            Screen screen = Screen.FromRectangle(sourceBounds);
            Rectangle area = screen.WorkingArea;
            return new Point(area.Right - FloatingOrbForm.CanvasSize, area.Top + (int)((area.Height - FloatingOrbForm.CanvasSize) * 0.30));
        }

        public void OnOrbMovedByUser(Point location)
        {
            _data.Settings.OrbPositionSaved = true;
            _data.Settings.OrbX = location.X;
            _data.Settings.OrbY = location.Y;
            SaveData();
        }

        private void CleanupOrbResources()
        {
            OrbMorphOverlay morph = _orbMorph;
            _orbMorph = null;
            if (morph != null)
            {
                try { morph.StopForShutdown(); morph.Hide(); morph.Close(); morph.Dispose(); } catch { }
            }
            FloatingOrbForm orb = _orb;
            _orb = null;
            if (orb != null)
            {
                try { orb.StopAnimation(); orb.Hide(); orb.Close(); orb.Dispose(); } catch { }
            }
            if (_orbSnapshot != null) { try { _orbSnapshot.Dispose(); } catch { } _orbSnapshot = null; }
            _orbMode = false;
            _restoringFromOrb = false;
            _afterOrbRestore = null;
        }

        // ------------------------- Tray and lifetime -------------------------

        private int ComputePendingCount()
        {
            DateTime today = DateTime.Today;
            int pending = 0;
            List<OccurrenceView> occs = ScheduleEngine.GetOccurrencesOnDate(_data, today);
            for (int i = 0; i < occs.Count; i++) if (!occs[i].Completed) pending++;
            pending += ScheduleEngine.GetPreviousOverdue(_data, today).Count;
            return pending;
        }

        private void UpdateTraySummary()
        {
            if (_tray == null) return;
            int pending = ComputePendingCount();
            if (pending > 0)
            {
                _trayTodayItem.Text = _orbMode ? "悬浮球运行中 · 今天还有 " + pending + " 项待办" : "今天还有 " + pending + " 项待办";
                string tip = (_orbMode ? "工作提醒悬浮球" : "工作提醒") + " · 今天还有 " + pending + " 项待办";
                _tray.Text = tip.Length > 60 ? tip.Substring(0, 60) : tip;
            }
            else
            {
                _trayTodayItem.Text = _orbMode ? "悬浮球运行中 · 今天暂无待办" : "今天暂无待办";
                _tray.Text = (_orbMode ? "工作提醒悬浮球" : "工作提醒") + " · 今天暂无待办";
            }
        }

        public void RestoreFromTray()
        {
            if (_exiting) return;
            if (_orbMode)
            {
                RestoreFromOrb(null);
                return;
            }
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            ShowInTaskbar = true;
            Activate();
            BringToFront();
            try { Native.SetForegroundWindow(Handle); } catch { }
        }

        private void ExitApplication()
        {
            _exiting = true;
            if (_timer != null) _timer.Stop();
            if (_tray != null) _tray.Visible = false;
            CloseActivePopupSilently();
            CleanupOrbResources();
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            bool userClose = e.CloseReason == CloseReason.UserClosing;
            if (!_exiting && userClose && _data.Settings.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                if (!_trayTipShown)
                {
                    _trayTipShown = true;
                    try { _tray.ShowBalloonTip(3500, "工作提醒仍在后台运行", "关闭窗口后我会在系统托盘继续守候，到点准时提醒你。\n如需彻底退出，请右键托盘图标选择「退出」。", ToolTipIcon.Info); } catch { }
                }
                return;
            }
            _exiting = true;
            if (_timer != null) _timer.Stop();
            if (_tray != null) _tray.Visible = false;
            CloseActivePopupSilently();
            CleanupOrbResources();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            CleanupOrbResources();
            try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
            try { if (_trayMenu != null) _trayMenu.Dispose(); } catch { }
            try { if (_timer != null) _timer.Dispose(); } catch { }
            base.OnFormClosed(e);
        }
    }
}
