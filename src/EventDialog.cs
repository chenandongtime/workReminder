using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>Modal editor used for both creating and editing schedules.</summary>
    public class EventDialog : Form
    {
        private readonly bool _isNew;
        private readonly ScheduleItem _editing;
        private readonly UiTextInput _title;
        private readonly UiTextInput _notes;
        private readonly UiDateButton _date;
        private readonly UiSelect _hour;
        private readonly UiSelect _minute;
        private readonly UiSelect _repeat;
        private readonly UiSelect _reminder;
        private readonly UiSelect _category;
        private readonly UiSelect _priority;
        private readonly UiButton _save;
        private readonly UiButton _cancel;
        private readonly UiButton _delete;
        private readonly UiButton _close;
        private readonly UiButton _typeTimed;
        private readonly UiButton _typeOngoing;
        private DateTime _dateValue;
        private int _hourValue;
        private int _minuteValue;
        private string _error = "";
        private DatePickerPopup _datePopup;
        private bool _ongoing;
        private readonly bool _wasOngoing;

        public ScheduleItem ResultItem { get; private set; }
        public bool DeleteRequested { get; private set; }

        public EventDialog(ScheduleItem existing, AppSettings settings, DateTime defaultStart, bool startOngoing = false)
        {
            _isNew = existing == null;
            if (_isNew)
            {
                _editing = new ScheduleItem();
                DateTime d = defaultStart;
                if (d < new DateTime(2000, 1, 1)) d = DateTime.Now.AddMinutes(30);
                _editing.Start = d;
                int def = settings != null ? settings.DefaultReminderMinutes : 15;
                _editing.ReminderMinutes = Array.IndexOf(Catalog.ReminderValues, def) >= 0 ? def : 15;
                _editing.Category = "work";
            }
            else
            {
                _editing = existing.Clone();
            }
            _dateValue = _editing.Start.Date;
            _hourValue = _editing.Start.Hour;
            _minuteValue = _editing.Start.Minute;
            _ongoing = _isNew ? startOngoing : _editing.Ongoing;
            _wasOngoing = _ongoing;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Card;
            ClientSize = new Size(584, 684);
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Ui(9.5f);
            Text = _isNew ? "新建日程" : "编辑日程";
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

            _typeTimed = new UiButton();
            _typeTimed.Text = "定时日程";
            _typeTimed.FontSize = 8.9f;
            _typeTimed.Radius = 10f;
            _typeTimed.BackColor = Theme.Card;
            _typeTimed.Location = new Point(338, 178);
            _typeTimed.Size = new Size(101, 30);
            _typeTimed.Click += delegate { SetOngoing(false); };
            Controls.Add(_typeTimed);

            _typeOngoing = new UiButton();
            _typeOngoing.Text = "持续跟踪";
            _typeOngoing.FontSize = 8.9f;
            _typeOngoing.IconCode = Theme.IcoSync;
            _typeOngoing.Radius = 10f;
            _typeOngoing.BackColor = Theme.Card;
            _typeOngoing.Location = new Point(445, 178);
            _typeOngoing.Size = new Size(101, 30);
            _typeOngoing.Click += delegate { SetOngoing(true); };
            Controls.Add(_typeOngoing);

            _title = new UiTextInput(false);
            _title.Location = new Point(38, 126);
            _title.Size = new Size(508, 46);
            _title.Placeholder = "例如：项目周会、给客户回电";
            _title.MaxLength = 80;
            _title.Value = _editing.Title;
            _title.ValueChanged += delegate { ClearError(); };
            Controls.Add(_title);

            _date = new UiDateButton();
            _date.Location = new Point(38, 210);
            _date.Size = new Size(252, 44);
            _date.Date = _dateValue;
            _date.Click += delegate { OpenDatePicker(); };
            Controls.Add(_date);

            _hour = MakeSelect(302, 210, 112, 8);
            for (int i = 0; i < 24; i++) _hour.Items.Add(new SelectOption(i.ToString("00")));
            _hour.SelectedIndex = _hourValue;
            _hour.SelectedIndexChanged += delegate { _hourValue = _hour.SelectedIndex; ClearError(); };
            Controls.Add(_hour);

            _minute = MakeSelect(432, 210, 112, 8);
            for (int i = 0; i < 60; i++) _minute.Items.Add(new SelectOption(i.ToString("00")));
            _minute.SelectedIndex = _minuteValue;
            _minute.SelectedIndexChanged += delegate { _minuteValue = _minute.SelectedIndex; ClearError(); };
            Controls.Add(_minute);

            _repeat = MakeSelect(38, 292, 242, 6);
            for (int i = 0; i < Catalog.RepeatNames.Length; i++) _repeat.Items.Add(new SelectOption(Catalog.RepeatNames[i]));
            _repeat.SelectedIndex = Catalog.RepeatIndex(_editing.Repeat);
            _repeat.SelectedIndexChanged += delegate { ClearError(); };
            Controls.Add(_repeat);

            _reminder = MakeSelect(304, 292, 242, 8);
            for (int i = 0; i < Catalog.ReminderNames.Length; i++) _reminder.Items.Add(new SelectOption(Catalog.ReminderNames[i]));
            _reminder.SelectedIndex = Catalog.ReminderIndex(_editing.ReminderMinutes);
            _reminder.SelectedIndexChanged += delegate { ClearError(); };
            Controls.Add(_reminder);

            _category = MakeSelect(38, 374, 242, 6);
            for (int i = 0; i < Catalog.Categories.Length; i++)
            {
                _category.Items.Add(new SelectOption(Catalog.Categories[i].Name, Theme.Cat(Catalog.Categories[i].Key).Main));
            }
            _category.SelectedIndex = CategoryIndex(_editing.Category);
            Controls.Add(_category);

            _priority = MakeSelect(304, 374, 242, 4);
            _priority.Items.Add(new SelectOption("普通日程"));
            _priority.Items.Add(new SelectOption("重要日程", Theme.Coral));
            _priority.SelectedIndex = _editing.Important ? 1 : 0;
            Controls.Add(_priority);

            _notes = new UiTextInput(true);
            _notes.Location = new Point(38, 456);
            _notes.Size = new Size(508, 92);
            _notes.Placeholder = "添加地点、准备事项或任何想记住的细节…";
            _notes.MaxLength = 4000;
            _notes.Value = _editing.Notes;
            Controls.Add(_notes);

            _delete = new UiButton();
            _delete.Kind = UiButtonKind.Danger;
            _delete.Text = "删除日程";
            _delete.IconCode = Theme.IcoDelete;
            _delete.FontSize = 9f;
            _delete.Radius = 11f;
            _delete.Location = new Point(34, 612);
            _delete.Size = new Size(126, 44);
            _delete.BackColor = Theme.Card;
            _delete.Visible = !_isNew;
            _delete.Click += delegate
            {
                DeleteRequested = true;
                DialogResult = DialogResult.Yes;
                Close();
            };
            Controls.Add(_delete);

            _cancel = new UiButton();
            _cancel.Kind = UiButtonKind.Secondary;
            _cancel.Text = "取消";
            _cancel.BackColor = Theme.Card;
            _cancel.Location = new Point(306, 612);
            _cancel.Size = new Size(92, 44);
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_cancel);

            _save = new UiButton();
            _save.Kind = UiButtonKind.Primary;
            _save.Text = _isNew ? "保存日程" : "保存修改";
            _save.IconCode = Theme.IcoCheck;
            _save.BackColor = Theme.Card;
            _save.Location = new Point(410, 612);
            _save.Size = new Size(136, 44);
            _save.Click += delegate { TrySave(); };
            Controls.Add(_save);
            ApplyTypeVisibility();
        }

        private void SetOngoing(bool value)
        {
            if (_ongoing == value) return;
            _ongoing = value;
            ClearError();
            ApplyTypeVisibility();
        }

        private void ApplyTypeVisibility()
        {
            bool timed = !_ongoing;
            _typeTimed.Kind = timed ? UiButtonKind.Soft : UiButtonKind.Ghost;
            _typeOngoing.Kind = _ongoing ? UiButtonKind.Soft : UiButtonKind.Ghost;
            _typeTimed.Invalidate();
            _typeOngoing.Invalidate();
            Text = _isNew ? (_ongoing ? "新建跟踪任务" : "新建日程") : (_ongoing ? "编辑跟踪任务" : "编辑日程");
            _save.Text = _isNew ? (_ongoing ? "保存任务" : "保存日程") : "保存修改";
            _delete.Text = _ongoing ? "删除任务" : "删除日程";
            _date.Visible = timed;
            _hour.Visible = timed;
            _minute.Visible = timed;
            _repeat.Visible = timed;
            _reminder.Visible = timed;
            Invalidate();
        }

        private UiSelect MakeSelect(int x, int y, int w, int maxRows)
        {
            UiSelect s = new UiSelect();
            s.Location = new Point(x, y);
            s.Size = new Size(w, 44);
            s.BackColor = Theme.Card;
            s.MaxDropdownRows = maxRows;
            return s;
        }

        private static int CategoryIndex(string key)
        {
            for (int i = 0; i < Catalog.Categories.Length; i++) if (Catalog.Categories[i].Key == key) return i;
            return Catalog.Categories.Length - 1;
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
            _title.FocusInput(_isNew);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (_datePopup == null)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                    return true;
                }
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

        private void ShowError(string message, Control focus)
        {
            _error = message;
            Invalidate();
            if (focus is UiTextInput) ((UiTextInput)focus).FocusInput();
            else if (focus != null) focus.Focus();
        }

        private void OpenDatePicker()
        {
            if (_datePopup != null) return;
            DatePickerPopup pop = new DatePickerPopup(_dateValue);
            Rectangle scr = _date.RectangleToScreen(_date.ClientRectangle);
            Rectangle wa = Screen.FromRectangle(scr).WorkingArea;
            int x = scr.Left;
            int y = scr.Bottom + 6;
            if (x + pop.Width > wa.Right) x = wa.Right - pop.Width;
            if (y + pop.Height > wa.Bottom) y = scr.Top - pop.Height - 6;
            pop.Location = new Point(x, y);
            pop.DateSelected += delegate(DateTime d)
            {
                _dateValue = d.Date;
                _date.Date = d.Date;
                ClearError();
            };
            pop.FormClosed += delegate
            {
                _datePopup = null;
                if (!IsDisposed && Visible) _date.Focus();
            };
            _datePopup = pop;
            pop.Show(this);
        }

        private void TrySave()
        {
            string title = _title.Value.Trim();
            if (title.Length == 0)
            {
                ShowError("请先填写日程标题", _title);
                return;
            }
            DateTime now = DateTime.Now;
            DateTime start = new DateTime(_dateValue.Year, _dateValue.Month, _dateValue.Day, _hourValue, _minuteValue, 0, DateTimeKind.Unspecified);
            RepeatKind repeat = Catalog.RepeatValues[Math.Max(0, _repeat.SelectedIndex)];
            int reminder = Catalog.ReminderValues[Math.Max(0, _reminder.SelectedIndex)];
            bool convertingOngoingToTimed = !_isNew && _wasOngoing && !_ongoing;
            if (!_ongoing && (_isNew || convertingOngoingToTimed))
            {
                if (repeat == RepeatKind.None && start < now.AddSeconds(-20))
                {
                    ShowError("开始时间已经过去，请调整日期或时间", _date);
                    return;
                }
                if (reminder >= 0)
                {
                    DateTime? next = ScheduleEngine.GetNextOccurrence(_editing, start, repeat, now);
                    if (next.HasValue && next.Value.AddMinutes(-reminder) < now.AddSeconds(-1))
                    {
                        ShowError("该提醒时间已经过去，请调晚开始时间或更换提醒方式", _reminder);
                        return;
                    }
                }
            }
            ScheduleItem item = _editing.Clone();
            item.Title = title;
            item.Notes = _notes.Value.Trim();
            item.Start = start;
            item.Category = Catalog.Categories[Math.Max(0, _category.SelectedIndex)].Key;
            item.Important = _priority.SelectedIndex == 1;
            bool editingExistingOngoing = !_isNew && _editing.Ongoing;
            if (_ongoing)
            {
                item.Ongoing = true;
                item.Repeat = RepeatKind.None;
                item.ReminderMinutes = -1;
                if (!editingExistingOngoing)
                {
                    item.TrackingProgress = 0;
                    item.TrackingUpdatedAtTicks = now.Ticks;
                    item.TrackingUpdates = new List<TrackingUpdate>();
                    item.Urgent = false;
                    item.TrackingOrder = 0;
                }
                else
                {
                    if (item.TrackingUpdates == null) item.TrackingUpdates = new List<TrackingUpdate>();
                    if (item.TrackingUpdatedAtTicks <= 0) item.TrackingUpdatedAtTicks = now.Ticks;
                }
            }
            else
            {
                item.Ongoing = false;
                item.Repeat = repeat;
                item.ReminderMinutes = reminder;
                item.Urgent = false;
                item.TrackingOrder = 0;
                if (_wasOngoing)
                {
                    item.TrackingProgress = 0;
                    item.TrackingUpdatedAtTicks = 0;
                    item.TrackingUpdates = new List<TrackingUpdate>();
                }
            }
            item.UpdatedAtTicks = now.Ticks;
            if (_isNew) item.CreatedAtTicks = now.Ticks;
            ResultItem = item;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Ui.Prepare(g);
            Ui.DrawAppBadge(g, new RectangleF(38, 24, 42, 42));
            string heading = _ongoing ? (_isNew ? "新建跟踪任务" : "编辑跟踪任务") : (_isNew ? "新建日程" : "编辑日程");
            string subheading = _ongoing ? "不设固定时间，持续记录每一次推进" : (_isNew ? "记下重要的事，到点我会提醒你" : "调整安排，让计划始终贴合你的节奏");
            Ui.Text(g, heading, Theme.Ui(17f, true), Theme.Text, new RectangleF(94, 20, 380, 32), StringAlignment.Near, StringAlignment.Center, false);
            Ui.Text(g, subheading, Theme.Ui(8.8f), Theme.TextMuted, new RectangleF(94, 50, 410, 22), StringAlignment.Near, StringAlignment.Center, false);
            using (Pen p = new Pen(Theme.Divider, 1f))
            {
                g.DrawLine(p, 0, 92, ClientSize.Width, 92);
                g.DrawLine(p, 0, 594, ClientSize.Width, 594);
            }
            DrawLabel(g, "日程标题", 38, 102, true);
            DrawLabel(g, _ongoing ? "任务类型" : "日期与时间", 38, 186, false);
            if (_ongoing)
            {
                RectangleF panel = new RectangleF(38, 210, 508, 126);
                Ui.FillRounded(g, panel, 12f, Theme.Hex("#F0F7F3"));
                Ui.DrawRounded(g, new RectangleF(panel.X + 0.5f, panel.Y + 0.5f, panel.Width - 1f, panel.Height - 1f), 12f, Theme.Hex("#D7E9DF"), 1f);
                Ui.Circle(g, 69f, 250f, 19f, Theme.GreenSoft);
                Ui.Icon(g, Theme.IcoSync, 12f, Theme.Green, 53f, 234f, 32f, 32f);
                Ui.Text(g, "持续跟踪任务 · 不设固定时间", Theme.Ui(10.2f, true), Theme.GreenDark, new RectangleF(104, 225, 410, 26), StringAlignment.Near, StringAlignment.Center, false);
                Ui.Text(g, "不会进入日历，也不会设置闹钟或弹窗提醒。", Theme.Ui(8.7f), Theme.TextSoft, new RectangleF(104, 254, 410, 22), StringAlignment.Near, StringAlignment.Center, false);
                Ui.Text(g, "保存后放入「持续跟踪」列表，由你随时更新进度并记录进展。", Theme.Ui(8.7f), Theme.TextSoft, new RectangleF(104, 278, 426, 22), StringAlignment.Near, StringAlignment.Center, true);
                Ui.Text(g, "适合调研、方案打磨、长期学习等需要持续推进的事项。", Theme.Ui(8.4f), Theme.TextMuted, new RectangleF(104, 302, 420, 20), StringAlignment.Near, StringAlignment.Center, true);
            }
            else
            {
                DrawLabel(g, "重复", 38, 270, false);
                DrawLabel(g, "提醒", 304, 270, false);
            }
            DrawLabel(g, "分类", 38, 352, false);
            DrawLabel(g, "重要程度", 304, 352, false);
            DrawLabel(g, "备注", 38, 434, false);
            Ui.Text(g, "选填", Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(78, 434, 80, 18), StringAlignment.Near, StringAlignment.Center, false);
            if (!_ongoing) Ui.Text(g, ":", Theme.Num(10.5f, true), Theme.TextMuted, new RectangleF(413, 210, 18, 44), StringAlignment.Center, StringAlignment.Center, false);
            if (_error.Length > 0)
            {
                Ui.Circle(g, 45f, 575f, 3f, Theme.Coral);
                Ui.Text(g, _error, Theme.Ui(8.8f), Theme.Danger, new RectangleF(54, 564, 492, 22), StringAlignment.Near, StringAlignment.Center, false);
            }
            if (_isNew)
            {
                Ui.Text(g, "小提示：按 Ctrl + Enter 可以快速保存", Theme.Ui(8.2f), Theme.TextMuted, new RectangleF(38, 612, 240, 44), StringAlignment.Near, StringAlignment.Center, false);
            }
            Ui.DrawRounded(g, new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f), 16f, Theme.FieldBorder, 1f);
        }

        private void DrawLabel(Graphics g, string text, int x, int y, bool required)
        {
            Ui.Text(g, text, Theme.Ui(9f, true), Theme.Text, new RectangleF(x, y, 200, 18), StringAlignment.Near, StringAlignment.Center, false);
            if (required)
            {
                float w = Ui.Measure(g, text, Theme.Ui(9f, true));
                Ui.Text(g, "*", Theme.Ui(9.5f, true), Theme.Coral, new RectangleF(x + w + 4, y - 1, 16, 18), StringAlignment.Near, StringAlignment.Center, false);
            }
        }
    }
}
