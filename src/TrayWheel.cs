using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace UniversalBrightnessSlider
{
    /// <summary>
    /// Mouse wheel over the tray icon. Windows does not report wheel turns to tray icons, so a
    /// mouse hook is needed. It is installed only when the pointer enters the icon and removed
    /// as soon as the pointer leaves it; the rest of the time no hook exists.
    /// </summary>
    internal sealed class TrayWheel : IDisposable
    {
        private readonly NotifyIcon icon;
        private readonly Control ui;
        private readonly Action<int> onNotches;
        private readonly Native.HookProc proc;      // kept in a field so it is not garbage collected
        private IntPtr hook = IntPtr.Zero;
        private Rectangle zone;
        private bool exactZone;
        private int acc;
        private bool enabled;
        private bool loggedFailure;
        private int lastHookTick;

        public TrayWheel(NotifyIcon icon, Control ui, Action<int> onNotches)
        {
            this.icon = icon;
            this.ui = ui;
            this.onNotches = onNotches;
            proc = new Native.HookProc(HookCallback);
            icon.MouseMove += OnIconMouseMove;
        }

        public bool Enabled
        {
            get { return enabled; }
            set
            {
                enabled = value;
                if (!enabled)
                {
                    Uninstall();
                }
            }
        }

        private void OnIconMouseMove(object sender, MouseEventArgs e)
        {
            if (!enabled)
            {
                return;
            }
            Point p = Cursor.Position;
            if (hook != IntPtr.Zero && unchecked(Environment.TickCount - lastHookTick) > 1500)
            {
                // The pointer is moving over the icon but the hook saw nothing: Windows has
                // dropped it (it does that when a program is busy for too long). Start again.
                Uninstall();
            }
            if (hook == IntPtr.Zero)
            {
                Install(p);
            }
            else if (!exactZone)
            {
                zone = Around(p);
            }
        }

        private static Rectangle Around(Point p)
        {
            // Fallback when Windows does not tell where the icon is: a small box around the
            // last pointer position that the icon itself reported.
            int half = Math.Max(8, SystemInformation.SmallIconSize.Width * 3 / 4);
            return new Rectangle(p.X - half, p.Y - half, half * 2, half * 2);
        }

        private void Install(Point p)
        {
            Rectangle r;
            exactZone = TryGetIconRect(out r);
            zone = exactZone ? Rectangle.Inflate(r, 1, 1) : Around(p);
            acc = 0;
            lastHookTick = Environment.TickCount;
            try
            {
                IntPtr module = Native.GetModuleHandle(null);
                hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, proc, module, 0);
                if (hook == IntPtr.Zero && !loggedFailure)
                {
                    loggedFailure = true;
                    Log.Write("Mouse wheel hook not installed, error " + Marshal.GetLastWin32Error());
                }
            }
            catch (Exception ex)
            {
                hook = IntPtr.Zero;
                if (!loggedFailure)
                {
                    loggedFailure = true;
                    Log.Error("SetWindowsHookEx", ex);
                }
            }
        }

        private void Uninstall()
        {
            IntPtr h = hook;
            hook = IntPtr.Zero;
            if (h != IntPtr.Zero)
            {
                try
                {
                    Native.UnhookWindowsHookEx(h);
                }
                catch (Exception)
                {
                }
            }
        }

        private bool TryGetIconRect(out Rectangle rect)
        {
            rect = Rectangle.Empty;
            try
            {
                // NotifyIcon keeps its window and id private; Windows needs both to locate the icon.
                FieldInfo windowField = typeof(NotifyIcon).GetField("window", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo idField = typeof(NotifyIcon).GetField("id", BindingFlags.Instance | BindingFlags.NonPublic);
                if (windowField == null || idField == null)
                {
                    return false;
                }
                NativeWindow window = windowField.GetValue(icon) as NativeWindow;
                if (window == null || window.Handle == IntPtr.Zero)
                {
                    return false;
                }
                Native.NOTIFYICONIDENTIFIER id = new Native.NOTIFYICONIDENTIFIER();
                id.cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONIDENTIFIER));
                id.hWnd = window.Handle;
                id.uID = Convert.ToInt32(idField.GetValue(icon));
                Native.RECT rc;
                if (Native.Shell_NotifyIconGetRect(ref id, out rc) != 0)
                {
                    return false;
                }
                rect = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
                return rect.Width > 0 && rect.Height > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            // Must return quickly: only look at the message and hand the work to the interface thread.
            IntPtr current = hook;
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == Native.WM_MOUSEWHEEL || msg == Native.WM_MOUSEMOVE)
                    {
                        lastHookTick = Environment.TickCount;
                        Native.MSLLHOOKSTRUCT data = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                        bool inside = zone.Contains(data.pt.X, data.pt.Y);
                        if (msg == Native.WM_MOUSEWHEEL && inside)
                        {
                            int delta = unchecked((short)(ushort)((data.mouseData >> 16) & 0xFFFF));
                            ui.BeginInvoke((MethodInvoker)delegate { OnWheel(delta); });
                        }
                        else if (msg == Native.WM_MOUSEMOVE && !inside)
                        {
                            ui.BeginInvoke((MethodInvoker)delegate { Uninstall(); });
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return Native.CallNextHookEx(current, nCode, wParam, lParam);
        }

        private void OnWheel(int delta)
        {
            if (!enabled)
            {
                return;
            }
            acc += delta;
            int notches = acc / 120;
            if (notches == 0)
            {
                return;
            }
            acc -= notches * 120;
            try
            {
                onNotches(notches);
            }
            catch (Exception ex)
            {
                Log.Error("tray wheel", ex);
            }
        }

        public void Dispose()
        {
            enabled = false;
            icon.MouseMove -= OnIconMouseMove;
            Uninstall();
        }
    }
}
