using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace WorkReminder
{
    /// <summary>Local JSON persistence with an automatic previous-version backup.</summary>
    public static class DataStore
    {
        private static string _dataDirectory;
        private static readonly JavaScriptSerializer Serializer = CreateSerializer();

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            s.RecursionLimit = 100;
            return s;
        }

        public static string DataDirectory
        {
            get
            {
                if (string.IsNullOrEmpty(_dataDirectory))
                {
                    _dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WorkReminder");
                }
                return _dataDirectory;
            }
        }

        public static string DataFile { get { return Path.Combine(DataDirectory, "data.json"); } }
        public static string BackupFile { get { return Path.Combine(DataDirectory, "data.bak.json"); } }

        /// <summary>Use a custom data directory (command-line profile, portable mode or tests).</summary>
        public static void Configure(string directory)
        {
            if (!string.IsNullOrWhiteSpace(directory))
            {
                _dataDirectory = Path.GetFullPath(directory.Trim().Trim('"'));
            }
        }

        public static void ResetForDefault()
        {
            _dataDirectory = null;
        }

        public static AppData Load(out string warning)
        {
            warning = null;
            Directory.CreateDirectory(DataDirectory);
            if (!File.Exists(DataFile))
            {
                return new AppData();
            }
            try
            {
                AppData data = ParseFile(DataFile);
                return Normalize(data);
            }
            catch (Exception ex)
            {
                // Try the automatic previous-version backup before giving up.
                if (File.Exists(BackupFile))
                {
                    try
                    {
                        AppData backup = Normalize(ParseFile(BackupFile));
                        string corruptPath = Path.Combine(DataDirectory, "data.corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                        try { File.Move(DataFile, corruptPath); } catch { }
                        // Persist the recovered copy right away, otherwise closing without further edits
                        // would leave the primary data file missing on the next launch.
                        try { Save(backup); } catch { }
                        warning = "主数据文件无法读取，已自动从上次备份恢复。（" + ex.Message + "）";
                        return backup;
                    }
                    catch { }
                }
                string aside = Path.Combine(DataDirectory, "data.corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                try { File.Move(DataFile, aside); } catch { }
                warning = "数据文件已损坏，已保留原文件并创建了新的数据文件。";
                return new AppData();
            }
        }

        private static AppData ParseFile(string path)
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("数据文件为空");
            return Serializer.Deserialize<AppData>(json);
        }

        public static AppData Normalize(AppData data)
        {
            if (data == null) data = new AppData();
            if (data.Version <= 0) data.Version = 1;
            if (data.Items == null) data.Items = new List<ScheduleItem>();
            if (data.Records == null) data.Records = new List<OccurrenceRecord>();
            if (data.Settings == null) data.Settings = new AppSettings();
            AppSettings defaults = new AppSettings();
            if (Array.IndexOf(Catalog.ReminderValues, data.Settings.DefaultReminderMinutes) < 0)
            {
                data.Settings.DefaultReminderMinutes = defaults.DefaultReminderMinutes;
            }
            if (data.Settings.HomeTrackingTop < 1 || data.Settings.HomeTrackingTop > 8)
            {
                // Missing from older profiles (0) or out of range: use the calm default TOP 5.
                data.Settings.HomeTrackingTop = defaults.HomeTrackingTop;
            }
            DateTime now = DateTime.Now;
            HashSet<string> seen = new HashSet<string>();
            for (int i = data.Items.Count - 1; i >= 0; i--)
            {
                ScheduleItem item = data.Items[i];
                if (item == null) { data.Items.RemoveAt(i); continue; }
                if (item.StartTicks <= 0 || item.StartTicks > DateTime.MaxValue.Ticks) { data.Items.RemoveAt(i); continue; }
                if (string.IsNullOrEmpty(item.Id) || seen.Contains(item.Id)) { item.Id = Guid.NewGuid().ToString("N"); }
                seen.Add(item.Id);
                if (item.Title == null) item.Title = "";
                if (item.Title.Length > 160) item.Title = item.Title.Substring(0, 160);
                if (item.Notes == null) item.Notes = "";
                if (item.Notes.Length > 4000) item.Notes = item.Notes.Substring(0, 4000);
                if (item.TrackingUpdates == null) item.TrackingUpdates = new List<TrackingUpdate>();
                if (item.TrackingProgress < 0) item.TrackingProgress = 0;
                if (item.TrackingProgress > 100) item.TrackingProgress = 100;
                for (int u = item.TrackingUpdates.Count - 1; u >= 0; u--)
                {
                    TrackingUpdate upd = item.TrackingUpdates[u];
                    if (upd == null || upd.UpdatedAtTicks <= 0 || upd.UpdatedAtTicks > DateTime.MaxValue.Ticks)
                    {
                        item.TrackingUpdates.RemoveAt(u);
                        continue;
                    }
                    if (upd.Note == null) upd.Note = "";
                    if (upd.Note.Length > 1000) upd.Note = upd.Note.Substring(0, 1000);
                    if (upd.Progress < 0) upd.Progress = 0;
                    if (upd.Progress > 100) upd.Progress = 100;
                }
                if (item.TrackingUpdates.Count > 500)
                {
                    item.TrackingUpdates.RemoveRange(0, item.TrackingUpdates.Count - 500);
                }
                if (item.Ongoing)
                {
                    // Ongoing tasks have no fixed time, recurrence or alarm.
                    item.Repeat = RepeatKind.None;
                    item.ReminderMinutes = -1;
                    if (item.TrackingUpdatedAtTicks <= 0 || item.TrackingUpdatedAtTicks > DateTime.MaxValue.Ticks)
                    {
                        item.TrackingUpdatedAtTicks = (item.UpdatedAtTicks > 0 && item.UpdatedAtTicks <= DateTime.MaxValue.Ticks) ? item.UpdatedAtTicks : now.Ticks;
                    }
                }
                else
                {
                    item.TrackingProgress = 0;
                    item.TrackingUpdatedAtTicks = 0;
                    item.TrackingUpdates.Clear();
                    item.Urgent = false;
                    item.TrackingOrder = 0;
                }
                if (!Enum.IsDefined(typeof(RepeatKind), item.Repeat)) item.Repeat = RepeatKind.None;
                if (Array.IndexOf(Catalog.ReminderValues, item.ReminderMinutes) < 0) item.ReminderMinutes = -1;
                bool known = false;
                for (int c = 0; c < Catalog.Categories.Length; c++)
                {
                    if (Catalog.Categories[c].Key == item.Category) { known = true; break; }
                }
                if (!known) item.Category = "other";
                if (item.CreatedAtTicks <= 0) item.CreatedAtTicks = now.Ticks;
                if (item.UpdatedAtTicks <= 0) item.UpdatedAtTicks = item.CreatedAtTicks;
            }
            for (int i = data.Records.Count - 1; i >= 0; i--)
            {
                OccurrenceRecord r = data.Records[i];
                if (r == null || string.IsNullOrEmpty(r.ItemId) || r.OccurrenceTicks <= 0 || r.OccurrenceTicks > DateTime.MaxValue.Ticks)
                {
                    data.Records.RemoveAt(i);
                }
            }
            return data;
        }

        /// <summary>Atomically persist data. Keeps the previous valid file as data.bak.json.</summary>
        public static void Save(AppData data)
        {
            if (data == null) throw new ArgumentNullException("data");
            Directory.CreateDirectory(DataDirectory);
            string json = Serializer.Serialize(data);
            string temp = Path.Combine(DataDirectory, "data.tmp-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            try
            {
                if (File.Exists(DataFile))
                {
                    // File.Replace keeps a backup of the file being replaced.
                    File.Replace(temp, DataFile, BackupFile, true);
                }
                else
                {
                    File.Move(temp, DataFile);
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }

        public static void Export(AppData data, string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("请选择保存位置");
            string json = Serializer.Serialize(data);
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }

        public static AppData Import(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("请选择备份文件");
            FileInfo info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("找不到备份文件");
            if (info.Length > 20 * 1024 * 1024) throw new InvalidDataException("备份文件过大，无法导入");
            string json = File.ReadAllText(path, Encoding.UTF8);
            Dictionary<string, object> raw = Serializer.Deserialize<Dictionary<string, object>>(json);
            if (raw == null || !raw.ContainsKey("Items") || !raw.ContainsKey("Version"))
            {
                throw new InvalidDataException("这不是有效的工作提醒备份文件");
            }
            AppData data = Serializer.Deserialize<AppData>(json);
            if (data == null) throw new InvalidDataException("备份文件内容为空");
            return Normalize(data);
        }
    }
}
