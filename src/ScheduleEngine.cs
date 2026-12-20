using System;
using System.Collections.Generic;

namespace WorkReminder
{
    /// <summary>An occurrence together with its template and completion state.</summary>
    public class OccurrenceView
    {
        public ScheduleItem Item;
        public DateTime When;
        public bool Completed;
    }

    /// <summary>Pure date/recurrence rules and read-only queries. No UI or persistence side effects.</summary>
    public static class ScheduleEngine
    {
        public static string Key(string itemId, long occurrenceTicks)
        {
            return itemId + "|" + occurrenceTicks.ToString();
        }

        public static string Key(ScheduleItem item, DateTime occurrence)
        {
            return Key(item.Id, occurrence.Ticks);
        }

        public static OccurrenceRecord FindRecord(AppData data, string itemId, long occurrenceTicks)
        {
            if (data == null || data.Records == null) return null;
            for (int i = 0; i < data.Records.Count; i++)
            {
                OccurrenceRecord r = data.Records[i];
                if (r.ItemId == itemId && r.OccurrenceTicks == occurrenceTicks) return r;
            }
            return null;
        }

        public static OccurrenceRecord GetOrCreateRecord(AppData data, string itemId, long occurrenceTicks)
        {
            OccurrenceRecord r = FindRecord(data, itemId, occurrenceTicks);
            if (r == null)
            {
                r = new OccurrenceRecord();
                r.ItemId = itemId;
                r.OccurrenceTicks = occurrenceTicks;
                data.Records.Add(r);
            }
            return r;
        }

        public static bool IsCompleted(AppData data, ScheduleItem item, DateTime occurrence)
        {
            OccurrenceRecord r = FindRecord(data, item.Id, occurrence.Ticks);
            return r != null && r.Completed;
        }

        public static bool IsMuted(AppData data, ScheduleItem item, DateTime occurrence)
        {
            OccurrenceRecord r = FindRecord(data, item.Id, occurrence.Ticks);
            return r != null && r.Muted;
        }

        public static DateTime ReminderTime(ScheduleItem item, DateTime occurrence)
        {
            if (item.ReminderMinutes < 0) return DateTime.MaxValue;
            return occurrence.AddMinutes(-item.ReminderMinutes);
        }

        private static DateTime AtTime(DateTime date, DateTime start)
        {
            return new DateTime(date.Year, date.Month, date.Day, start.Hour, start.Minute, 0, DateTimeKind.Unspecified);
        }

        /// <summary>Whether the template produces an occurrence on the given calendar date.</summary>
        public static bool OccursOn(ScheduleItem item, DateTime date)
        {
            if (item == null || item.Ongoing) return false;
            DateTime d = date.Date;
            DateTime s = item.Start.Date;
            if (d < s) return false;
            switch (item.Repeat)
            {
                case RepeatKind.None:
                    return d == s;
                case RepeatKind.Daily:
                    return true;
                case RepeatKind.Weekdays:
                    return d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday;
                case RepeatKind.Weekly:
                    return d.DayOfWeek == s.DayOfWeek;
                case RepeatKind.Monthly:
                    return d.Day == Math.Min(s.Day, DateTime.DaysInMonth(d.Year, d.Month));
                case RepeatKind.Yearly:
                    return d.Month == s.Month && d.Day == Math.Min(s.Day, DateTime.DaysInMonth(d.Year, d.Month));
                default:
                    return false;
            }
        }

        public static bool TryGetOccurrenceOn(ScheduleItem item, DateTime date, out DateTime occurrence)
        {
            occurrence = DateTime.MinValue;
            if (!OccursOn(item, date)) return false;
            occurrence = AtTime(date.Date, item.Start);
            return true;
        }

        /// <summary>First occurrence at or after fromInclusive, or null when there is none.</summary>
        public static DateTime? GetNextOccurrence(ScheduleItem item, DateTime fromInclusive)
        {
            if (item == null || item.Ongoing) return null;
            DateTime start = item.Start;
            if (item.Repeat == RepeatKind.None)
            {
                return start >= fromInclusive ? (DateTime?)start : null;
            }
            // A weekday series anchored on a Saturday/Sunday starts at its first real weekday.
            if (start >= fromInclusive && OccursOn(item, start.Date)) return start;

            DateTime from = fromInclusive;
            switch (item.Repeat)
            {
                case RepeatKind.Daily:
                {
                    DateTime d = from.Date;
                    if (d < start.Date) d = start.Date;
                    DateTime c = AtTime(d, start);
                    if (c < from) c = c.AddDays(1);
                    return c;
                }
                case RepeatKind.Weekdays:
                {
                    DateTime d = from.Date;
                    if (d < start.Date) d = start.Date;
                    for (int i = 0; i < 14; i++)
                    {
                        DayOfWeek w = d.DayOfWeek;
                        if (w != DayOfWeek.Saturday && w != DayOfWeek.Sunday)
                        {
                            DateTime c = AtTime(d, start);
                            if (c >= from && c >= start) return c;
                        }
                        d = d.AddDays(1);
                    }
                    return null;
                }
                case RepeatKind.Weekly:
                {
                    DateTime d = from.Date;
                    if (d < start.Date) d = start.Date;
                    int delta = ((int)start.DayOfWeek - (int)d.DayOfWeek + 7) % 7;
                    DateTime c = AtTime(d.AddDays(delta), start);
                    if (c < from || c < start) c = c.AddDays(7);
                    return c;
                }
                case RepeatKind.Monthly:
                {
                    int startIndex = start.Year * 12 + (start.Month - 1);
                    int fromIndex = from.Year * 12 + (from.Month - 1);
                    int idx = Math.Max(startIndex, fromIndex);
                    for (int guard = 0; guard < 24000; guard++)
                    {
                        int y = idx / 12;
                        int m = idx % 12 + 1;
                        int day = Math.Min(start.Day, DateTime.DaysInMonth(y, m));
                        DateTime c = new DateTime(y, m, day, start.Hour, start.Minute, 0, DateTimeKind.Unspecified);
                        if (c >= from && c >= start) return c;
                        idx++;
                    }
                    return null;
                }
                case RepeatKind.Yearly:
                {
                    int y = Math.Max(start.Year, from.Year);
                    for (int guard = 0; guard < 4000; guard++, y++)
                    {
                        int day = Math.Min(start.Day, DateTime.DaysInMonth(y, start.Month));
                        DateTime c = new DateTime(y, start.Month, day, start.Hour, start.Minute, 0, DateTimeKind.Unspecified);
                        if (c >= from && c >= start) return c;
                    }
                    return null;
                }
                default:
                    return null;
            }
        }

        /// <summary>Next occurrence for unsaved editor values, without mutating the template.</summary>
        public static DateTime? GetNextOccurrence(ScheduleItem item, DateTime start, RepeatKind repeat, DateTime fromInclusive)
        {
            ScheduleItem probe = item.Clone();
            probe.Start = start;
            probe.Repeat = repeat;
            return GetNextOccurrence(probe, fromInclusive);
        }

        /// <summary>All occurrences in [fromInclusive, toExclusive), ordered by time.</summary>
        public static List<DateTime> GetOccurrencesBetween(ScheduleItem item, DateTime fromInclusive, DateTime toExclusive)
        {
            List<DateTime> result = new List<DateTime>();
            if (item == null || item.Ongoing || toExclusive <= fromInclusive) return result;
            if (item.Repeat == RepeatKind.None)
            {
                DateTime s = item.Start;
                if (s >= fromInclusive && s < toExclusive) result.Add(s);
                return result;
            }
            DateTime last = toExclusive.AddTicks(-1);
            for (DateTime d = fromInclusive.Date; d <= last.Date; d = d.AddDays(1))
            {
                DateTime occ;
                if (TryGetOccurrenceOn(item, d, out occ) && occ >= fromInclusive && occ < toExclusive)
                {
                    result.Add(occ);
                }
            }
            return result;
        }

        /// <summary>Every occurrence (completed or not) on one date, ordered by time then importance.</summary>
        public static List<OccurrenceView> GetOccurrencesOnDate(AppData data, DateTime date)
        {
            List<OccurrenceView> list = new List<OccurrenceView>();
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                DateTime occ;
                if (TryGetOccurrenceOn(item, date, out occ))
                {
                    OccurrenceView v = new OccurrenceView();
                    v.Item = item;
                    v.When = occ;
                    v.Completed = IsCompleted(data, item, occ);
                    list.Add(v);
                }
            }
            SortInstances(list);
            return list;
        }

        public static void SortInstances(List<OccurrenceView> list)
        {
            list.Sort(delegate(OccurrenceView a, OccurrenceView b)
            {
                int c = a.When.CompareTo(b.When);
                if (c != 0) return c;
                c = b.Item.Important.CompareTo(a.Item.Important);
                if (c != 0) return c;
                return string.Compare(a.Item.Title, b.Item.Title, StringComparison.CurrentCulture);
            });
        }

        /// <summary>Occurrences in [fromInclusive, toExclusive) that are not completed.</summary>
        public static List<OccurrenceView> GetUpcomingInstances(AppData data, DateTime fromInclusive, DateTime toExclusive)
        {
            List<OccurrenceView> list = new List<OccurrenceView>();
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                List<DateTime> times = GetOccurrencesBetween(item, fromInclusive, toExclusive);
                for (int j = 0; j < times.Count; j++)
                {
                    if (IsCompleted(data, item, times[j])) continue;
                    OccurrenceView v = new OccurrenceView();
                    v.Item = item;
                    v.When = times[j];
                    v.Completed = false;
                    list.Add(v);
                }
            }
            SortInstances(list);
            return list;
        }

        /// <summary>The next occurrence at or after the given moment that is not completed.</summary>
        public static OccurrenceView GetNextUpcoming(AppData data, DateTime fromInclusive)
        {
            OccurrenceView best = null;
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                DateTime? next = GetNextOccurrence(item, fromInclusive);
                if (!next.HasValue) continue;
                if (IsCompleted(data, item, next.Value)) continue;
                if (best == null || next.Value < best.When || (next.Value == best.When && item.Important && !best.Item.Important))
                {
                    OccurrenceView v = new OccurrenceView();
                    v.Item = item;
                    v.When = next.Value;
                    v.Completed = false;
                    best = v;
                }
            }
            return best;
        }

        /// <summary>One-off items still unfinished whose scheduled moment is before the start of today.</summary>
        public static List<OccurrenceView> GetPreviousOverdue(AppData data, DateTime today)
        {
            List<OccurrenceView> list = new List<OccurrenceView>();
            DateTime startOfToday = today.Date;
            for (int i = 0; i < data.Items.Count; i++)
            {
                ScheduleItem item = data.Items[i];
                if (item.Ongoing) continue;
                if (item.Repeat != RepeatKind.None) continue;
                if (item.Start >= startOfToday) continue;
                if (IsCompleted(data, item, item.Start)) continue;
                OccurrenceView v = new OccurrenceView();
                v.Item = item;
                v.When = item.Start;
                v.Completed = false;
                list.Add(v);
            }
            list.Sort(delegate(OccurrenceView a, OccurrenceView b)
            {
                int c = b.When.CompareTo(a.When);
                if (c != 0) return c;
                return string.Compare(a.Item.Title, b.Item.Title, StringComparison.CurrentCulture);
            });
            return list;
        }

        /// <summary>Remove state records that no longer belong to any occurrence of the given template.</summary>
        public static void PruneRecords(AppData data, ScheduleItem item)
        {
            if (data == null || item == null) return;
            if (item.Ongoing)
            {
                data.Records.RemoveAll(delegate(OccurrenceRecord rec) { return rec.ItemId == item.Id; });
                return;
            }
            for (int i = data.Records.Count - 1; i >= 0; i--)
            {
                OccurrenceRecord r = data.Records[i];
                if (r.ItemId != item.Id) continue;
                DateTime stored = new DateTime(r.OccurrenceTicks, DateTimeKind.Unspecified);
                DateTime candidate;
                bool valid = TryGetOccurrenceOn(item, stored.Date, out candidate) && candidate.Ticks == r.OccurrenceTicks;
                if (!valid) data.Records.RemoveAt(i);
            }
        }
    }
}
