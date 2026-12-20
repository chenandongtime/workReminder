using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace WorkReminder
{
    public enum RepeatKind
    {
        None = 0,
        Daily = 1,
        Weekdays = 2,
        Weekly = 3,
        Monthly = 4,
        Yearly = 5
    }

    /// <summary>One timestamped progress journal entry for an ongoing tracking task.</summary>
    public class TrackingUpdate
    {
        public int Progress { get; set; }
        public string Note { get; set; }
        public long UpdatedAtTicks { get; set; }

        public TrackingUpdate()
        {
            Progress = 0;
            Note = "";
            UpdatedAtTicks = 0;
        }
    }

    /// <summary>A schedule template. Start is always local wall-clock time.</summary>
    public class ScheduleItem
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Notes { get; set; }
        public long StartTicks { get; set; }
        public RepeatKind Repeat { get; set; }
        public int ReminderMinutes { get; set; }
        public string Category { get; set; }
        public bool Important { get; set; }
        public long CreatedAtTicks { get; set; }
        public long UpdatedAtTicks { get; set; }
        /// <summary>True for an ongoing task without a fixed date/time. Such items never alert or appear on the calendar.</summary>
        public bool Ongoing { get; set; }
        /// <summary>Manual completion percentage (0-100) for an ongoing task.</summary>
        public int TrackingProgress { get; set; }
        public long TrackingUpdatedAtTicks { get; set; }
        /// <summary>Chronological journal of progress notes, oldest first.</summary>
        public List<TrackingUpdate> TrackingUpdates { get; set; }
        /// <summary>Urgency axis for an ongoing task's quadrant (importance is Important).</summary>
        public bool Urgent { get; set; }
        /// <summary>Manual priority position among active ongoing tasks, persisted across drag reorder.</summary>
        public int TrackingOrder { get; set; }

        [ScriptIgnore]
        public DateTime Start
        {
            get { return new DateTime(StartTicks, DateTimeKind.Unspecified); }
            set { StartTicks = new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, DateTimeKind.Unspecified).Ticks; }
        }

        public ScheduleItem()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = "";
            Notes = "";
            Repeat = RepeatKind.None;
            ReminderMinutes = 15;
            Category = "work";
            Important = false;
            Ongoing = false;
            TrackingProgress = 0;
            TrackingUpdatedAtTicks = 0;
            TrackingUpdates = new List<TrackingUpdate>();
            Urgent = false;
            TrackingOrder = 0;
            CreatedAtTicks = DateTime.Now.Ticks;
            UpdatedAtTicks = CreatedAtTicks;
        }

        public ScheduleItem Clone()
        {
            return (ScheduleItem)MemberwiseClone();
        }
    }

    /// <summary>State of one concrete occurrence of a schedule.</summary>
    public class OccurrenceRecord
    {
        public string ItemId { get; set; }
        public long OccurrenceTicks { get; set; }
        public bool Completed { get; set; }
        public long CompletedAtTicks { get; set; }
        /// <summary>True when the user dismissed or completed the reminder; no more alerts for this occurrence.</summary>
        public bool Muted { get; set; }
        /// <summary>Non-zero while a snooze is pending.</summary>
        public long SnoozeUntilTicks { get; set; }

        public OccurrenceRecord()
        {
            ItemId = "";
        }
    }

    public class AppSettings
    {
        public int DefaultReminderMinutes { get; set; }
        public bool SoundEnabled { get; set; }
        public bool MinimizeToTrayOnClose { get; set; }
        /// <summary>How many top-priority ongoing tasks the Today panel shows (1-8).</summary>
        public int HomeTrackingTop { get; set; }
        /// <summary>Last floating-orb window position in screen pixels; remembered across launches.</summary>
        public bool OrbPositionSaved { get; set; }
        public int OrbX { get; set; }
        public int OrbY { get; set; }

        public AppSettings()
        {
            DefaultReminderMinutes = 15;
            SoundEnabled = true;
            MinimizeToTrayOnClose = true;
            HomeTrackingTop = 5;
            OrbPositionSaved = false;
            OrbX = 0;
            OrbY = 0;
        }
    }

    public class AppData
    {
        public int Version { get; set; }
        public List<ScheduleItem> Items { get; set; }
        public List<OccurrenceRecord> Records { get; set; }
        public AppSettings Settings { get; set; }

        public AppData()
        {
            Version = 1;
            Items = new List<ScheduleItem>();
            Records = new List<OccurrenceRecord>();
            Settings = new AppSettings();
        }
    }

    public class CategoryInfo
    {
        public string Key;
        public string Name;
        public CategoryInfo(string key, string name) { Key = key; Name = name; }
    }

    public class AlertInstance
    {
        public ScheduleItem Item;
        public DateTime Occurrence;
        public DateTime ReminderAt;
        public bool FromSnooze;
    }

    /// <summary>Shared labels and option lists used by both the engine and the UI.</summary>
    public static class Catalog
    {
        public static readonly CategoryInfo[] Categories = new CategoryInfo[]
        {
            new CategoryInfo("work", "工作"),
            new CategoryInfo("personal", "个人"),
            new CategoryInfo("study", "学习"),
            new CategoryInfo("health", "健康"),
            new CategoryInfo("other", "其他")
        };

        public static readonly int[] ReminderValues = new int[] { -1, 0, 5, 15, 30, 60, 1440 };
        public static readonly string[] ReminderNames = new string[]
        {
            "不提醒", "准时提醒", "提前 5 分钟", "提前 15 分钟", "提前 30 分钟", "提前 1 小时", "提前 1 天"
        };

        public static readonly RepeatKind[] RepeatValues = new RepeatKind[]
        {
            RepeatKind.None, RepeatKind.Daily, RepeatKind.Weekdays, RepeatKind.Weekly, RepeatKind.Monthly, RepeatKind.Yearly
        };
        public static readonly string[] RepeatNames = new string[]
        {
            "不重复", "每天", "每个工作日", "每周", "每月", "每年"
        };

        public static readonly string[] WeekShort = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
        public static readonly string[] WeekFull = new string[] { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };

        public static CategoryInfo Category(string key)
        {
            for (int i = 0; i < Categories.Length; i++)
            {
                if (Categories[i].Key == key) return Categories[i];
            }
            return Categories[Categories.Length - 1];
        }

        public static string CategoryName(string key)
        {
            return Category(key).Name;
        }

        public static int ReminderIndex(int minutes)
        {
            for (int i = 0; i < ReminderValues.Length; i++)
            {
                if (ReminderValues[i] == minutes) return i;
            }
            return 3;
        }

        public static string ReminderName(int minutes)
        {
            return ReminderNames[ReminderIndex(minutes)];
        }

        public static int RepeatIndex(RepeatKind kind)
        {
            for (int i = 0; i < RepeatValues.Length; i++)
            {
                if (RepeatValues[i] == kind) return i;
            }
            return 0;
        }

        public static string LocalDate(DateTime date)
        {
            return date.ToString("yyyy年M月d日");
        }

        public static string FriendlyDate(DateTime date, DateTime today)
        {
            int diff = (date.Date - today.Date).Days;
            if (diff == 0) return "今天";
            if (diff == 1) return "明天";
            if (diff == 2) return "后天";
            if (diff == -1) return "昨天";
            if (date.Year == today.Year) return date.ToString("M月d日");
            return date.ToString("yyyy年M月d日");
        }

        /// <summary>Human readable description of when a template happens, e.g. 每周日 09:00.</summary>
        public static string DescribeRepeat(ScheduleItem item)
        {
            DateTime s = item.Start;
            switch (item.Repeat)
            {
                case RepeatKind.Daily: return "每天";
                case RepeatKind.Weekdays: return "每个工作日";
                case RepeatKind.Weekly: return "每" + WeekFull[(int)s.DayOfWeek];
                case RepeatKind.Monthly: return "每月 " + s.Day + " 日";
                case RepeatKind.Yearly: return "每年 " + s.Month + " 月 " + s.Day + " 日";
                default: return "不重复";
            }
        }
    }
}
