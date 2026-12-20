using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WorkReminder
{
    /// <summary>Per-user Windows startup registration (HKCU Run); never requires administrator rights.</summary>
    public static class StartupManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "WorkReminder";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null) return false;
                    string value = key.GetValue(ValueName) as string;
                    return !string.IsNullOrWhiteSpace(value);
                }
            }
            catch { return false; }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (key == null) throw new InvalidOperationException("无法打开当前用户的启动项注册表");
                if (enabled)
                {
                    string exe = Application.ExecutablePath;
                    string args = "";
                    // Preserve the active profile directory when the user runs the app with a custom data profile.
                    if (!string.IsNullOrEmpty(Program.CustomDataDirectory))
                    {
                        args = " --data-dir \"" + Program.CustomDataDirectory + "\"";
                    }
                    key.SetValue(ValueName, "\"" + exe + "\"" + args, RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
