using System;
using System.Collections.Generic;

namespace UniversalBrightnessSlider
{
    /// <summary>Every text the user can see, in one place.</summary>
    internal static class Texts
    {
        private static readonly Dictionary<string, string> Table = new Dictionary<string, string>();

        static Texts()
        {
            // tray menu
            Add("menu_link", "One slider for all monitors");
            Add("menu_rescan", "Detect monitors");
            Add("menu_settings", "Settings…");
            Add("menu_autostart", "Run at Windows startup");
            Add("menu_log", "Open log");
            Add("menu_about", "About");
            Add("menu_exit", "Exit");

            // flyout
            Add("all_monitors", "All monitors");
            Add("builtin", "Built-in display");
            Add("monitor", "Monitor");
            Add("scanning", "Detecting monitors…");
            Add("no_monitors", "No monitor with brightness control found.");
            Add("no_ddc", "DDC/CI is off or unsupported");
            Add("link_short", "One slider for all");
            Add("settings_short", "Settings");

            // settings window
            Add("grp_general", "General");
            Add("grp_hotkeys", "Keyboard shortcuts");
            Add("opt_traywheel", "Mouse wheel over the tray icon changes brightness");
            Add("opt_osd", "Show the sliders when brightness is changed by a shortcut or the wheel");
            Add("wheel_step", "Mouse wheel step:");
            Add("hotkey_step", "Shortcut step:");
            Add("hk_up_all", "Brightness up (all monitors)");
            Add("hk_down_all", "Brightness down (all monitors)");
            Add("hk_preset", "Set all monitors to");
            Add("hk_up_one", "{0}: brightness up");
            Add("hk_down_one", "{0}: brightness down");
            Add("hk_hint", "Click a box and press a key combination. Backspace clears it.");
            Add("hk_none", "(none)");
            Add("hk_need_mod", "Add Ctrl or Alt");
            Add("hk_duplicate", "The same shortcut is assigned more than once.");
            Add("hk_failed", "These shortcuts could not be registered. Windows or another application probably uses them already:");
            Add("ok", "OK");
            Add("cancel", "Cancel");

            // messages
            Add("first_run", "{0} runs here in the notification area. Click the icon for the sliders, right-click it for settings.");
            Add("about", "{0} {1}\n\nMonitor brightness from the notification area, for Windows 10 and 11.\nExternal monitors are controlled over DDC/CI, laptop displays over WMI.");
        }

        private static void Add(string key, string text)
        {
            Table[key] = text;
        }

        public static string T(string key)
        {
            string text;
            return Table.TryGetValue(key, out text) ? text : key;
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }
    }
}
