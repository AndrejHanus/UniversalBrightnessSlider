using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace UniversalBrightnessSlider
{
    /// <summary>User settings, stored as plain "key=value" lines in settings.ini.</summary>
    internal sealed class Settings
    {
        public const string AllTarget = "*";

        public bool Linked;
        public bool TrayWheel = true;
        public bool ShowOsd = true;
        public int WheelStep = 5;
        public int HotkeyStep = 5;
        public int Preset1 = 20;
        public int Preset2 = 100;
        public int DdcDelayMs = 50;
        public bool FirstRunDone;

        /// <summary>Key is "action|target": action = up, down, preset1, preset2; target = "*" or a monitor id.</summary>
        public readonly Dictionary<string, Hotkey> Hotkeys = new Dictionary<string, Hotkey>(StringComparer.OrdinalIgnoreCase);

        private string file;

        public static string HotkeyName(string action, string target)
        {
            return action + "|" + target;
        }

        public Hotkey GetHotkey(string name)
        {
            Hotkey hk;
            if (Hotkeys.TryGetValue(name, out hk))
            {
                return hk;
            }
            return new Hotkey(0, System.Windows.Forms.Keys.None);
        }

        public void SetHotkey(string name, Hotkey hk)
        {
            if (hk.IsEmpty)
            {
                Hotkeys.Remove(name);
            }
            else
            {
                Hotkeys[name] = hk;
            }
        }

        public static Settings Load(string dir)
        {
            Settings s = new Settings();
            s.file = Path.Combine(dir, "settings.ini");
            try
            {
                if (!File.Exists(s.file))
                {
                    return s;
                }
                foreach (string raw in File.ReadAllLines(s.file, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                    {
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    s.Read(key, val);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Settings.Load", ex);
            }
            s.WheelStep = Clamp(s.WheelStep, 1, 25);
            s.HotkeyStep = Clamp(s.HotkeyStep, 1, 25);
            s.Preset1 = Clamp(s.Preset1, 0, 100);
            s.Preset2 = Clamp(s.Preset2, 0, 100);
            s.DdcDelayMs = Clamp(s.DdcDelayMs, 0, 500);
            return s;
        }

        private void Read(string key, string val)
        {
            const string hotkeyPrefix = "hotkey.";
            if (key.StartsWith(hotkeyPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = key.Substring(hotkeyPrefix.Length);
                int dot = rest.IndexOf('.');
                if (dot > 0 && dot < rest.Length - 1)
                {
                    string name = HotkeyName(rest.Substring(0, dot).ToLowerInvariant(), rest.Substring(dot + 1));
                    Hotkey hk = Hotkey.Parse(val);
                    if (!hk.IsEmpty)
                    {
                        Hotkeys[name] = hk;
                    }
                }
                return;
            }
            switch (key.ToLowerInvariant())
            {
                case "linked": Linked = ToBool(val, Linked); break;
                case "traywheel": TrayWheel = ToBool(val, TrayWheel); break;
                case "showosd": ShowOsd = ToBool(val, ShowOsd); break;
                case "wheelstep": WheelStep = ToInt(val, WheelStep); break;
                case "hotkeystep": HotkeyStep = ToInt(val, HotkeyStep); break;
                case "preset1": Preset1 = ToInt(val, Preset1); break;
                case "preset2": Preset2 = ToInt(val, Preset2); break;
                case "ddcdelayms": DdcDelayMs = ToInt(val, DdcDelayMs); break;
                case "firstrundone": FirstRunDone = ToBool(val, FirstRunDone); break;
            }
        }

        public void Save()
        {
            if (file == null)
            {
                return;
            }
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# " + Program.AppName + " settings. Edit only while the application is not running.");
                sb.AppendLine("linked=" + (Linked ? "1" : "0"));
                sb.AppendLine("traywheel=" + (TrayWheel ? "1" : "0"));
                sb.AppendLine("showosd=" + (ShowOsd ? "1" : "0"));
                sb.AppendLine("wheelstep=" + WheelStep.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("hotkeystep=" + HotkeyStep.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("preset1=" + Preset1.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("preset2=" + Preset2.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("# Pause after each DDC/CI command in milliseconds. Raise it if a monitor skips changes.");
                sb.AppendLine("ddcdelayms=" + DdcDelayMs.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("firstrundone=" + (FirstRunDone ? "1" : "0"));
                foreach (KeyValuePair<string, Hotkey> kv in Hotkeys)
                {
                    if (kv.Value.IsEmpty)
                    {
                        continue;
                    }
                    int bar = kv.Key.IndexOf('|');
                    if (bar <= 0)
                    {
                        continue;
                    }
                    sb.AppendLine("hotkey." + kv.Key.Substring(0, bar) + "." + kv.Key.Substring(bar + 1) + "=" + kv.Value.ToString());
                }
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
                File.Move(tmp, file);
            }
            catch (Exception ex)
            {
                Log.Error("Settings.Save", ex);
            }
        }

        private static bool ToBool(string v, bool fallback)
        {
            string s = v.ToLowerInvariant();
            if (s == "1" || s == "true" || s == "yes") return true;
            if (s == "0" || s == "false" || s == "no") return false;
            return fallback;
        }

        private static int ToInt(string v, int fallback)
        {
            int n;
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : fallback;
        }

        public static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }
    }
}
