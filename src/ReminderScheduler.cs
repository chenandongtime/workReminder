using System;
using System.Collections.Generic;

namespace WorkReminder
{
    /// <summary>
    /// Decides which reminders are due. Works with an injected clock, which keeps it deterministic and testable.
    /// State is stored per occurrence (template id + original scheduled ticks).
    /// </summary>
    public class ReminderScheduler
    {
        private AppData _data;
        private readonly HashSet<string> _alertedThisRun = new HashSet<string>();

        /// <summary>Reminders missed while the app was closed are still surfaced within this window.</summary>
        public static TimeSpan GracePeriod = TimeSpan.FromHours(6);

        public ReminderScheduler(AppData data)
        {
            _data = data;
        }

        public AppData Data { get { return _data; } }

        public List<AlertInstance> Poll(DateTime now)
        {
            List<AlertInstance> due = new List<AlertInstance>();
            if (_data == null) return due;
            for (int i = 0; i < _data.Items.Count; i++)
            {
                ScheduleItem item = _data.Items[i];
                if (item.Ongoing) continue;
                if (item.ReminderMinutes < 0) continue;

                // Occurrences that can matter now: a little in the past (grace / snooze) and
                // up to two days ahead (a 1-day-early reminder can be due for tomorrow's event).
                DateTime firstDate = now.Date.AddDays(-1);
                DateTime lastDate = now.Date.AddDays(2);
                for (DateTime d = firstDate; d <= lastDate; d = d.AddDays(1))
                {
                    DateTime occ;
                    if (!ScheduleEngine.TryGetOccurrenceOn(item, d, out occ)) continue;
                    DateTime reminderAt = occ.AddMinutes(-item.ReminderMinutes);
                    // Cheap filter: original reminder far in the future, and no snooze can be pending for it.
                    long ticks = occ.Ticks;
                    string key = ScheduleEngine.Key(item.Id, ticks);
                    OccurrenceRecord rec = ScheduleEngine.FindRecord(_data, item.Id, ticks);

                    if (rec != null && (rec.Completed || rec.Muted))
                    {
                        continue;
                    }

                    if (_alertedThisRun.Contains(key))
                    {
                        if (rec != null && rec.SnoozeUntilTicks > 0 && rec.SnoozeUntilTicks <= now.Ticks)
                        {
                            rec.SnoozeUntilTicks = 0;
                            AlertInstance a = MakeAlert(item, occ, reminderAt, true);
                            due.Add(a);
                        }
                        continue;
                    }

                    if (rec != null && rec.SnoozeUntilTicks > 0)
                    {
                        // Pending snooze restored from disk.
                        if (rec.SnoozeUntilTicks <= now.Ticks)
                        {
                            rec.SnoozeUntilTicks = 0;
                            _alertedThisRun.Add(key);
                            due.Add(MakeAlert(item, occ, reminderAt, true));
                        }
                        continue;
                    }

                    if (reminderAt <= now && now - reminderAt <= GracePeriod)
                    {
                        _alertedThisRun.Add(key);
                        due.Add(MakeAlert(item, occ, reminderAt, false));
                    }
                }
            }
            due.Sort(delegate(AlertInstance a, AlertInstance b)
            {
                int c = a.ReminderAt.CompareTo(b.ReminderAt);
                if (c != 0) return c;
                return a.Occurrence.CompareTo(b.Occurrence);
            });
            return due;
        }

        private static AlertInstance MakeAlert(ScheduleItem item, DateTime occ, DateTime reminderAt, bool fromSnooze)
        {
            AlertInstance a = new AlertInstance();
            a.Item = item;
            a.Occurrence = occ;
            a.ReminderAt = reminderAt;
            a.FromSnooze = fromSnooze;
            return a;
        }

        /// <summary>Mark an occurrence completed or reopen it. Completing silences pending snoozes.</summary>
        public OccurrenceRecord SetCompleted(string itemId, long occurrenceTicks, bool completed, DateTime now)
        {
            OccurrenceRecord rec = ScheduleEngine.GetOrCreateRecord(_data, itemId, occurrenceTicks);
            rec.Completed = completed;
            rec.CompletedAtTicks = completed ? now.Ticks : 0;
            rec.SnoozeUntilTicks = 0;
            rec.Muted = completed;
            return rec;
        }

        /// <summary>The user closed a reminder without completing it.</summary>
        public void Dismiss(string itemId, long occurrenceTicks)
        {
            OccurrenceRecord rec = ScheduleEngine.GetOrCreateRecord(_data, itemId, occurrenceTicks);
            rec.Muted = true;
            rec.SnoozeUntilTicks = 0;
            _alertedThisRun.Add(ScheduleEngine.Key(itemId, occurrenceTicks));
        }

        public void Snooze(string itemId, long occurrenceTicks, int minutes, DateTime now)
        {
            OccurrenceRecord rec = ScheduleEngine.GetOrCreateRecord(_data, itemId, occurrenceTicks);
            rec.SnoozeUntilTicks = now.AddMinutes(minutes).Ticks;
            _alertedThisRun.Add(ScheduleEngine.Key(itemId, occurrenceTicks));
        }

        public bool HasPendingSnooze(string itemId, long occurrenceTicks)
        {
            OccurrenceRecord rec = ScheduleEngine.FindRecord(_data, itemId, occurrenceTicks);
            return rec != null && rec.SnoozeUntilTicks > 0;
        }
    }
}
