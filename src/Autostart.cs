using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace UniversalBrightnessSlider
{
    /// <summary>"Run at Windows startup" through the per-user Run key. No administrator rights needed.</summary>
    internal static class Autostart
    {
        private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

        private static string Command()
        {
            return "\"" + Application.ExecutablePath + "\" --autostart";
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    string v = key.GetValue(Program.AppId) as string;
                    return !string.IsNullOrEmpty(v);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Autostart.IsEnabled", ex);
                return false;
            }
        }

        public static void Set(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null)
                    {
                        return;
                    }
                    if (enabled)
                    {
                        key.SetValue(Program.AppId, Command(), RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(Program.AppId, false);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Autostart.Set", ex);
            }
        }

        /// <summary>Keeps the stored path correct after the program file was moved.</summary>
        public static void RefreshPath()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null)
                    {
                        return;
                    }
                    string v = key.GetValue(Program.AppId) as string;
                    if (string.IsNullOrEmpty(v) || string.Equals(v, Command(), StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }
                Set(true);
            }
            catch (Exception ex)
            {
                Log.Error("Autostart.RefreshPath", ex);
            }
        }
    }
}
