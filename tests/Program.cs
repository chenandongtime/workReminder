using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WorkReminder;

namespace WorkReminder.Tests
{
    internal static class TestRunner
    {
        private static int _passed;
        private static int _failed;

        private static void Check(bool condition, string name)
        {
            if (condition) { _passed++; }
            else { _failed++; Console.WriteLine("  [FAIL] " + name); }
        }

        private static void Equal<T>(T actual, T expected, string name)
        {
            bool ok = EqualityComparer<T>.Default.Equals(actual, expected);
            if (ok) _passed++;
            else
            {
                _failed++;
                Console.WriteLine("  [FAIL] " + name + "  expected=" + expected + " actual=" + actual);
            }
        }

        private static DateTime D(int y, int m, int d, int h = 0, int min = 0)
        {
            return new DateTime(y, m, d, h, min, 0, DateTimeKind.Unspecified);
        }

        private static ScheduleItem Item(string title, DateTime start, RepeatKind repeat, int reminderMinutes)
        {
            ScheduleItem it = new ScheduleItem();
            it.Title = title;
            it.Start = start;
            it.Repeat = repeat;
            it.ReminderMinutes = reminderMinutes;
            return it;
        }

        private static DateTime? Next(ScheduleItem it, DateTime from)
        {
            return ScheduleEngine.GetNextOccurrence(it, from);
        }

        private static void Section(string title)
        {
            Console.WriteLine("== " + title);
        }

        [STAThread]
        private static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("WorkReminder core tests");
            RecurrenceTests();
            QueryTests();
            SchedulerTests();
            OngoingTaskTests();
            TrackingReorderTests();
            PersistenceTests();
            StorageLocationTests();
            Console.WriteLine();
            Console.WriteLine("PASSED " + _passed + "   FAILED " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void RecurrenceTests()
        {
            Section("recurrence");
            // one-off
            ScheduleItem one = Item("one-off", D(2026, 12, 20, 15, 0), RepeatKind.None, 15);
            Equal(Next(one, D(2026, 12, 20, 14, 0)), (DateTime?)D(2026, 12, 20, 15, 0), "one-off before");
            Equal(Next(one, D(2026, 12, 20, 15, 0)), (DateTime?)D(2026, 12, 20, 15, 0), "one-off exactly at start");
            Equal(Next(one, D(2026, 12, 20, 15, 1)), (DateTime?)null, "one-off after");
            Check(ScheduleEngine.OccursOn(one, D(2026, 12, 20)), "one-off occurs on start date");
            Check(!ScheduleEngine.OccursOn(one, D(2026, 12, 21)), "one-off not on next date");

            // daily
            ScheduleItem daily = Item("daily", D(2026, 12, 18, 9, 0), RepeatKind.Daily, 15);
            Equal(Next(daily, D(2026, 12, 20, 8, 0)), (DateTime?)D(2026, 12, 20, 9, 0), "daily before time same day");
            Equal(Next(daily, D(2026, 12, 20, 9, 0)), (DateTime?)D(2026, 12, 20, 9, 0), "daily exact");
            Equal(Next(daily, D(2026, 12, 20, 9, 1)), (DateTime?)D(2026, 12, 21, 9, 0), "daily passed time -> next day");
            Check(!ScheduleEngine.OccursOn(daily, D(2026, 12, 17)), "daily before start date no occurrence");
            Equal(ScheduleEngine.GetOccurrencesBetween(daily, D(2026, 12, 20, 0, 0), D(2026, 12, 23, 0, 0)).Count, 3, "daily occurrences in 3-day range");

            // weekdays
            ScheduleItem weekdays = Item("weekdays", D(2026, 12, 18, 9, 0), RepeatKind.Weekdays, 10); // Friday
            Check(ScheduleEngine.OccursOn(weekdays, D(2026, 12, 18)), "weekdays Friday occurs");
            Check(!ScheduleEngine.OccursOn(weekdays, D(2026, 12, 19)), "weekdays Saturday skipped");
            Check(!ScheduleEngine.OccursOn(weekdays, D(2026, 12, 20)), "weekdays Sunday skipped");
            Check(ScheduleEngine.OccursOn(weekdays, D(2026, 12, 21)), "weekdays Monday occurs");
            Equal(Next(weekdays, D(2026, 12, 19, 10, 0)), (DateTime?)D(2026, 12, 21, 9, 0), "weekdays from Saturday -> Monday");
            Equal(Next(weekdays, D(2026, 12, 21, 9, 1)), (DateTime?)D(2026, 12, 22, 9, 0), "weekdays next day");
            Equal(Next(weekdays, D(2026, 12, 25, 9, 1)), (DateTime?)D(2026, 12, 28, 9, 0), "weekdays Friday after -> Monday");
            Equal(Next(weekdays, D(2026, 12, 20, 0, 0)), (DateTime?)D(2026, 12, 21, 9, 0), "weekdays Sunday -> Monday");
            // anchored on a weekend: first real occurrence is Monday
            ScheduleItem satStart = Item("sat-start", D(2026, 12, 19, 9, 0), RepeatKind.Weekdays, 0);
            Check(!ScheduleEngine.OccursOn(satStart, D(2026, 12, 19)), "weekday series anchored on Saturday has no Saturday occurrence");
            Equal(Next(satStart, D(2026, 12, 18, 0, 0)), (DateTime?)D(2026, 12, 21, 9, 0), "weekday series anchored on Saturday starts Monday");
            Equal(Next(satStart, D(2026, 12, 19, 8, 0)), (DateTime?)D(2026, 12, 21, 9, 0), "weekday series from Saturday morning");
            Equal(Next(satStart, D(2026, 12, 21, 9, 0)), (DateTime?)D(2026, 12, 21, 9, 0), "weekday series anchored weekend exact Monday");

            // weekly
            ScheduleItem weekly = Item("weekly", D(2026, 12, 20, 10, 0), RepeatKind.Weekly, 30); // Sunday
            Check(ScheduleEngine.OccursOn(weekly, D(2026, 12, 20)), "weekly start day occurs");
            Check(!ScheduleEngine.OccursOn(weekly, D(2026, 12, 23)), "weekly Wednesday no");
            Check(ScheduleEngine.OccursOn(weekly, D(2026, 12, 27)), "weekly next Sunday");
            Equal(Next(weekly, D(2026, 12, 20, 9, 0)), (DateTime?)D(2026, 12, 20, 10, 0), "weekly before start same day");
            Equal(Next(weekly, D(2026, 12, 20, 10, 1)), (DateTime?)D(2026, 12, 27, 10, 0), "weekly after -> next week");
            Equal(Next(weekly, D(2026, 12, 23, 0, 0)), (DateTime?)D(2026, 12, 27, 10, 0), "weekly mid-week -> next Sunday");

            // monthly, clamped to the last day of shorter months
            ScheduleItem monthly = Item("monthly-31", D(2026, 1, 31, 8, 0), RepeatKind.Monthly, 15);
            Check(ScheduleEngine.OccursOn(monthly, D(2026, 1, 31)), "monthly Jan 31");
            Check(ScheduleEngine.OccursOn(monthly, D(2026, 2, 28)), "monthly clamps to Feb 28 in 2026");
            Check(!ScheduleEngine.OccursOn(monthly, D(2026, 2, 27)), "monthly not Feb 27");
            Check(ScheduleEngine.OccursOn(monthly, D(2026, 3, 31)), "monthly Mar 31");
            Check(ScheduleEngine.OccursOn(monthly, D(2026, 4, 30)), "monthly clamps to Apr 30");
            Check(!ScheduleEngine.OccursOn(monthly, D(2026, 5, 30)), "monthly May 31 only");
            Equal(Next(monthly, D(2026, 2, 1, 0, 0)), (DateTime?)D(2026, 2, 28, 8, 0), "monthly Feb occurrence");
            Equal(Next(monthly, D(2026, 2, 28, 8, 1)), (DateTime?)D(2026, 3, 31, 8, 0), "monthly after Feb -> Mar 31");
            ScheduleItem monthlyLeap = Item("monthly-leap", D(2028, 1, 31, 8, 0), RepeatKind.Monthly, 15);
            Check(ScheduleEngine.OccursOn(monthlyLeap, D(2028, 2, 29)), "monthly leap-year Feb 29");
            ScheduleItem monthly30 = Item("monthly-30", D(2026, 1, 30, 8, 0), RepeatKind.Monthly, 15);
            Check(ScheduleEngine.OccursOn(monthly30, D(2026, 2, 28)), "monthly day 30 clamps to Feb 28");
            Check(ScheduleEngine.OccursOn(monthly30, D(2026, 3, 30)), "monthly day 30 returns to 30 in March");
            Equal(Next(monthly, D(2026, 12, 31, 9, 0)), (DateTime?)D(2027, 1, 31, 8, 0), "monthly across year boundary");

            // yearly, including leap day clamped in common years
            ScheduleItem yearly = Item("yearly", D(2024, 2, 29, 9, 0), RepeatKind.Yearly, 1440);
            Check(ScheduleEngine.OccursOn(yearly, D(2024, 2, 29)), "yearly leap day 2024");
            Check(ScheduleEngine.OccursOn(yearly, D(2025, 2, 28)), "yearly Feb 29 clamps to Feb 28 in 2025");
            Check(!ScheduleEngine.OccursOn(yearly, D(2025, 3, 1)), "yearly not Mar 1");
            Check(ScheduleEngine.OccursOn(yearly, D(2028, 2, 29)), "yearly leap day returns 2028");
            Equal(Next(yearly, D(2025, 1, 1, 0, 0)), (DateTime?)D(2025, 2, 28, 9, 0), "yearly next common-year date");
            Equal(Next(yearly, D(2025, 2, 28, 9, 1)), (DateTime?)D(2026, 2, 28, 9, 0), "yearly next year after date");
            Equal(Next(yearly, D(2027, 3, 1, 0, 0)), (DateTime?)D(2028, 2, 29, 9, 0), "yearly leaps to 2028");
            ScheduleItem yearlyNewYear = Item("new-year", D(2026, 1, 1, 0, 0), RepeatKind.Yearly, 0);
            Equal(Next(yearlyNewYear, D(2026, 1, 1, 0, 1)), (DateTime?)D(2027, 1, 1, 0, 0), "yearly midnight boundary");

            // range query
            List<DateTime> wk = ScheduleEngine.GetOccurrencesBetween(weekdays, D(2026, 12, 18, 0, 0), D(2026, 12, 23, 0, 0));
            Check(wk.Count == 3 && wk[0] == D(2026, 12, 18, 9, 0) && wk[1] == D(2026, 12, 21, 9, 0) && wk[2] == D(2026, 12, 22, 9, 0), "weekday range Fri/Mon/Tue");
            Check(ScheduleEngine.GetOccurrencesBetween(one, D(2026, 12, 20, 15, 0), D(2026, 12, 21, 0, 0)).Count == 1, "one-off range inclusive lower bound");
            Check(ScheduleEngine.GetOccurrencesBetween(one, D(2026, 12, 20, 15, 0), D(2026, 12, 20, 15, 0)).Count == 0, "empty range");

            // reminder offsets crossing date and year boundaries
            Equal(ScheduleEngine.ReminderTime(Item("a", D(2026, 1, 1, 0, 10), RepeatKind.None, 15), D(2026, 1, 1, 0, 10)), D(2025, 12, 31, 23, 55), "15-min offset crosses year");
            Equal(ScheduleEngine.ReminderTime(Item("a", D(2026, 3, 1, 9, 0), RepeatKind.None, 1440), D(2026, 3, 1, 9, 0)), D(2026, 2, 28, 9, 0), "1-day offset crosses month");
            Equal(ScheduleEngine.ReminderTime(Item("a", D(2026, 3, 1, 9, 0), RepeatKind.None, -1), D(2026, 3, 1, 9, 0)), DateTime.MaxValue, "no reminder returns MaxValue");
        }

        private static void QueryTests()
        {
            Section("queries and completion state");
            AppData data = new AppData();
            ScheduleItem a = Item("A one-off future", D(2026, 12, 20, 16, 0), RepeatKind.None, 15);
            ScheduleItem b = Item("B recurring daily", D(2026, 12, 18, 18, 0), RepeatKind.Daily, 15);
            ScheduleItem c = Item("C overdue one-off", D(2026, 12, 18, 9, 0), RepeatKind.None, 15);
            ScheduleItem d = Item("D tomorrow important", D(2026, 12, 21, 10, 0), RepeatKind.None, 15);
            d.Important = true;
            data.Items.AddRange(new ScheduleItem[] { a, b, c, d });
            OccurrenceRecord rb = ScheduleEngine.GetOrCreateRecord(data, b.Id, D(2026, 12, 20, 18, 0).Ticks);
            rb.Completed = true;
            OccurrenceRecord rc = ScheduleEngine.GetOrCreateRecord(data, c.Id, c.Start.Ticks);
            rc.Completed = true;
            rc.Muted = true;
            DateTime now = D(2026, 12, 20, 15, 30);
            List<OccurrenceView> today = ScheduleEngine.GetOccurrencesOnDate(data, now.Date);
            Equal(today.Count, 2, "today occurrences count (A,B)");
            Check(today[0].Item.Id == a.Id && !today[0].Completed, "today sorted first A");
            Check(today[1].Item.Id == b.Id && today[1].Completed, "recurring occurrence completion is per occurrence");
            ScheduleItem bCopy = b.Clone();
            bCopy.Start = D(2026, 12, 21, 18, 0);
            Check(!ScheduleEngine.IsCompleted(data, b, D(2026, 12, 21, 18, 0)), "next recurring occurrence not completed");
            OccurrenceView next = ScheduleEngine.GetNextUpcoming(data, now);
            Check(next != null && next.Item.Id == a.Id && next.When == D(2026, 12, 20, 16, 0), "next upcoming A");
            List<OccurrenceView> prev = ScheduleEngine.GetPreviousOverdue(data, now.Date);
            Equal(prev.Count, 0, "completed overdue excluded");
            rc.Completed = false; rc.Muted = false;
            prev = ScheduleEngine.GetPreviousOverdue(data, now.Date);
            Equal(prev.Count, 1, "reopened past item surfaces as overdue");
            List<OccurrenceView> next7 = ScheduleEngine.GetUpcomingInstances(data, D(2026, 12, 21, 0, 0), D(2026, 12, 28, 0, 0));
            // B daily 21..27 = 7, D on 21 = 1 -> 8; completed B today does not affect future occurrences
            Equal(next7.Count, 8, "next 7 days includes recurring each day + one-off");
            Check(next7[0].Item.Id == d.Id && next7[0].When == D(2026, 12, 21, 10, 0), "important first on time tie");
            // completing A removes it from next upcoming
            OccurrenceRecord ra = ScheduleEngine.GetOrCreateRecord(data, a.Id, a.Start.Ticks);
            ra.Completed = true;
            OccurrenceView nextAfter = ScheduleEngine.GetNextUpcoming(data, now);
            Check(nextAfter != null && nextAfter.Item.Id == d.Id, "after completing A next upcoming skips it");
            // prune records after changing one-off time
            ScheduleItem moved = a.Clone();
            moved.Start = D(2026, 12, 22, 16, 0);
            ScheduleEngine.PruneRecords(data, moved);
            Check(ScheduleEngine.FindRecord(data, a.Id, a.Start.Ticks) == null, "orphaned record pruned after time change");
            // prune keeps recurring completion at valid occurrence date
            ScheduleEngine.PruneRecords(data, b);
            Check(ScheduleEngine.FindRecord(data, b.Id, D(2026, 12, 20, 18, 0).Ticks) != null, "valid recurring record kept");
        }

        private static AlertInstance Single(List<AlertInstance> list)
        {
            return list.Count == 0 ? null : list[0];
        }

        private static void SchedulerTests()
        {
            Section("reminder scheduling");

            // Basic due time and dedup
            AppData data = new AppData();
            ScheduleItem meeting = Item("项目周会", D(2026, 12, 20, 15, 0), RepeatKind.None, 15);
            data.Items.Add(meeting);
            ReminderScheduler s = new ReminderScheduler(data);
            Equal(s.Poll(D(2026, 12, 20, 14, 44)).Count, 0, "not due one minute before reminder");
            List<AlertInstance> due = s.Poll(D(2026, 12, 20, 14, 45));
            Equal(due.Count, 1, "due exactly at reminder time");
            Equal(due.Count == 1 ? due[0].Occurrence : DateTime.MinValue, D(2026, 12, 20, 15, 0), "alert reports occurrence start");
            Equal(due.Count == 1 ? due[0].ReminderAt : DateTime.MinValue, D(2026, 12, 20, 14, 45), "alert reports reminder moment");
            Equal(s.Poll(D(2026, 12, 20, 14, 45).AddSeconds(1)).Count, 0, "same reminder not emitted twice");
            Equal(s.Poll(D(2026, 12, 20, 15, 1)).Count, 0, "still no duplicate after start");
            s.Dismiss(meeting.Id, meeting.Start.Ticks);
            Equal(s.Poll(D(2026, 12, 20, 15, 2)).Count, 0, "dismissed stays silent");
            ReminderScheduler restarted = new ReminderScheduler(data);
            Equal(restarted.Poll(D(2026, 12, 20, 15, 3)).Count, 0, "dismissal persisted across restart");

            // No reminder
            AppData mutedData = new AppData();
            mutedData.Items.Add(Item("仅记录", D(2026, 12, 20, 15, 0), RepeatKind.None, -1));
            Equal(new ReminderScheduler(mutedData).Poll(D(2026, 12, 20, 15, 0)).Count, 0, "reminder disabled never fires");

            // Complete and reopen
            AppData d2 = new AppData();
            ScheduleItem m2 = Item("提交报告", D(2026, 12, 20, 15, 0), RepeatKind.None, 0);
            d2.Items.Add(m2);
            ReminderScheduler s2 = new ReminderScheduler(d2);
            Equal(s2.Poll(D(2026, 12, 20, 15, 0)).Count, 1, "at-time reminder fires");
            s2.SetCompleted(m2.Id, m2.Start.Ticks, true, D(2026, 12, 20, 15, 0));
            OccurrenceRecord rr = ScheduleEngine.FindRecord(d2, m2.Id, m2.Start.Ticks);
            Check(rr != null && rr.Completed && rr.Muted, "complete marks completed+muted");
            Equal(new ReminderScheduler(d2).Poll(D(2026, 12, 20, 15, 1)).Count, 0, "completed reminder persists silent");
            s2.SetCompleted(m2.Id, m2.Start.Ticks, false, D(2026, 12, 20, 15, 2));
            rr = ScheduleEngine.FindRecord(d2, m2.Id, m2.Start.Ticks);
            Check(rr != null && !rr.Completed && !rr.Muted && rr.CompletedAtTicks == 0, "reopen restores state");
            Equal(s2.Poll(D(2026, 12, 20, 15, 3)).Count, 0, "reopen within same run does not immediately re-alert");

            // Snooze
            AppData d3 = new AppData();
            ScheduleItem m3 = Item("给客户回电", D(2026, 12, 20, 15, 0), RepeatKind.None, 0);
            d3.Items.Add(m3);
            ReminderScheduler s3 = new ReminderScheduler(d3);
            Equal(s3.Poll(D(2026, 12, 20, 15, 0)).Count, 1, "initial alert for snooze");
            s3.Snooze(m3.Id, m3.Start.Ticks, 10, D(2026, 12, 20, 15, 0));
            Check(s3.HasPendingSnooze(m3.Id, m3.Start.Ticks), "snooze recorded");
            Equal(s3.Poll(D(2026, 12, 20, 15, 9).AddSeconds(59)).Count, 0, "snooze not early");
            List<AlertInstance> sn = s3.Poll(D(2026, 12, 20, 15, 10));
            Equal(sn.Count, 1, "snooze due after 10 minutes");
            Check(sn.Count == 1 && sn[0].FromSnooze, "snooze flagged");
            Equal(s3.Poll(D(2026, 12, 20, 15, 10).AddSeconds(2)).Count, 0, "snoozed alert not repeated");
            // restored pending snooze after restart
            s3.Snooze(m3.Id, m3.Start.Ticks, 5, D(2026, 12, 20, 15, 10));
            ReminderScheduler s3b = new ReminderScheduler(d3);
            Equal(s3b.Poll(D(2026, 12, 20, 15, 12)).Count, 0, "restored snooze not early");
            Equal(s3b.Poll(D(2026, 12, 20, 15, 15)).Count, 1, "restored snooze fires at due time");
            // completing cancels pending snooze
            s3b.Snooze(m3.Id, m3.Start.Ticks, 30, D(2026, 12, 20, 15, 15));
            s3b.SetCompleted(m3.Id, m3.Start.Ticks, true, D(2026, 12, 20, 15, 16));
            ReminderScheduler s3c = new ReminderScheduler(d3);
            Equal(s3c.Poll(D(2026, 12, 20, 15, 46)).Count, 0, "completion cancels pending snooze after restart");

            // Dismiss
            AppData d4 = new AppData();
            ScheduleItem m4 = Item("关掉提醒", D(2026, 12, 20, 15, 0), RepeatKind.None, 5);
            d4.Items.Add(m4);
            ReminderScheduler s4 = new ReminderScheduler(d4);
            Equal(s4.Poll(D(2026, 12, 20, 14, 55)).Count, 1, "fired before dismiss");
            s4.Dismiss(m4.Id, m4.Start.Ticks);
            Equal(s4.Poll(D(2026, 12, 20, 14, 56)).Count, 0, "dismiss silent current run");
            Equal(new ReminderScheduler(d4).Poll(D(2026, 12, 20, 14, 57)).Count, 0, "dismiss silent after restart");

            // Grace while app was closed
            AppData d5 = new AppData();
            ScheduleItem m5 = Item("app关闭时错过", D(2026, 12, 20, 9, 0), RepeatKind.None, 0);
            d5.Items.Add(m5);
            ReminderScheduler s5 = new ReminderScheduler(d5);
            ReminderScheduler.GracePeriod = TimeSpan.FromHours(6);
            Equal(s5.Poll(D(2026, 12, 20, 14, 59)).Count, 1, "missed within grace surfaces once");
            Equal(s5.Poll(D(2026, 12, 20, 15, 0)).Count, 0, "missed grace alert not repeated");
            ScheduleItem old = Item("太久以前", D(2026, 12, 20, 8, 0), RepeatKind.None, 0);
            AppData d5b = new AppData();
            d5b.Items.Add(old);
            Equal(new ReminderScheduler(d5b).Poll(D(2026, 12, 20, 14, 30)).Count, 0, "older than grace not popped");
            Equal(new ReminderScheduler(d5b).Poll(D(2026, 12, 20, 13, 59)).Count, 1, "just inside grace pops");

            // Recurring reminders
            AppData d6 = new AppData();
            ScheduleItem daily = Item("每日站会", D(2026, 12, 15, 9, 0), RepeatKind.Daily, 15);
            d6.Items.Add(daily);
            ReminderScheduler s6 = new ReminderScheduler(d6);
            Equal(s6.Poll(D(2026, 12, 20, 8, 44)).Count, 0, "daily not due yet");
            List<AlertInstance> rd = s6.Poll(D(2026, 12, 20, 8, 45));
            Equal(rd.Count, 1, "daily reminder due");
            Equal(rd.Count == 1 ? rd[0].Occurrence : DateTime.MinValue, D(2026, 12, 20, 9, 0), "daily occurrence today, not stale yesterday");
            Equal(s6.Poll(D(2026, 12, 20, 8, 46)).Count, 0, "daily alert not repeated");
            Equal(s6.Poll(D(2026, 12, 21, 8, 44)).Count, 0, "next day not early");
            List<AlertInstance> rd2 = s6.Poll(D(2026, 12, 21, 8, 45));
            Equal(rd2.Count, 1, "next day's occurrence alerts again");
            Equal(rd2.Count == 1 ? rd2[0].Occurrence : DateTime.MinValue, D(2026, 12, 21, 9, 0), "next day's occurrence date");
            // completing today's occurrence should not silence tomorrow
            s6.SetCompleted(daily.Id, D(2026, 12, 20, 9, 0).Ticks, true, D(2026, 12, 20, 9, 5));
            AppData d6check = d6;
            Check(ScheduleEngine.IsCompleted(d6check, daily, D(2026, 12, 20, 9, 0)), "today's recurring occurrence completed");
            Check(!ScheduleEngine.IsCompleted(d6check, daily, D(2026, 12, 21, 9, 0)), "tomorrow's recurring occurrence still open");
            Equal(new ReminderScheduler(d6).Poll(D(2026, 12, 21, 8, 45)).Count, 1, "tomorrow still alerts after restart");

            // 1-day-early reminder for tomorrow's event
            AppData d7 = new AppData();
            ScheduleItem tomorrow = Item("明天上午体检", D(2026, 12, 21, 9, 0), RepeatKind.None, 1440);
            d7.Items.Add(tomorrow);
            ReminderScheduler s7 = new ReminderScheduler(d7);
            Equal(s7.Poll(D(2026, 12, 20, 8, 59)).Count, 0, "day-before reminder not early");
            List<AlertInstance> early = s7.Poll(D(2026, 12, 20, 9, 0));
            Equal(early.Count, 1, "day-before reminder fires");
            Equal(early.Count == 1 ? early[0].Occurrence : DateTime.MinValue, D(2026, 12, 21, 9, 0), "day-before alert carries tomorrow occurrence");

            // Multiple alerts sorted by reminder time
            AppData d8 = new AppData();
            ScheduleItem late = Item("later", D(2026, 12, 20, 15, 15), RepeatKind.None, 15); // 15:00
            ScheduleItem earlyOne = Item("earlier", D(2026, 12, 20, 15, 0), RepeatKind.None, 15); // 14:45
            d8.Items.Add(late); d8.Items.Add(earlyOne);
            ReminderScheduler s8 = new ReminderScheduler(d8);
            List<AlertInstance> both = s8.Poll(D(2026, 12, 20, 15, 0));
            Check(both.Count == 2 && both[0].Item.Id == earlyOne.Id && both[1].Item.Id == late.Id, "two due alerts sorted by reminder time");
            // auto-save simulation should be independent and deterministic
            ReminderScheduler.GracePeriod = TimeSpan.FromHours(6);
        }

        private static void PersistenceTests()
        {
            Section("persistence, backup and import");
            string root = Path.Combine(Path.GetTempPath(), "WorkReminderTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                DataStore.Configure(root);
                AppData data = new AppData();
                ScheduleItem a = Item("带中文标题 & symbols <ok>", D(2026, 12, 20, 15, 30), RepeatKind.Weekly, 30);
                a.Notes = "第一行\n第二行 \"quoted\"";
                a.Category = "study";
                a.Important = true;
                data.Items.Add(a);
                data.Settings.DefaultReminderMinutes = 30;
                data.Settings.SoundEnabled = false;
            data.Settings.MinimizeToTrayOnClose = false;
            data.Settings.HomeTrackingTop = 3;
            data.Settings.OrbPositionSaved = true;
                data.Settings.OrbX = 2432;
                data.Settings.OrbY = 379;
                OccurrenceRecord r = ScheduleEngine.GetOrCreateRecord(data, a.Id, a.Start.Ticks);
                r.Completed = true;
                r.CompletedAtTicks = D(2026, 12, 20, 15, 31).Ticks;
                r.Muted = true;
                DataStore.Save(data);
                Check(File.Exists(DataStore.DataFile), "data.json created");
                string warning;
                AppData loaded = DataStore.Load(out warning);
                Check(warning == null, "clean load no warning");
                Equal(loaded.Items.Count, 1, "item count roundtrip");
                ScheduleItem b = loaded.Items[0];
                Equal(b.Title, a.Title, "unicode title roundtrip");
                Equal(b.Notes, a.Notes, "notes roundtrip");
                Equal(b.Start, D(2026, 12, 20, 15, 30), "local start roundtrip");
                Equal(b.Start.Kind, DateTimeKind.Unspecified, "start kind unspecified");
                Equal(b.Repeat, RepeatKind.Weekly, "enum roundtrip");
                Equal(b.ReminderMinutes, 30, "reminder roundtrip");
                Equal(b.Category, "study", "category roundtrip");
                Check(b.Important, "important roundtrip");
                Equal(b.Id, a.Id, "id roundtrip");
                Equal(loaded.Settings.DefaultReminderMinutes, 30, "settings reminder roundtrip");
                Check(!loaded.Settings.SoundEnabled, "sound setting roundtrip");
            Check(!loaded.Settings.MinimizeToTrayOnClose, "tray setting roundtrip");
            Equal(loaded.Settings.HomeTrackingTop, 3, "homepage tracking TOP setting roundtrip");
            Equal(new AppSettings().HomeTrackingTop, 5, "homepage tracking TOP defaults to five");
            Check(loaded.Settings.OrbPositionSaved && loaded.Settings.OrbX == 2432 && loaded.Settings.OrbY == 379, "floating orb position roundtrip");
                Equal(loaded.Records.Count, 1, "records roundtrip");
                Check(loaded.Records[0].Completed && loaded.Records[0].Muted && loaded.Records[0].OccurrenceTicks == a.Start.Ticks, "record fields roundtrip");

                // Second save rotates previous file to backup
                b.Title = "第二版标题";
                DataStore.Save(loaded);
                Check(File.Exists(DataStore.BackupFile), "previous version backup created");
                AppData v2 = DataStore.Load(out warning);
                Equal(v2.Items[0].Title, "第二版标题", "second version persisted");

                // Export / Import
                string export = Path.Combine(root, "备份.json");
                DataStore.Export(v2, export);
                AppData imported = DataStore.Import(export);
                Equal(imported.Items.Count, 1, "import count");
                Equal(imported.Items[0].Title, "第二版标题", "import title");
                bool rejected = false;
                try { DataStore.Import(DataStore.BackupFile); } catch { rejected = true; }
                Check(!rejected, "backup file is a valid import source");
                string junk = Path.Combine(root, "junk.json");
                File.WriteAllText(junk, "{ not valid json", Encoding.UTF8);
                bool badRejected = false;
                try { DataStore.Import(junk); } catch { badRejected = true; }
                Check(badRejected, "malformed backup rejected");
                string wrong = Path.Combine(root, "wrong.json");
                File.WriteAllText(wrong, "{\"hello\":1}", Encoding.UTF8);
                bool wrongRejected = false;
                try { DataStore.Import(wrong); } catch { wrongRejected = true; }
                Check(wrongRejected, "unrelated JSON rejected");
                string emptyList = Path.Combine(root, "emptybackup.json");
                AppData empty = new AppData();
                DataStore.Export(empty, emptyList);
                Equal(DataStore.Import(emptyList).Items.Count, 0, "valid empty backup imports");

                // Corrupt main file -> restore from automatic backup
                File.WriteAllText(DataStore.DataFile, "CORRUPTED!!!", Encoding.UTF8);
                AppData recovered = DataStore.Load(out warning);
                Check(!string.IsNullOrEmpty(warning), "recovery reports warning");
                Equal(recovered.Items.Count, 1, "recovered item count");
                Equal(recovered.Items[0].Title, "带中文标题 & symbols <ok>", "recovered previous valid backup");
                bool corruptKept = false;
                foreach (string f in Directory.GetFiles(root, "data.corrupt-*.json")) corruptKept = true;
                Check(corruptKept, "corrupt file kept aside");
                // Recovery must have been persisted immediately, without waiting for another edit.
                Check(File.Exists(DataStore.DataFile), "recovered data written back to primary file automatically");
                AppData after = DataStore.Load(out warning);
                Check(warning == null && after.Items.Count == 1 && after.Items[0].Title == "带中文标题 & symbols <ok>", "recovered data loads cleanly on the next launch");

                // Normalize invalid values gracefully
                string weird = Path.Combine(root, "weird.json");
                File.WriteAllText(weird, "{\"Version\":1,\"Items\":[{\"Id\":\"\",\"Title\":null,\"StartTicks\":1,\"Repeat\":99,\"ReminderMinutes\":1234,\"Category\":\"nope\"}],\"Records\":null,\"Settings\":null}", Encoding.UTF8);
                AppData w = DataStore.Import(weird);
                Check(w.Items.Count == 1 && w.Items[0].Category == "other" && w.Items[0].Repeat == RepeatKind.None && w.Items[0].ReminderMinutes == -1 && w.Settings != null && w.Records != null, "invalid fields normalized safely");
            }
            finally
            {
                DataStore.ResetForDefault();
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static void StorageLocationTests()
        {
            Section("first-run storage location");
            string oldRoot = Environment.GetEnvironmentVariable("WORKREMINDER_APPDATA_ROOT");
            string root = Path.Combine(Path.GetTempPath(), "WorkReminderLocationTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Environment.SetEnvironmentVariable("WORKREMINDER_APPDATA_ROOT", root);
                DataStore.ResetForDefault();
                string def = DataStore.DefaultDataDirectory;
                Equal(def, Path.Combine(root, "WorkReminder"), "default data directory lives under user app-data root");
                Check(!DataStore.HasExistingData(def), "fresh profile has no existing data");
                Check(DataStore.ReadSavedDataLocation() == null, "fresh profile has no saved location pointer");
                Equal(DataStore.ValidateDataDirectory(def), (string)null, "default folder is writable and valid");
                DataStore.Configure(def);
                DataStore.Save(new AppData());
                Check(DataStore.HasExistingData(def), "initialized profile recognized as existing");
                Check(DataStore.IsWorkReminderDataFile(DataStore.DataFile), "freshly saved data recognized as WorkReminder format");

                string custom = Path.Combine(root, "Custom Drive", "My Reminder Data");
                Equal(DataStore.ValidateDataDirectory(custom), (string)null, "custom folder can be created and validated");
                DataStore.Configure(custom);
                AppData mine = new AppData();
                mine.Items.Add(Item("放在自定义目录", D(2026, 12, 20, 18, 0), RepeatKind.None, 15));
                DataStore.Save(mine);
                DataStore.SaveDataLocation(custom);
                Equal(DataStore.ReadSavedDataLocation(), Path.GetFullPath(custom), "custom location pointer roundtrip");
                Check(File.Exists(Path.Combine(def, "data-location.txt")), "bootstrap pointer remains in default app-data folder");
                DataStore.ResetForDefault();
                Equal(DataStore.DataDirectory, def, "reset returns in-memory directory to default");

                string unrelated = Path.Combine(root, "Unrelated");
                Directory.CreateDirectory(unrelated);
                File.WriteAllText(Path.Combine(unrelated, "data.json"), "{\"Other\":true}", Encoding.UTF8);
                Check(DataStore.ValidateDataDirectory(unrelated) != null, "unrelated data.json is rejected to avoid overwriting");
                Check(!DataStore.IsWorkReminderDataFile(Path.Combine(unrelated, "data.json")), "unrelated JSON is not a WorkReminder data file");
            }
            finally
            {
                Environment.SetEnvironmentVariable("WORKREMINDER_APPDATA_ROOT", oldRoot);
                DataStore.ResetForDefault();
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static void OngoingTaskTests()
        {
            Section("ongoing tracking tasks");
            ScheduleItem ongoing = Item("长期用户调研", D(2026, 12, 19, 9, 0), RepeatKind.None, 15);
            ongoing.Ongoing = true;
            ongoing.Category = "study";
            Check(!ScheduleEngine.OccursOn(ongoing, D(2026, 12, 19)), "ongoing task never occurs on calendar");
            Check(!ScheduleEngine.OccursOn(ongoing, D(2026, 12, 20)), "ongoing task excluded from future dates");
            Equal(Next(ongoing, D(2026, 12, 18, 0, 0)), (DateTime?)null, "ongoing task has no next occurrence");
            Equal(ScheduleEngine.GetOccurrencesBetween(ongoing, D(2026, 12, 1), D(2027, 1, 1)).Count, 0, "ongoing task range query empty");

            AppData data = new AppData();
            ScheduleItem timed = Item("今日例会", D(2026, 12, 20, 15, 0), RepeatKind.None, 15);
            data.Items.Add(timed);
            data.Items.Add(ongoing);
            Check(ScheduleEngine.GetOccurrencesOnDate(data, D(2026, 12, 19)).Count == 0, "ongoing task absent from daily agenda");
            Check(ScheduleEngine.GetUpcomingInstances(data, D(2026, 12, 1), D(2027, 1, 1)).Count == 1, "ongoing task absent from upcoming instances");
            Check(ScheduleEngine.GetPreviousOverdue(data, D(2026, 12, 20)).Count == 0, "ongoing task never becomes overdue");
            OccurrenceView nxt = ScheduleEngine.GetNextUpcoming(data, D(2026, 12, 20, 14, 0));
            Check(nxt != null && nxt.Item.Id == timed.Id, "next upcoming ignores ongoing task");

            // Even if stale reminder metadata is present, the scheduler must never alert for it.
            ReminderScheduler scheduler = new ReminderScheduler(data);
            Check(scheduler.Poll(D(2026, 12, 19, 8, 45)).Count == 0, "scheduler ignores ongoing task at its old start time");
            Check(scheduler.Poll(D(2026, 12, 19, 9, 0)).Count == 0, "scheduler never fires for ongoing task");

            OccurrenceRecord stale = ScheduleEngine.GetOrCreateRecord(data, ongoing.Id, ongoing.Start.Ticks);
            stale.Completed = true;
            ScheduleEngine.PruneRecords(data, ongoing);
            Check(ScheduleEngine.FindRecord(data, ongoing.Id, ongoing.Start.Ticks) == null, "pruning an ongoing task removes stale occurrence records");

            // Persistence and journal round-trip in an isolated profile.
            string root = Path.Combine(Path.GetTempPath(), "WorkReminderOngoingTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                DataStore.Configure(root);
                ongoing.TrackingProgress = 40;
                ongoing.TrackingUpdatedAtTicks = D(2026, 12, 20, 16, 30).Ticks;
                ongoing.Important = true;
                ongoing.Urgent = true;
                ongoing.TrackingOrder = 7;
                TrackingUpdate u1 = new TrackingUpdate();
                u1.Progress = 20; u1.Note = "完成资料收集"; u1.UpdatedAtTicks = D(2026, 12, 20, 10, 0).Ticks;
                TrackingUpdate u2 = new TrackingUpdate();
                u2.Progress = 40; u2.Note = "整理访谈提纲\n准备第二轮沟通"; u2.UpdatedAtTicks = ongoing.TrackingUpdatedAtTicks;
                ongoing.TrackingUpdates.Add(u1);
                ongoing.TrackingUpdates.Add(u2);
                AppData save = new AppData();
                save.Items.Add(ongoing);
                DataStore.Save(save);
                string warning;
                AppData loaded = DataStore.Load(out warning);
                Check(warning == null && loaded.Items.Count == 1, "ongoing profile loads cleanly");
                ScheduleItem got = loaded.Items[0];
                Check(got.Ongoing, "ongoing flag roundtrip");
                Equal(got.TrackingProgress, 40, "tracking progress roundtrip");
                Equal(got.Urgent, true, "urgency quadrant axis roundtrip");
                Equal(got.TrackingOrder, 7, "manual tracking priority order roundtrip");
                Equal((int)TrackingPriority.Of(got), (int)TrackingQuadrant.Q1, "important plus urgent maps to quadrant one");
                Equal(got.TrackingUpdatedAtTicks, ongoing.TrackingUpdatedAtTicks, "tracking updated timestamp roundtrip");
                Equal(got.TrackingUpdates.Count, 2, "tracking journal count roundtrip");
                Equal(got.TrackingUpdates[0].Note, "完成资料收集", "first progress note roundtrip");
                Equal(got.TrackingUpdates[1].Progress, 40, "progress journal percentage roundtrip");
                Equal(got.TrackingUpdates[1].Note, "整理访谈提纲\n准备第二轮沟通", "multiline progress note roundtrip");
                Check(got.Repeat == RepeatKind.None && got.ReminderMinutes == -1, "ongoing task normalized without recurrence or alarm");

                // Import a deliberately out-of-range profile; normalization makes it safe.
                string odd = Path.Combine(root, "odd.json");
                File.WriteAllText(odd, "{\"Version\":1,\"Items\":[{\"Id\":\"track1\",\"Title\":\"异常数据\",\"StartTicks\":" + ongoing.Start.Ticks + ",\"Ongoing\":true,\"TrackingProgress\":180,\"TrackingUpdates\":[{\"Progress\":-9,\"Note\":\"修正\",\"UpdatedAtTicks\":" + D(2026, 12, 20, 12, 0).Ticks + "}]}],\"Settings\":{},\"Records\":[]}", Encoding.UTF8);
                AppData oddLoaded = DataStore.Import(odd);
                Check(oddLoaded.Items[0].TrackingProgress == 100 && oddLoaded.Items[0].TrackingUpdates[0].Progress == 0, "invalid tracking progress clamped");
                Check(oddLoaded.Items[0].Repeat == RepeatKind.None && oddLoaded.Items[0].ReminderMinutes == -1, "imported ongoing task forced non-alerting");
                Check(!oddLoaded.Items[0].Urgent && oddLoaded.Items[0].TrackingOrder == 0, "legacy ongoing task defaults to urgent false and fallback order");
                Equal(oddLoaded.Settings.HomeTrackingTop, 5, "missing homepage TOP setting normalizes to five");
            }
            finally
            {
                DataStore.ResetForDefault();
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static void TrackingReorderTests()
        {
            Section("tracking reorder");

            // A press on the card body only becomes a drag after deliberate vertical travel.
            Check(!TrackingReorder.CrossedDragThreshold(100, 104), "4px vertical travel does not start drag");
            Check(TrackingReorder.CrossedDragThreshold(100, 105), "5px downward travel starts drag");
            Check(!TrackingReorder.CrossedDragThreshold(100, 96), "4px upward travel does not start drag");
            Check(TrackingReorder.CrossedDragThreshold(100, 95), "5px upward travel starts drag");
            Check(TrackingReorder.CrossedDragThreshold(100, 60), "large upward travel starts drag");
            Check(TrackingReorder.CrossedDragThreshold(100, 160), "large downward travel starts drag");

            Equal(TrackingReorder.TargetIndex(138, 138, 0, 122, 12, 5), 0, "pointer on first row targets index zero");
            Equal(TrackingReorder.TargetIndex(138 + 122, 138, 0, 122, 12, 5), 0, "gap after a row still belongs to that row");
            Equal(TrackingReorder.TargetIndex(138 + 134, 138, 0, 122, 12, 5), 1, "next row start targets index one");
            Equal(TrackingReorder.TargetIndex(138 + 134 * 4, 138, 0, 122, 12, 5), 4, "fifth row targets last active index");
            Equal(TrackingReorder.TargetIndex(138 + 134 * 20, 138, 0, 122, 12, 5), 4, "pointer below list clamps to last active row");
            Equal(TrackingReorder.TargetIndex(20, 138, 0, 122, 12, 5), 0, "pointer above list clamps to first active row");
            Equal(TrackingReorder.TargetIndex(172, 138, 100, 122, 12, 5), 1, "scrolled board accounts for scroll offset");
            Equal(TrackingReorder.TargetIndex(138 + 134 * 2, 138, 100, 122, 12, 5), 2, "scrolled board maps lower row correctly");
            Equal(TrackingReorder.TargetIndex(300, 138, 0, 122, 12, 0), -1, "empty active list has no drop target");

            List<string> ids = new List<string> { "a", "b", "c", "d", "e" };
            Equal(string.Join(",", TrackingReorder.MoveId(ids, 0, 2).ToArray()), "b,c,a,d,e", "drag top task down two positions");
            Equal(string.Join(",", TrackingReorder.MoveId(ids, 2, 0).ToArray()), "c,a,b,d,e", "drag third task to top");
            Equal(string.Join(",", TrackingReorder.MoveId(ids, 4, 1).ToArray()), "a,e,b,c,d", "drag last task to second position");
            Equal(string.Join(",", TrackingReorder.MoveId(ids, 3, 4).ToArray()), "a,b,c,e,d", "drag task down one adjacent position");
            Equal(string.Join(",", TrackingReorder.MoveId(ids, 1, 1).ToArray()), "a,b,c,d,e", "dropping on source index keeps order");
            Equal(string.Join(",", TrackingReorder.MoveId(ids, 0, 99).ToArray()), "b,c,d,e,a", "over-range target clamps to bottom");
            Equal(string.Join(",", TrackingReorder.MoveId(ids, -1, 2).ToArray()), "a,b,c,d,e", "invalid source index is ignored");
            Equal(string.Join(",", TrackingReorder.MoveId(ids, 0, 2).ToArray()), "b,c,a,d,e", "move returns a new ordered list");
            Equal(string.Join(",", ids.ToArray()), "a,b,c,d,e", "move does not mutate the input id list");
            Check(TrackingReorder.MoveId(null, 0, 1).Count == 0, "null id list is handled");

            ScheduleItem a = Ongoing("a", 0, 10);
            ScheduleItem b = Ongoing("b", 1, 20);
            ScheduleItem c = Ongoing("c", 2, 30);
            ScheduleItem done = Ongoing("done", 9, 100);
            ScheduleItem f = Ongoing("f", 3, 40);
            ScheduleItem timed = Item("timed", D(2026, 12, 20, 15, 0), RepeatKind.None, 15);
            timed.TrackingOrder = 7;
            AppData board = new AppData();
            board.Items.AddRange(new ScheduleItem[] { a, b, c, done, f, timed });
            bool changed = TrackingReorder.AssignOrders(board, new List<string> { "c", "a", "b" });
            Check(changed, "changed order reports persisted modification");
            Equal(c.TrackingOrder, 0, "first listed task receives order zero");
            Equal(a.TrackingOrder, 1, "second listed task receives order one");
            Equal(b.TrackingOrder, 2, "third listed task receives order two");
            Equal(f.TrackingOrder, 3, "unlisted active task is appended after listed tasks");
            Equal(done.TrackingOrder, 9, "completed task order is untouched by active reorder");
            Equal(timed.TrackingOrder, 7, "scheduled task order is untouched by active reorder");
            Check(!TrackingReorder.AssignOrders(board, new List<string> { "c", "a", "b", "f" }), "same order returns no change");
            Check(!TrackingReorder.AssignOrders(board, new List<string> { "c", "c", "a", "b", "f" }), "duplicate ids are ignored");
            Check(!TrackingReorder.AssignOrders(board, new List<string>()), "empty order list does not modify tasks");
            Check(!TrackingReorder.AssignOrders(null, new List<string> { "a" }), "null data is handled safely");

            ScheduleItem x = Ongoing("x", 8, 10);
            ScheduleItem y = Ongoing("y", 7, 10);
            ScheduleItem z = Ongoing("z", 9, 10);
            AppData partialBoard = new AppData();
            partialBoard.Items.AddRange(new ScheduleItem[] { x, y, z });
            Check(TrackingReorder.AssignOrders(partialBoard, new List<string> { "y" }), "partial id list still reorders");
            Equal(y.TrackingOrder, 0, "listed task in partial list moves to zero");
            Equal(x.TrackingOrder, 1, "first unlisted task follows at one");
            Equal(z.TrackingOrder, 2, "second unlisted task follows at two");

            AppData fresh = new AppData();
            Equal(TrackingReorder.NextOrderForNew(fresh), 0, "first new tracking task gets starting order zero");
            ScheduleItem first = Ongoing("first", 0, 10);
            ScheduleItem second = Ongoing("second", 1, 10);
            ScheduleItem oldDone = Ongoing("oldDone", -50, 100);
            ScheduleItem oldTimed = Item("oldTimed", D(2026, 12, 20, 15, 0), RepeatKind.None, 15);
            oldTimed.TrackingOrder = -99;
            fresh.Items.AddRange(new ScheduleItem[] { first, second, oldDone, oldTimed });
            Equal(TrackingReorder.NextOrderForNew(fresh), -1, "new or reopened task goes before current top active task");
            first.TrackingOrder = int.MinValue;
            Equal(TrackingReorder.NextOrderForNew(fresh), int.MinValue, "order arithmetic saturates at int minimum");
            Equal(TrackingReorder.NextOrderForNew(null), 0, "null data has safe starting order");
        }

        private static ScheduleItem Ongoing(string title, int order, int progress)
        {
            ScheduleItem item = new ScheduleItem();
            item.Title = title;
            item.Id = title;
            item.Ongoing = true;
            item.Start = D(2026, 12, 20, 9, 0);
            item.TrackingOrder = order;
            item.TrackingProgress = progress;
            item.TrackingUpdatedAtTicks = D(2026, 12, 20, 9, 0).Ticks;
            return item;
        }
    }
}
