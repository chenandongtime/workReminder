using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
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

        public AppData Data { get { return _data; } }
        public string CategoryFilter { get { return _categoryFilter; } }

        public MainForm()
        {
            _data = DataStore.Load(out _startupWarning);
            _scheduler = new ReminderScheduler(_data);
            _lastDay = DateTime.Today;

            Text = "工作提醒";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1280, 820);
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
            _settingsView = new SettingsView(this);
            _rightHost.Controls.Add(_todayView);
            _rightHost.Controls.Add(_calendarView);
            _rightHost.Controls.Add(_allView);
            _rightHost.Controls.Add(_settingsView);
            _todayView.Visible = true;
            _calendarView.Visible = false;
            _allView.Visible = false;
            _settingsView.Visible = false;
            _settingsView.Rebind();

            _trayMenu = new ContextMenuStrip();
            _trayMenu.Font = Theme.Ui(9.2f);
            _trayMenu.BackColor = Theme.Card;
            _trayTodayItem = new ToolStripMenuItem("今天暂无待办");
            _trayTodayItem.Enabled = false;
            _trayMenu.Items.Add(_trayTodayItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add("打开工作提醒", null, delegate { RestoreFromTray(); });
            _trayMenu.Items.Add("新建日程", null, delegate { RestoreFromTray(); OpenNew(null); });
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
        private Rectangle NewButtonRect { get { return new Rectangle(20, 94, 192, 46); } }
        private Rectangle NavToday { get { return new Rectangle(16, 164, 200, 46); } }
        private Rectangle NavCalendar { get { return new Rectangle(16, 212, 200, 46); } }
        private Rectangle NavAll { get { return new Rectangle(16, 260, 200, 46); } }
        private Rectangle NavSettings { get { return new Rectangle(16, ClientSize.Height - 134, 200, 46); } }
        private Rectangle CategoryRect(int index) { return new Rectangle(20, 356 + index * 38, 200, 36); }

        private string ParentHitId(Point p)
        {
            if (CloseRect.Contains(p)) return "winclose";
            if (MaxRect.Contains(p)) return "winmax";
            if (MinRect.Contains(p)) return "winmin";
            if (p.X >= SidebarWidth) return null;
            if (NewButtonRect.Contains(p)) return "newbtn";
            if (NavToday.Contains(p)) return "navtoday";
            if (NavCalendar.Contains(p)) return "navcalendar";
            if (NavAll.Contains(p)) return "navall";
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
            if (NewButtonRect.Contains(e.Location)) { OpenNew(null); return; }
            if (NavToday.Contains(e.Location)) { ShowView(ViewKind.Today); return; }
            if (NavCalendar.Contains(e.Location)) { ShowView(ViewKind.Calendar); return; }
            if (NavAll.Contains(e.Location)) { ShowView(ViewKind.All); return; }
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

        private int CategoryCount(string key)
        {
            int n = 0;
            for (int i = 0; i < _data.Items.Count; i++) if (_data.Items[i].Category == key) n++;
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

            using (Pen p = new Pen(Color.FromArgb(22, 255, 255, 255), 1f)) g.DrawLine(p, 34, 324, 198, 324);
            Ui.Text(g, "日程分类", Theme.Ui(7.9f, true), Theme.SidebarFaint, new RectangleF(34, 334, 160, 20), StringAlignment.Near, StringAlignment.Center, false);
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

        private void DrawNav(Graphics g, Rectangle r, int icon, string label, bool active, bool hover)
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
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_exiting && Visible)
            {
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
            _settingsView.Visible = _view == ViewKind.Settings;
            if (_view == ViewKind.Today) _todayView.BringToFront();
            else if (_view == ViewKind.Calendar) _calendarView.BringToFront();
            else if (_view == ViewKind.All) _allView.BringToFront();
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
            UpdateTraySummary();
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
            DateTime start = DefaultStartFor(date);
            using (EventDialog dlg = new EventDialog(null, _data.Settings, start))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ResultItem != null)
                {
                    _data.Items.Add(dlg.ResultItem);
                    SaveData();
                    RefreshDataViews();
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
                    _data.Items[idx] = updated;
                    ScheduleEngine.PruneRecords(_data, updated);
                    SaveData();
                    RefreshDataViews();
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
            string extra = existing.Repeat != RepeatKind.None ? "\n这是一项重复日程，删除后所有未来的重复提醒也会一并取消。" : "";
            string msg = "确定要删除「" + existing.Title + "」吗？" + extra + "\n\n删除后无法恢复。";
            if (!ConfirmDialog.Ask(this, "删除这项日程？", msg, "确认删除", true, Theme.IcoDelete)) return;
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
                if (_view == ViewKind.Today && _todayView.Visible) _todayView.Invalidate();
                if (_view == ViewKind.All && _allView.Visible)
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

        // ------------------------- Tray and lifetime -------------------------

        private void UpdateTraySummary()
        {
            if (_tray == null) return;
            DateTime today = DateTime.Today;
            int pending = 0;
            List<OccurrenceView> occs = ScheduleEngine.GetOccurrencesOnDate(_data, today);
            for (int i = 0; i < occs.Count; i++) if (!occs[i].Completed) pending++;
            pending += ScheduleEngine.GetPreviousOverdue(_data, today).Count;
            if (pending > 0)
            {
                _trayTodayItem.Text = "今天还有 " + pending + " 项待办";
                string tip = "工作提醒 · 今天还有 " + pending + " 项待办";
                _tray.Text = tip.Length > 60 ? tip.Substring(0, 60) : tip;
            }
            else
            {
                _trayTodayItem.Text = "今天暂无待办";
                _tray.Text = "工作提醒 · 今天暂无待办";
            }
        }

        public void RestoreFromTray()
        {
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
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
            try { if (_trayMenu != null) _trayMenu.Dispose(); } catch { }
            try { if (_timer != null) _timer.Dispose(); } catch { }
            base.OnFormClosed(e);
        }
    }
}
