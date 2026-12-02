using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace UniversalBrightnessSlider
{
    /// <summary>The application: tray icon, menu, the list of monitors and everything that changes brightness.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        public readonly Settings Settings;
        public List<MonitorChannel> Channels = new List<MonitorChannel>();
        public bool Scanning;

        private readonly Options options;
        private readonly PopupForm popup;
        private readonly NotifyIcon icon;
        private readonly ContextMenuStrip menu;
        private readonly HotkeyManager hotkeys;
        private readonly TrayWheel wheel;
        private readonly Timer rescanTimer = new Timer();
        private readonly Timer tooltipTimer = new Timer();

        private ToolStripMenuItem linkItem;
        private ToolStripMenuItem autostartItem;
        private SettingsForm settingsForm;
        private Icon trayIcon;
        private IntPtr trayIconHandle = IntPtr.Zero;
        private bool trayIconLight;
        private int trayIconSize;
        private string rescanReason = "";
        private bool scanAgain;
        private int autoRetries = 2;
        private int lastFailureRescanTick;
        private bool hotkeysSuspended;
        private bool startupActionsDone;

        public TrayApp(Options options)
        {
            this.options = options;
            Settings = Settings.Load(options.DataDir);
            if (options.Linked)
            {
                Settings.Linked = true;
            }
            lastFailureRescanTick = Environment.TickCount - 100000;

            popup = new PopupForm(this, options.Pin);
            IntPtr force = popup.Handle;    // the window handle is needed to post work from worker threads

            menu = new ContextMenuStrip();
            menu.Opening += delegate
            {
                linkItem.Checked = Settings.Linked;
                linkItem.Enabled = SupportedCount >= 2;
                autostartItem.Checked = Autostart.IsEnabled();
            };
            BuildMenu();

            icon = new NotifyIcon();
            icon.Text = Program.AppName;
            icon.ContextMenuStrip = menu;
            icon.MouseClick += OnIconClick;
            UpdateTrayIcon();
            icon.Visible = true;

            hotkeys = new HotkeyManager(OnHotkey);
            wheel = new TrayWheel(icon, popup, OnTrayWheel);
            wheel.Enabled = Settings.TrayWheel;

            rescanTimer.Tick += OnRescanTimer;
            tooltipTimer.Interval = 150;
            tooltipTimer.Tick += delegate
            {
                tooltipTimer.Stop();
                UpdateTooltip();
            };

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.PowerModeChanged += OnPowerChanged;
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;

            if (!options.Demo)
            {
                Autostart.RefreshPath();
            }
            Log.Write(Program.AppName + " " + Program.Version + " started" + (options.Demo ? " (demo)" : ""));
            Rescan("startup");

            if (!Settings.FirstRunDone)
            {
                Settings.FirstRunDone = true;
                Settings.Save();
                try
                {
                    icon.ShowBalloonTip(8000, Program.AppName, Texts.F("first_run", Program.AppName), ToolTipIcon.Info);
                }
                catch (Exception)
                {
                }
            }
        }

        // ------------------------------------------------------------------ state used by the windows

        public int SupportedCount
        {
            get
            {
                int n = 0;
                foreach (MonitorChannel c in Channels)
                {
                    if (c.Supported)
                    {
                        n++;
                    }
                }
                return n;
            }
        }

        public List<MonitorChannel> SupportedChannels()
        {
            List<MonitorChannel> list = new List<MonitorChannel>();
            foreach (MonitorChannel c in Channels)
            {
                if (c.Supported)
                {
                    list.Add(c);
                }
            }
            return list;
        }

        /// <summary>One slider drives every monitor. Needs at least two controllable monitors.</summary>
        public bool LinkedActive
        {
            get { return Settings.Linked && SupportedCount >= 2; }
        }

        public int LinkedValue()
        {
            foreach (MonitorChannel c in Channels)
            {
                if (c.Supported)
                {
                    return c.Value;
                }
            }
            return 0;
        }

        private static int Clamp(int v)
        {
            return v < 0 ? 0 : (v > 100 ? 100 : v);
        }

        // ------------------------------------------------------------------ brightness

        public void UiSetChannel(MonitorChannel channel, int value)
        {
            channel.Set(value);
            MarkTooltip();
        }

        public void UiSetAll(int value)
        {
            foreach (MonitorChannel c in Channels)
            {
                c.Set(value);
            }
            MarkTooltip();
        }

        private void StepAll(int delta)
        {
            if (LinkedActive)
            {
                int v = Clamp(LinkedValue() + delta);
                foreach (MonitorChannel c in Channels)
                {
                    c.Set(v);
                }
            }
            else
            {
                foreach (MonitorChannel c in Channels)
                {
                    if (c.Supported)
                    {
                        c.Set(Clamp(c.Value + delta));
                    }
                }
            }
            AfterOutsideChange();
        }

        private void SetAllTo(int value)
        {
            foreach (MonitorChannel c in Channels)
            {
                c.Set(Clamp(value));
            }
            AfterOutsideChange();
        }

        private void StepOne(MonitorChannel channel, int delta)
        {
            channel.Set(Clamp(channel.Value + delta));
            AfterOutsideChange();
        }

        /// <summary>After a change that did not come from the flyout: update it and show it briefly.</summary>
        private void AfterOutsideChange()
        {
            popup.SyncValues();
            MarkTooltip();
            if (Settings.ShowOsd && SupportedCount > 0)
            {
                popup.ShowPassive();
            }
        }

        /// <summary>Reads the real values back from the monitors in the background.</summary>
        public void RefreshAll()
        {
            foreach (MonitorChannel c in Channels)
            {
                c.RequestRefresh();
            }
        }

        private void OnReadDone(MonitorChannel channel, int seq, int percent)
        {
            // Worker thread.
            Post(delegate
            {
                if (!Channels.Contains(channel) || channel.SetSeq != seq || channel.Value == percent)
                {
                    return;
                }
                channel.Value = percent;
                popup.SyncValues();
                MarkTooltip();
            });
        }

        private void OnChannelFailed(MonitorChannel channel)
        {
            // Worker thread. The handle is usually stale after sleep or a cable change: look again.
            Post(delegate
            {
                if (!Channels.Contains(channel))
                {
                    return;
                }
                if (unchecked(Environment.TickCount - lastFailureRescanTick) < 30000)
                {
                    return;
                }
                lastFailureRescanTick = Environment.TickCount;
                autoRetries = 0;
                ScheduleRescan(1500, "monitor not answering");
            });
        }

        private bool Post(MethodInvoker action)
        {
            try
            {
                if (popup.IsDisposed || !popup.IsHandleCreated)
                {
                    return false;
                }
                popup.BeginInvoke(action);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ monitor detection

        public void Rescan(string reason)
        {
            rescanTimer.Stop();
            if (Scanning)
            {
                scanAgain = true;
                return;
            }
            Scanning = true;
            Log.Write("Detecting monitors (" + reason + ")");

            List<MonitorChannel> old = Channels;
            Channels = new List<MonitorChannel>();
            popup.Rebuild();
            MarkTooltip();

            bool demo = options.Demo;
            bool mixed = options.DemoMixed;
            int gap = Settings.DdcDelayMs;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (MonitorChannel c in old)
                {
                    try
                    {
                        c.Stop();
                    }
                    catch (Exception)
                    {
                    }
                }
                List<MonitorDevice> found;
                try
                {
                    found = demo ? MonitorScanner.Demo(mixed) : MonitorScanner.Scan(gap);
                }
                catch (Exception ex)
                {
                    Log.Error("Scan", ex);
                    found = new List<MonitorDevice>();
                }
                bool posted = Post(delegate { OnScanDone(found); });
                if (!posted)
                {
                    foreach (MonitorDevice d in found)
                    {
                        d.Dispose();
                    }
                }
            });
        }

        private void OnScanDone(List<MonitorDevice> found)
        {
            Scanning = false;
            List<MonitorChannel> list = new List<MonitorChannel>();
            foreach (MonitorDevice d in found)
            {
                MonitorChannel c = new MonitorChannel(d);
                c.ReadDone = OnReadDone;
                c.Failed = OnChannelFailed;
                c.Start();
                list.Add(c);
            }
            Channels = list;
            Log.Write("Found " + list.Count + " display(s), " + SupportedCount + " controllable");

            popup.Rebuild();
            UpdateTooltip();
            RegisterHotkeys();

            bool incomplete = SupportedCount < list.Count || list.Count == 0;
            if (scanAgain)
            {
                scanAgain = false;
                ScheduleRescan(800, "queued");
            }
            else if (incomplete && autoRetries > 0)
            {
                // Right after sign-in or wake-up monitors often do not answer yet.
                int delay = autoRetries >= 2 ? 4000 : 10000;
                autoRetries--;
                ScheduleRescan(delay, "retry");
            }

            if (!startupActionsDone)
            {
                startupActionsDone = true;
                if (options.Show)
                {
                    popup.ShowInteractive();
                }
                if (options.ShowPassive)
                {
                    popup.ShowPassive();
                }
                if (options.OpenSettings)
                {
                    OpenSettings();
                }
            }
        }

        private void ScheduleRescan(int delayMs, string reason)
        {
            rescanTimer.Stop();
            rescanReason = reason;
            rescanTimer.Interval = delayMs;
            rescanTimer.Start();
        }

        private void OnRescanTimer(object sender, EventArgs e)
        {
            rescanTimer.Stop();
            if (rescanReason == "retry" && popup.Visible && !popup.IsPassive)
            {
                // Do not pull the sliders away while they are being used.
                rescanTimer.Interval = 3000;
                rescanTimer.Start();
                return;
            }
            Rescan(rescanReason);
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            autoRetries = 2;
            ScheduleRescan(2000, "display change");
        }

        private void OnPowerChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
            {
                autoRetries = 2;
                ScheduleRescan(3000, "resume");
            }
        }

        private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            UpdateTrayIcon();
            if (popup.Visible)
            {
                popup.ApplyTheme();
            }
        }

        // ------------------------------------------------------------------ tray icon and menu

        private void BuildMenu()
        {
            menu.Items.Clear();

            linkItem = new ToolStripMenuItem(Texts.T("menu_link"));
            linkItem.Click += delegate { SetLinked(!Settings.Linked); };

            ToolStripMenuItem rescan = new ToolStripMenuItem(Texts.T("menu_rescan"));
            rescan.Click += delegate
            {
                autoRetries = 0;
                Rescan("manual");
            };

            ToolStripMenuItem settings = new ToolStripMenuItem(Texts.T("menu_settings"));
            settings.Click += delegate { OpenSettings(); };

            autostartItem = new ToolStripMenuItem(Texts.T("menu_autostart"));
            autostartItem.Click += delegate { Autostart.Set(!Autostart.IsEnabled()); };

            ToolStripMenuItem log = new ToolStripMenuItem(Texts.T("menu_log"));
            log.Click += delegate { OpenLog(); };

            ToolStripMenuItem about = new ToolStripMenuItem(Texts.T("menu_about"));
            about.Click += delegate
            {
                MessageBox.Show(Texts.F("about", Program.AppName, Program.Version), Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            ToolStripMenuItem exit = new ToolStripMenuItem(Texts.T("menu_exit"));
            exit.Click += delegate { ExitApp(); };

            menu.Items.Add(linkItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(settings);
            menu.Items.Add(autostartItem);
            menu.Items.Add(rescan);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(log);
            menu.Items.Add(about);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exit);
        }

        private void OnIconClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (popup.Visible && !popup.IsPassive)
            {
                popup.HidePopup();
                return;
            }
            if (!popup.Visible && popup.WasClosedByCurrentClick())
            {
                return;     // this very click has just closed the flyout by taking focus away
            }
            popup.ShowInteractive();
        }

        private void UpdateTrayIcon()
        {
            bool light = Theme.SystemUsesLight();
            int size = SystemInformation.SmallIconSize.Width;
            if (size < 16)
            {
                size = 16;
            }
            if (trayIcon != null && light == trayIconLight && size == trayIconSize)
            {
                return;
            }
            try
            {
                IntPtr handle;
                Icon created = Theme.MakeTrayIcon(size, light, out handle);
                Icon oldIcon = trayIcon;
                IntPtr oldHandle = trayIconHandle;
                icon.Icon = created;
                trayIcon = created;
                trayIconHandle = handle;
                trayIconLight = light;
                trayIconSize = size;
                if (oldIcon != null)
                {
                    oldIcon.Dispose();
                }
                DestroyIconHandle(oldHandle);
            }
            catch (Exception ex)
            {
                Log.Error("tray icon", ex);
                if (icon.Icon == null)
                {
                    icon.Icon = SystemIcons.Application;
                }
            }
        }

        private static void DestroyIconHandle(IntPtr handle)
        {
            if (handle == IntPtr.Zero)
            {
                return;
            }
            try
            {
                Native.DestroyIcon(handle);
            }
            catch (Exception)
            {
            }
        }

        private void MarkTooltip()
        {
            tooltipTimer.Stop();
            tooltipTimer.Start();
        }

        private void UpdateTooltip()
        {
            string text = Program.AppName;
            List<MonitorChannel> supported = SupportedChannels();
            if (supported.Count > 0)
            {
                bool same = true;
                foreach (MonitorChannel c in supported)
                {
                    if (c.Value != supported[0].Value)
                    {
                        same = false;
                    }
                }
                StringBuilder values = new StringBuilder();
                if (same)
                {
                    values.Append(supported[0].Value + " %");
                }
                else
                {
                    for (int i = 0; i < supported.Count; i++)
                    {
                        if (i > 0)
                        {
                            values.Append(" · ");
                        }
                        values.Append(supported[i].Value + " %");
                    }
                }
                // NotifyIcon refuses texts over 63 characters, so the name gives way to the values.
                text = Program.AppName + " – " + values;
                if (text.Length > 63)
                {
                    text = "Brightness – " + values;
                }
            }
            if (text.Length > 63)
            {
                text = text.Substring(0, 63);
            }
            try
            {
                icon.Text = text;
            }
            catch (Exception)
            {
            }
        }

        // ------------------------------------------------------------------ settings, shortcuts, wheel

        public void SetLinked(bool on)
        {
            Settings.Linked = on;
            Settings.Save();
            popup.Rebuild();
        }

        public void OpenSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Activate();
                return;
            }
            // While the window is open the shortcuts are released, so a combination that is
            // already in use can be pressed into a box instead of firing.
            SuspendHotkeys();
            settingsForm = new SettingsForm(this);
            settingsForm.FormClosed += delegate
            {
                settingsForm = null;
                ResumeHotkeys();
            };
            settingsForm.Show();
            settingsForm.Activate();
        }

        /// <summary>Saves and applies the settings. Returns the shortcuts Windows refused to register.</summary>
        public List<string> CommitSettings()
        {
            Settings.Save();
            wheel.Enabled = Settings.TrayWheel;
            popup.Rebuild();
            UpdateTooltip();
            hotkeysSuspended = false;
            return RegisterHotkeys();
        }

        public void SuspendHotkeys()
        {
            hotkeysSuspended = true;
            hotkeys.Clear();
        }

        public void ResumeHotkeys()
        {
            hotkeysSuspended = false;
            RegisterHotkeys();
        }

        private List<string> RegisterHotkeys()
        {
            if (hotkeysSuspended)
            {
                return new List<string>();
            }
            Dictionary<string, Hotkey> active = new Dictionary<string, Hotkey>();
            string[] global = new string[] { "up", "down", "preset1", "preset2" };
            foreach (string action in global)
            {
                string name = Settings.HotkeyName(action, Settings.AllTarget);
                Hotkey hk = Settings.GetHotkey(name);
                if (!hk.IsEmpty)
                {
                    active[name] = hk;
                }
            }
            foreach (MonitorChannel c in Channels)
            {
                if (!c.Supported)
                {
                    continue;
                }
                string[] single = new string[] { "up", "down" };
                foreach (string action in single)
                {
                    string name = Settings.HotkeyName(action, c.Device.Id);
                    Hotkey hk = Settings.GetHotkey(name);
                    if (!hk.IsEmpty)
                    {
                        active[name] = hk;
                    }
                }
            }
            return hotkeys.Apply(active);
        }

        private void OnHotkey(string name)
        {
            int bar = name.IndexOf('|');
            if (bar <= 0)
            {
                return;
            }
            string action = name.Substring(0, bar);
            string target = name.Substring(bar + 1);

            if (target == Settings.AllTarget)
            {
                if (action == "up") StepAll(Settings.HotkeyStep);
                else if (action == "down") StepAll(-Settings.HotkeyStep);
                else if (action == "preset1") SetAllTo(Settings.Preset1);
                else if (action == "preset2") SetAllTo(Settings.Preset2);
                return;
            }
            foreach (MonitorChannel c in Channels)
            {
                if (c.Supported && string.Equals(c.Device.Id, target, StringComparison.OrdinalIgnoreCase))
                {
                    StepOne(c, action == "up" ? Settings.HotkeyStep : -Settings.HotkeyStep);
                    return;
                }
            }
        }

        private void OnTrayWheel(int notches)
        {
            StepAll(notches * Settings.WheelStep);
        }

        private void OpenLog()
        {
            try
            {
                if (Log.PathName != null)
                {
                    Process.Start(Log.PathName);
                }
            }
            catch (Exception ex)
            {
                Log.Error("open log", ex);
            }
        }

        // ------------------------------------------------------------------ exit

        private void ExitApp()
        {
            try
            {
                popup.HidePopup();
                icon.Visible = false;
            }
            catch (Exception)
            {
            }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
                SystemEvents.PowerModeChanged -= OnPowerChanged;
                SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
                rescanTimer.Dispose();
                tooltipTimer.Dispose();
                wheel.Dispose();
                hotkeys.Dispose();
                icon.Visible = false;
                icon.Dispose();
                menu.Dispose();
                foreach (MonitorChannel c in Channels)
                {
                    try
                    {
                        c.Stop();
                    }
                    catch (Exception)
                    {
                    }
                }
                Channels = new List<MonitorChannel>();
                if (settingsForm != null && !settingsForm.IsDisposed)
                {
                    settingsForm.Dispose();
                }
                popup.Dispose();
                if (trayIcon != null)
                {
                    trayIcon.Dispose();
                }
                DestroyIconHandle(trayIconHandle);
                Log.Write(Program.AppName + " stopped");
            }
            base.Dispose(disposing);
        }
    }
}
