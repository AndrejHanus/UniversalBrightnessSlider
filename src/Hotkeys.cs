using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

namespace UniversalBrightnessSlider
{
    /// <summary>A key combination: modifier flags (Native.MOD_*) plus one key.</summary>
    internal struct Hotkey
    {
        public int Mods;
        public Keys Key;

        public Hotkey(int mods, Keys key)
        {
            Mods = mods;
            Key = key;
        }

        public bool IsEmpty
        {
            get { return Key == Keys.None; }
        }

        public bool Same(Hotkey other)
        {
            return Mods == other.Mods && Key == other.Key;
        }

        /// <summary>Storage form, e.g. "Ctrl+Alt+Up". Empty string when not set.</summary>
        public override string ToString()
        {
            return IsEmpty ? "" : Prefix() + Key.ToString();
        }

        /// <summary>Readable form for the settings window.</summary>
        public string Display()
        {
            return IsEmpty ? "" : Prefix() + KeyName(Key);
        }

        private string Prefix()
        {
            StringBuilder sb = new StringBuilder();
            if ((Mods & Native.MOD_CONTROL) != 0) sb.Append("Ctrl+");
            if ((Mods & Native.MOD_ALT) != 0) sb.Append("Alt+");
            if ((Mods & Native.MOD_SHIFT) != 0) sb.Append("Shift+");
            if ((Mods & Native.MOD_WIN) != 0) sb.Append("Win+");
            return sb.ToString();
        }

        public static Hotkey Parse(string text)
        {
            Hotkey empty = new Hotkey(0, Keys.None);
            if (string.IsNullOrEmpty(text))
            {
                return empty;
            }
            string[] parts = text.Trim().Split('+');
            int mods = 0;
            Keys key = Keys.None;
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0)
                {
                    continue;
                }
                string low = p.ToLowerInvariant();
                if (low == "ctrl" || low == "control") mods |= Native.MOD_CONTROL;
                else if (low == "alt") mods |= Native.MOD_ALT;
                else if (low == "shift") mods |= Native.MOD_SHIFT;
                else if (low == "win") mods |= Native.MOD_WIN;
                else
                {
                    try
                    {
                        key = (Keys)Enum.Parse(typeof(Keys), p, true);
                    }
                    catch (Exception)
                    {
                        return empty;
                    }
                }
            }
            if (key == Keys.None || (key & Keys.Modifiers) != 0)
            {
                return empty;
            }
            return new Hotkey(mods, key);
        }

        private static string KeyName(Keys k)
        {
            if (k >= Keys.D0 && k <= Keys.D9)
            {
                return ((int)k - (int)Keys.D0).ToString();
            }
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9)
            {
                return "Num " + ((int)k - (int)Keys.NumPad0).ToString();
            }
            switch (k)
            {
                case Keys.Oemplus: return "+";
                case Keys.OemMinus: return "-";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.Add: return "Num +";
                case Keys.Subtract: return "Num -";
                case Keys.Multiply: return "Num *";
                case Keys.Divide: return "Num /";
                case Keys.Prior: return "PageUp";
                case Keys.Next: return "PageDown";
                case Keys.Return: return "Enter";
                case Keys.Back: return "Backspace";
                case Keys.Capital: return "CapsLock";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
                case Keys.Left: return "←";
                case Keys.Right: return "→";
            }
            return k.ToString();
        }
    }

    /// <summary>
    /// System-wide shortcuts through RegisterHotKey. Windows delivers a message only for the
    /// registered combinations, so no keyboard hook is involved.
    /// </summary>
    internal sealed class HotkeyManager : NativeWindow, IDisposable
    {
        private readonly Action<string> handler;
        private readonly Dictionary<int, string> ids = new Dictionary<int, string>();
        private int nextId = 0x4A00;

        public HotkeyManager(Action<string> handler)
        {
            this.handler = handler;
            CreateParams cp = new CreateParams();
            cp.Caption = Program.AppId + "Hotkeys";    // hidden window that only receives WM_HOTKEY
            CreateHandle(cp);
        }

        /// <summary>Replaces all registrations. Returns the names of bindings Windows refused.</summary>
        public List<string> Apply(Dictionary<string, Hotkey> bindings)
        {
            List<string> failed = new List<string>();
            Clear();
            foreach (KeyValuePair<string, Hotkey> kv in bindings)
            {
                if (kv.Value.IsEmpty)
                {
                    continue;
                }
                int id = nextId++;
                bool ok = false;
                try
                {
                    ok = Native.RegisterHotKey(Handle, id, (uint)kv.Value.Mods, (uint)kv.Value.Key);
                }
                catch (Exception ex)
                {
                    Log.Error("RegisterHotKey", ex);
                }
                if (ok)
                {
                    ids[id] = kv.Key;
                }
                else
                {
                    failed.Add(kv.Key);
                    Log.Write("Hotkey not registered: " + kv.Key + " = " + kv.Value.ToString());
                }
            }
            return failed;
        }

        public void Clear()
        {
            foreach (int id in ids.Keys)
            {
                try
                {
                    Native.UnregisterHotKey(Handle, id);
                }
                catch (Exception)
                {
                }
            }
            ids.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                string name;
                if (ids.TryGetValue(m.WParam.ToInt32(), out name))
                {
                    try
                    {
                        handler(name);
                    }
                    catch (Exception ex)
                    {
                        Log.Error("hotkey handler", ex);
                    }
                }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Clear();
            try
            {
                DestroyHandle();
            }
            catch (Exception)
            {
            }
        }
    }
}
