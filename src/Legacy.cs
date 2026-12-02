using System;
using System.IO;
using Microsoft.Win32;

namespace UniversalBrightnessSlider
{
    /// <summary>
    /// The first test build was called "Jasko". This carries its settings and its startup entry
    /// over once, so that the old program does not keep starting next to the new one.
    /// The file can be deleted when no computer has run that build.
    /// </summary>
    internal static class Legacy
    {
        private const string OldName = "Jasko";
        private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

        public static void Migrate(string newDataDir)
        {
            try
            {
                string oldFile = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), OldName), "settings.ini");
                string newFile = Path.Combine(newDataDir, "settings.ini");
                if (File.Exists(oldFile) && !File.Exists(newFile))
                {
                    Directory.CreateDirectory(newDataDir);
                    File.Copy(oldFile, newFile);
                }
            }
            catch (Exception)
            {
            }

            try
            {
                bool hadEntry = false;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key != null && key.GetValue(OldName) != null)
                    {
                        key.DeleteValue(OldName, false);
                        hadEntry = true;
                    }
                }
                if (hadEntry)
                {
                    Autostart.Set(true);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
