using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace UniversalBrightnessSlider
{
    /// <summary>One display whose brightness can (or cannot) be controlled. Write/Read block and run on a worker thread.</summary>
    internal abstract class MonitorDevice : IDisposable
    {
        /// <summary>Stable identifier (device instance path) used to remember per-monitor shortcuts.</summary>
        public string Id;
        public string Name;
        public bool Supported;
        /// <summary>Brightness in percent found during detection, -1 when unknown.</summary>
        public int Initial = -1;
        /// <summary>Pause required after each command, in milliseconds.</summary>
        public int MinGapMs;
        public int Left;
        public int Top;

        public abstract bool Write(int percent);

        /// <summary>Returns 0-100, or -1 when the value cannot be read.</summary>
        public abstract int Read();

        public virtual void Dispose()
        {
        }

        protected static int Clamp(int v)
        {
            return v < 0 ? 0 : (v > 100 ? 100 : v);
        }
    }

    /// <summary>External monitor controlled over DDC/CI with the low-level VCP functions of dxva2.dll.</summary>
    internal sealed class DdcDevice : MonitorDevice
    {
        private IntPtr handle;
        private uint max;

        public DdcDevice(IntPtr handle, uint current, uint max, int gapMs)
        {
            this.handle = handle;
            this.max = max;
            Supported = true;
            MinGapMs = gapMs;
            Initial = ToPercent(current);
        }

        private int ToPercent(uint raw)
        {
            if (max == 0)
            {
                return 0;
            }
            return Clamp((int)Math.Round(raw * 100.0 / max));
        }

        public override bool Write(int percent)
        {
            IntPtr h = handle;
            if (h == IntPtr.Zero || max == 0)
            {
                return false;
            }
            uint raw = (uint)Math.Round(Clamp(percent) * (double)max / 100.0);
            return Native.SetVCPFeature(h, Native.VCP_BRIGHTNESS, raw);
        }

        public override int Read()
        {
            IntPtr h = handle;
            if (h == IntPtr.Zero)
            {
                return -1;
            }
            uint type, cur, mx;
            if (!Native.GetVCPFeatureAndVCPFeatureReply(h, Native.VCP_BRIGHTNESS, out type, out cur, out mx) || mx == 0)
            {
                return -1;
            }
            max = mx;
            return ToPercent(cur);
        }

        public override void Dispose()
        {
            IntPtr h = handle;
            handle = IntPtr.Zero;
            if (h != IntPtr.Zero)
            {
                try
                {
                    Native.DestroyPhysicalMonitor(h);
                }
                catch (Exception)
                {
                }
            }
        }
    }

    /// <summary>Laptop display controlled through the WMI brightness classes.</summary>
    internal sealed class WmiDevice : MonitorDevice
    {
        private readonly string instanceName;
        private ManagementObject methods;

        public WmiDevice(string instanceName, int current)
        {
            this.instanceName = instanceName;
            Supported = true;
            MinGapMs = 0;
            Initial = Clamp(current);
        }

        public override bool Write(int percent)
        {
            try
            {
                if (methods == null)
                {
                    methods = FindMethods();
                }
                if (methods == null)
                {
                    return false;
                }
                methods.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)Clamp(percent) });
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("WmiSetBrightness", ex);
                DropMethods();
                return false;
            }
        }

        private ManagementObject FindMethods()
        {
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
            using (ManagementObjectCollection col = searcher.Get())
            {
                ManagementObject found = null;
                foreach (ManagementObject mo in col)
                {
                    string inst = mo["InstanceName"] as string;
                    if (found == null && string.Equals(inst, instanceName, StringComparison.OrdinalIgnoreCase))
                    {
                        found = mo;
                    }
                    else
                    {
                        mo.Dispose();
                    }
                }
                return found;
            }
        }

        public override int Read()
        {
            try
            {
                foreach (WmiBrightness b in WmiInfo.Brightness())
                {
                    if (string.Equals(b.InstanceName, instanceName, StringComparison.OrdinalIgnoreCase))
                    {
                        return Clamp(b.Current);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("WmiMonitorBrightness", ex);
            }
            return -1;
        }

        private void DropMethods()
        {
            ManagementObject m = methods;
            methods = null;
            if (m != null)
            {
                try
                {
                    m.Dispose();
                }
                catch (Exception)
                {
                }
            }
        }

        public override void Dispose()
        {
            DropMethods();
        }
    }

    /// <summary>A display that is connected but does not answer DDC/CI. Shown greyed out.</summary>
    internal sealed class UnsupportedDevice : MonitorDevice
    {
        public override bool Write(int percent)
        {
            return false;
        }

        public override int Read()
        {
            return -1;
        }
    }

    /// <summary>Simulated monitor for trying the interface without hardware (--demo).</summary>
    internal sealed class DemoDevice : MonitorDevice
    {
        private int value;

        public DemoDevice(string id, string name, int initial)
        {
            Id = id;
            Name = name;
            Supported = true;
            Initial = initial;
            value = initial;
            MinGapMs = 50;
        }

        public override bool Write(int percent)
        {
            Thread.Sleep(40);
            value = percent;
            return true;
        }

        public override int Read()
        {
            Thread.Sleep(40);
            return value;
        }
    }

    internal sealed class WmiBrightness
    {
        public string InstanceName;
        public int Current;
        public bool Active;
    }

    internal static class WmiInfo
    {
        /// <summary>Instance name to monitor model name. Empty when WMI has nothing.</summary>
        public static Dictionary<string, string> FriendlyNames()
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorID"))
                using (ManagementObjectCollection col = searcher.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        string inst = mo["InstanceName"] as string;
                        string name = Decode(mo["UserFriendlyName"] as ushort[]);
                        if (inst != null && name.Length > 0)
                        {
                            names[inst] = name;
                        }
                        mo.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("WmiMonitorID not available: " + ex.Message);
            }
            return names;
        }

        /// <summary>Displays with WMI brightness control (laptop panels). Throws nothing; empty on desktops.</summary>
        public static List<WmiBrightness> Brightness()
        {
            List<WmiBrightness> list = new List<WmiBrightness>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightness"))
                using (ManagementObjectCollection col = searcher.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        WmiBrightness b = new WmiBrightness();
                        b.InstanceName = mo["InstanceName"] as string;
                        b.Current = Convert.ToInt32(mo["CurrentBrightness"]);
                        object active = mo["Active"];
                        b.Active = !(active is bool) || (bool)active;
                        if (b.InstanceName != null)
                        {
                            list.Add(b);
                        }
                        mo.Dispose();
                    }
                }
            }
            catch (Exception)
            {
                // "Not supported" is the normal answer on a desktop PC.
            }
            return list;
        }

        private static string Decode(ushort[] raw)
        {
            if (raw == null)
            {
                return "";
            }
            char[] chars = new char[raw.Length];
            int n = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                if (raw[i] == 0)
                {
                    break;
                }
                chars[n++] = (char)raw[i];
            }
            return new string(chars, 0, n).Trim();
        }
    }

    /// <summary>Finds all displays and decides how each one is controlled. Runs on a background thread.</summary>
    internal static class MonitorScanner
    {
        private sealed class Entry
        {
            public Native.RECT Rect;
            public string Adapter;
            public string Path;
            public int Index;
            public Native.PHYSICAL_MONITOR Physical;
        }

        public static List<MonitorDevice> Scan(int ddcGapMs)
        {
            List<MonitorDevice> result = new List<MonitorDevice>();
            Dictionary<string, string> friendly = WmiInfo.FriendlyNames();
            List<WmiBrightness> internals = WmiInfo.Brightness();
            Log.Write("Scan: WMI names=" + friendly.Count + ", WMI brightness instances=" + internals.Count);

            List<Entry> entries = Enumerate();
            entries.Sort(delegate(Entry a, Entry b)
            {
                int c = a.Rect.Left.CompareTo(b.Rect.Left);
                return c != 0 ? c : a.Rect.Top.CompareTo(b.Rect.Top);
            });

            foreach (Entry e in entries)
            {
                string name = LookupName(friendly, e.Path);
                WmiBrightness panel = FindPanel(internals, e.Path);
                MonitorDevice dev;

                if (panel != null)
                {
                    internals.Remove(panel);
                    Destroy(e.Physical.hPhysicalMonitor);
                    dev = new WmiDevice(panel.InstanceName, panel.Current);
                    if (name == null)
                    {
                        name = Texts.T("builtin");
                    }
                    Log.Write("  " + e.Adapter + " -> WMI panel " + panel.InstanceName + " = " + panel.Current + " %");
                }
                else
                {
                    uint cur, max;
                    if (ProbeDdc(e.Physical.hPhysicalMonitor, out cur, out max))
                    {
                        dev = new DdcDevice(e.Physical.hPhysicalMonitor, cur, max, ddcGapMs);
                        Log.Write("  " + e.Adapter + " -> DDC/CI ok, brightness " + cur + "/" + max + " (" + (name ?? e.Physical.szPhysicalMonitorDescription) + ")");
                    }
                    else
                    {
                        int err = Marshal.GetLastWin32Error();
                        Destroy(e.Physical.hPhysicalMonitor);
                        dev = new UnsupportedDevice();
                        Log.Write("  " + e.Adapter + " -> DDC/CI not available, error " + err + " (" + (name ?? e.Physical.szPhysicalMonitorDescription) + ")");
                    }
                    if (name == null)
                    {
                        string desc = e.Physical.szPhysicalMonitorDescription;
                        if (!string.IsNullOrEmpty(desc) && desc.IndexOf("Generic", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            name = desc.Trim();
                        }
                        else
                        {
                            name = Texts.T("monitor");
                        }
                    }
                }

                dev.Id = string.IsNullOrEmpty(e.Path) ? (e.Adapter + "#" + e.Index) : e.Path;
                dev.Name = name;
                dev.Left = e.Rect.Left;
                dev.Top = e.Rect.Top;
                result.Add(dev);
            }

            // A laptop panel that could not be matched by its device path takes the place of a display without DDC/CI.
            foreach (WmiBrightness panel in internals)
            {
                if (!panel.Active)
                {
                    continue;
                }
                int slot = -1;
                for (int i = 0; i < result.Count; i++)
                {
                    if (!result[i].Supported)
                    {
                        slot = i;
                        break;
                    }
                }
                if (slot < 0)
                {
                    continue;
                }
                WmiDevice w = new WmiDevice(panel.InstanceName, panel.Current);
                w.Id = result[slot].Id;
                w.Left = result[slot].Left;
                w.Top = result[slot].Top;
                string n = result[slot].Name;
                w.Name = (n == Texts.T("monitor")) ? Texts.T("builtin") : n;
                result[slot] = w;
                Log.Write("  WMI panel " + panel.InstanceName + " assigned by position " + slot);
            }

            if (result.Count > 1)
            {
                for (int i = 0; i < result.Count; i++)
                {
                    result[i].Name = (i + 1) + " · " + result[i].Name;
                }
            }
            return result;
        }

        public static List<MonitorDevice> Demo(bool mixed)
        {
            List<MonitorDevice> list = new List<MonitorDevice>();
            list.Add(new DemoDevice("DEMO\\A", "1 · DELL U2720Q", 40));
            list.Add(new DemoDevice("DEMO\\B", "2 · DELL U2720Q", 55));
            list.Add(new DemoDevice("DEMO\\C", "3 · LG ULTRAGEAR", 35));
            if (mixed)
            {
                UnsupportedDevice u = new UnsupportedDevice();
                u.Id = "DEMO\\D";
                u.Name = "4 · TV";
                list.Add(u);
            }
            return list;
        }

        private static List<Entry> Enumerate()
        {
            List<Entry> entries = new List<Entry>();
            List<IntPtr> handles = new List<IntPtr>();
            Native.MonitorEnumProc callback = delegate(IntPtr hMonitor, IntPtr hdc, IntPtr rect, IntPtr data)
            {
                handles.Add(hMonitor);
                return true;
            };
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
            GC.KeepAlive(callback);

            foreach (IntPtr hMonitor in handles)
            {
                Native.MONITORINFOEX mi = new Native.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX));
                if (!Native.GetMonitorInfo(hMonitor, ref mi))
                {
                    continue;
                }
                uint count;
                if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out count) || count == 0)
                {
                    Log.Write("  " + mi.szDevice + ": no physical monitor, error " + Marshal.GetLastWin32Error());
                    continue;
                }
                Native.PHYSICAL_MONITOR[] physical = new Native.PHYSICAL_MONITOR[count];
                if (!Native.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, physical))
                {
                    Log.Write("  " + mi.szDevice + ": GetPhysicalMonitorsFromHMONITOR failed, error " + Marshal.GetLastWin32Error());
                    continue;
                }
                List<string> paths = ActivePaths(mi.szDevice);
                for (int i = 0; i < physical.Length; i++)
                {
                    Entry e = new Entry();
                    e.Rect = mi.rcMonitor;
                    e.Adapter = mi.szDevice;
                    e.Index = i;
                    e.Path = i < paths.Count ? paths[i] : null;
                    e.Physical = physical[i];
                    entries.Add(e);
                }
            }
            return entries;
        }

        /// <summary>Device instance paths ("DISPLAY\ABC1234\5&amp;...") of the active monitors on one adapter output.</summary>
        private static List<string> ActivePaths(string adapter)
        {
            List<string> paths = new List<string>();
            try
            {
                for (uint i = 0; i < 16; i++)
                {
                    Native.DISPLAY_DEVICE dd = new Native.DISPLAY_DEVICE();
                    dd.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                    if (!Native.EnumDisplayDevices(adapter, i, ref dd, Native.EDD_GET_DEVICE_INTERFACE_NAME))
                    {
                        break;
                    }
                    if ((dd.StateFlags & Native.DISPLAY_DEVICE_ACTIVE) == 0)
                    {
                        continue;
                    }
                    paths.Add(ToInstancePath(dd.DeviceID));
                }
            }
            catch (Exception ex)
            {
                Log.Error("EnumDisplayDevices", ex);
            }
            return paths;
        }

        private static string ToInstancePath(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId))
            {
                return null;
            }
            string s = deviceId;
            if (s.StartsWith("\\\\?\\", StringComparison.Ordinal))
            {
                s = s.Substring(4);
            }
            int brace = s.IndexOf("#{", StringComparison.Ordinal);
            if (brace >= 0)
            {
                s = s.Substring(0, brace);
            }
            s = s.Replace('#', '\\').ToUpperInvariant();
            return s.Length == 0 ? null : s;
        }

        private static string LookupName(Dictionary<string, string> friendly, string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }
            foreach (KeyValuePair<string, string> kv in friendly)
            {
                if (kv.Key.StartsWith(path, StringComparison.OrdinalIgnoreCase))
                {
                    return kv.Value;
                }
            }
            return null;
        }

        private static WmiBrightness FindPanel(List<WmiBrightness> internals, string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }
            foreach (WmiBrightness b in internals)
            {
                if (b.InstanceName.StartsWith(path, StringComparison.OrdinalIgnoreCase))
                {
                    return b;
                }
            }
            return null;
        }

        private static bool ProbeDdc(IntPtr handle, out uint current, out uint max)
        {
            current = 0;
            max = 0;
            if (handle == IntPtr.Zero)
            {
                return false;
            }
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint type;
                if (Native.GetVCPFeatureAndVCPFeatureReply(handle, Native.VCP_BRIGHTNESS, out type, out current, out max) && max > 0)
                {
                    return true;
                }
                Thread.Sleep(70);
            }
            return false;
        }

        private static void Destroy(IntPtr handle)
        {
            if (handle == IntPtr.Zero)
            {
                return;
            }
            try
            {
                Native.DestroyPhysicalMonitor(handle);
            }
            catch (Exception)
            {
            }
        }
    }
}
