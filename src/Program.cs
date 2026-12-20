using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace WorkReminder
{
    internal static class Program
    {
        public const string Version = "1.3.1";
        public static string CustomDataDirectory;
        public static readonly uint ShowMainMessage = Native.RegisterWindowMessage("WorkReminder.ShowMainWindow");

        [STAThread]
        public static int Main(string[] args)
        {
            string dataDir = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--data-dir" && i + 1 < args.Length)
                {
                    dataDir = args[i + 1];
                    i++;
                }
                else if (args[i].StartsWith("--data-dir=", StringComparison.OrdinalIgnoreCase))
                {
                    dataDir = args[i].Substring("--data-dir=".Length);
                }
            }
            if (!string.IsNullOrWhiteSpace(dataDir))
            {
                try
                {
                    DataStore.Configure(dataDir);
                    CustomDataDirectory = DataStore.DataDirectory;
                }
                catch
                {
                    dataDir = null;
                }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\WorkReminder.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    IntPtr existing = Native.FindWindow(null, "工作提醒");
                    if (existing != IntPtr.Zero)
                    {
                        // Ask the running instance to restore itself, whether it is minimized, hidden in
                        // the tray, or currently folded into the floating orb.
                        bool posted = Native.PostMessage(existing, ShowMainMessage, IntPtr.Zero, IntPtr.Zero);
                        if (!posted)
                        {
                            if (Native.IsIconic(existing)) Native.ShowWindow(existing, Native.SW_RESTORE);
                            else Native.ShowWindow(existing, Native.SW_SHOW);
                            Native.SetForegroundWindow(existing);
                        }
                    }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    ReportFatal(e.Exception);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    ReportFatal(e.ExceptionObject as Exception);
                };
                try
                {
                    Application.Run(new MainForm());
                }
                catch (Exception ex)
                {
                    ReportFatal(ex);
                }
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        private static void ReportFatal(Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(DataStore.DataDirectory);
                File.AppendAllText(Path.Combine(DataStore.DataDirectory, "error.log"), DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
            }
            catch { }
            try
            {
                MessageBox.Show("工作提醒遇到了一点问题，已记录错误日志。\n\n" + ex.Message, "工作提醒", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}
