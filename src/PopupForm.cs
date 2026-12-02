using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace UniversalBrightnessSlider
{
    /// <summary>
    /// The flyout with the sliders. Everything is drawn by hand on the form itself, so moving a
    /// slider repaints at once and never waits for a monitor. The same window is also shown
    /// without taking focus as an indicator after a shortcut or a wheel turn over the tray icon.
    /// </summary>
    internal sealed class PopupForm : Form
    {
        private sealed class Row
        {
            public string Title;
            public string Note;
            public int Value;
            public bool Enabled;
            public bool IsLinked;
            public bool IsMessage;
            public MonitorChannel Channel;
            public Rectangle Bounds;
            public int X1;
            public int X2;
            public int Y;
        }

        private const int BaseWidth = 340;
        private const int PadX = 18;
        private const int PadTop = 10;
        private const int RowHeight = 56;
        private const int MessageHeight = 52;
        private const int FootHeight = 42;

        private readonly TrayApp app;
        private readonly bool pinned;
        private readonly bool win11;
        private readonly List<Row> rows = new List<Row>();
        private readonly Timer hideTimer = new Timer();
        private readonly float scale;
        private readonly Font titleFont;
        private readonly Font valueFont;

        private Palette pal;
        private Row dragRow;
        private Row hoverRow;
        private int hoverFoot;
        private Rectangle footRect;
        private Rectangle linkRect;
        private Rectangle settingsRect;
        private bool showLinkToggle;
        private bool passive;
        private bool roundedByDwm;
        private int wheelAcc;
        private int focusIndex;
        private bool keyboardUsed;

        private int lastAutoHideTick;
        private bool autoHideByMouse;
        private Point autoHidePoint;

        public PopupForm(TrayApp app, bool pinned)
        {
            this.app = app;
            this.pinned = pinned;
            win11 = Theme.IsWindows11();
            lastAutoHideTick = Environment.TickCount - 100000;

            float dpi = 96f;
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpi = g.DpiX;
                }
            }
            catch (Exception)
            {
            }
            scale = dpi / 96f;

            titleFont = new Font("Segoe UI", 9f);
            valueFont = new Font("Segoe UI", 10.5f);
            pal = Theme.Current();

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            BackColor = pal.Back;
            Text = Program.AppName;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            hideTimer.Tick += OnHideTimer;
            Rebuild();
        }

        public bool IsPassive
        {
            get { return passive; }
        }

        private int S(float v)
        {
            return (int)Math.Round(v * scale);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                if (!win11)
                {
                    cp.ClassStyle |= Native.CS_DROPSHADOW;
                }
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return passive; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyWindowChrome();
        }

        private void ApplyWindowChrome()
        {
            roundedByDwm = false;
            if (!win11 || !IsHandleCreated)
            {
                return;
            }
            try
            {
                int round = Native.DWMWCP_ROUND;
                if (Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4) == 0)
                {
                    roundedByDwm = true;
                    int colorRef = pal.Border.R | (pal.Border.G << 8) | (pal.Border.B << 16);
                    Native.DwmSetWindowAttribute(Handle, Native.DWMWA_BORDER_COLOR, ref colorRef, 4);
                }
            }
            catch (Exception)
            {
            }
        }

        public void ApplyTheme()
        {
            pal = Theme.Current();
            BackColor = pal.Back;
            ApplyWindowChrome();
            Invalidate();
        }

        // ------------------------------------------------------------------ content

        /// <summary>Rebuilds the rows from the current monitors and settings and resizes the window.</summary>
        public void Rebuild()
        {
            dragRow = null;
            hoverRow = null;
            hoverFoot = 0;
            rows.Clear();

            List<MonitorChannel> channels = app.Channels;
            int supported = app.SupportedCount;
            showLinkToggle = supported >= 2;

            if (channels.Count == 0)
            {
                Row m = new Row();
                m.IsMessage = true;
                m.Title = Texts.T(app.Scanning ? "scanning" : "no_monitors");
                rows.Add(m);
            }
            else if (app.LinkedActive)
            {
                Row r = new Row();
                r.IsLinked = true;
                r.Enabled = true;
                r.Title = Texts.T("all_monitors");
                r.Value = app.LinkedValue();
                rows.Add(r);
            }
            else
            {
                foreach (MonitorChannel c in channels)
                {
                    Row r = new Row();
                    r.Channel = c;
                    r.Enabled = c.Supported;
                    r.Title = c.Device.Name;
                    r.Value = c.Supported ? c.Value : 0;
                    r.Note = c.Supported ? null : Texts.T("no_ddc");
                    rows.Add(r);
                }
            }

            int width = S(BaseWidth);
            int y = S(PadTop);
            foreach (Row r in rows)
            {
                int h = S(r.IsMessage ? MessageHeight : RowHeight);
                r.Bounds = new Rectangle(0, y, width, h);
                r.X1 = S(PadX + 18 + 14);
                r.X2 = width - S(PadX + 36 + 12);
                r.Y = y + S(38);
                y += h;
            }
            footRect = new Rectangle(0, y + S(2), width, S(FootHeight));

            string linkText = Texts.T("link_short");
            string settingsText = Texts.T("settings_short");
            int linkWidth = TextRenderer.MeasureText(linkText, titleFont).Width;
            int settingsWidth = TextRenderer.MeasureText(settingsText, titleFont).Width;
            linkRect = showLinkToggle
                ? new Rectangle(S(PadX) - S(4), footRect.Top + S(6), S(16 + 8) + linkWidth + S(8), footRect.Height - S(12))
                : Rectangle.Empty;
            settingsRect = new Rectangle(width - S(PadX) - settingsWidth - S(4), footRect.Top + S(6), settingsWidth + S(8), footRect.Height - S(12));

            if (focusIndex >= rows.Count)
            {
                focusIndex = 0;
            }

            Size size = new Size(width, footRect.Bottom);
            if (Size != size)
            {
                Size = size;
                if (Visible)
                {
                    Reposition();
                }
            }
            Invalidate();
        }

        /// <summary>Copies the current values from the channels into the rows (after a shortcut, wheel or read-back).</summary>
        public void SyncValues()
        {
            bool changed = false;
            foreach (Row r in rows)
            {
                if (r == dragRow || r.IsMessage)
                {
                    continue;
                }
                int v = r.Value;
                if (r.IsLinked)
                {
                    v = app.LinkedValue();
                }
                else if (r.Channel != null && r.Channel.Supported)
                {
                    v = r.Channel.Value;
                }
                if (v != r.Value)
                {
                    r.Value = v;
                    changed = true;
                }
            }
            if (changed && Visible)
            {
                Invalidate();
                Update();
            }
        }

        // ------------------------------------------------------------------ showing and hiding

        private void Reposition()
        {
            Screen screen = passive ? Screen.PrimaryScreen : Screen.FromPoint(Cursor.Position);
            Rectangle work = screen.WorkingArea;
            Rectangle bounds = screen.Bounds;
            int margin = S(12);
            int x = work.Right - Width - margin;
            int y = work.Bottom - Height - margin;
            if (work.Top > bounds.Top)
            {
                y = work.Top + margin;          // taskbar at the top
            }
            else if (work.Left > bounds.Left)
            {
                x = work.Left + margin;         // taskbar on the left
            }
            Location = new Point(x, y);
        }

        /// <summary>Opens the flyout with focus (click on the tray icon).</summary>
        public void ShowInteractive()
        {
            hideTimer.Stop();
            passive = false;
            keyboardUsed = false;
            focusIndex = 0;
            wheelAcc = 0;
            pal = Theme.Current();
            BackColor = pal.Back;
            Rebuild();
            Reposition();
            if (!Visible)
            {
                Show();
            }
            ApplyWindowChrome();
            Activate();
            try
            {
                Native.SetForegroundWindow(Handle);
            }
            catch (Exception)
            {
            }
            app.RefreshAll();
        }

        /// <summary>Shows the sliders for a moment without taking focus (shortcut, wheel over the icon).</summary>
        public void ShowPassive()
        {
            if (Visible && !passive)
            {
                SyncValues();
                return;
            }
            if (!Visible)
            {
                passive = true;
                wheelAcc = 0;
                pal = Theme.Current();
                BackColor = pal.Back;
                Rebuild();
                Reposition();
                Show();
                ApplyWindowChrome();
            }
            else
            {
                SyncValues();
            }
            hideTimer.Stop();
            hideTimer.Interval = 1600;
            hideTimer.Start();
        }

        public void HidePopup()
        {
            hideTimer.Stop();
            dragRow = null;
            if (Visible)
            {
                Hide();
            }
        }

        private void OnHideTimer(object sender, EventArgs e)
        {
            if (!passive || !Visible)
            {
                hideTimer.Stop();
                return;
            }
            if (dragRow != null || Bounds.Contains(Cursor.Position))
            {
                return;     // still in use, look again on the next tick
            }
            HidePopup();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (passive)
            {
                passive = false;
                hideTimer.Stop();
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!passive && !pinned && Visible)
            {
                lastAutoHideTick = Environment.TickCount;
                autoHidePoint = Cursor.Position;
                autoHideByMouse = false;
                try
                {
                    autoHideByMouse = Native.GetAsyncKeyState(Native.VK_LBUTTON) < 0 || Native.GetAsyncKeyState(Native.VK_RBUTTON) < 0;
                }
                catch (Exception)
                {
                }
                HidePopup();
            }
        }

        /// <summary>
        /// A click on the tray icon while the flyout is open first takes the focus away (which
        /// closes the flyout) and then arrives as a click. That click must not open it again.
        /// </summary>
        public bool WasClosedByCurrentClick()
        {
            int age = unchecked(Environment.TickCount - lastAutoHideTick);
            Point now = Cursor.Position;
            bool sameSpot = Math.Abs(now.X - autoHidePoint.X) <= 4 && Math.Abs(now.Y - autoHidePoint.Y) <= 4;
            bool hit = age >= 0 && (age < 350 || (autoHideByMouse && sameSpot && age < 10000));
            autoHideByMouse = false;
            return hit;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 only hides the flyout; the application ends from the tray menu.
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HidePopup();
            }
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ input

        private Row RowAt(Point p)
        {
            foreach (Row r in rows)
            {
                if (r.Bounds.Contains(p))
                {
                    return r;
                }
            }
            return null;
        }

        private static int Clamp(int v)
        {
            return v < 0 ? 0 : (v > 100 ? 100 : v);
        }

        private int ValueAt(Row r, int x)
        {
            int span = r.X2 - r.X1;
            if (span <= 0)
            {
                return r.Value;
            }
            return Clamp((int)Math.Round((x - r.X1) * 100.0 / span));
        }

        private void SetRowValue(Row r, int value)
        {
            value = Clamp(value);
            if (r == null || !r.Enabled || r.Value == value)
            {
                return;
            }
            r.Value = value;
            // Paint first: the picture must never wait for the hardware.
            Invalidate();
            Update();
            if (r.IsLinked)
            {
                app.UiSetAll(value);
            }
            else if (r.Channel != null)
            {
                app.UiSetChannel(r.Channel, value);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (showLinkToggle && linkRect.Contains(e.Location))
            {
                app.SetLinked(!app.Settings.Linked);
                return;
            }
            if (settingsRect.Contains(e.Location))
            {
                HidePopup();
                app.OpenSettings();
                return;
            }
            Row r = RowAt(e.Location);
            if (r != null && r.Enabled && !r.IsMessage)
            {
                dragRow = r;
                focusIndex = rows.IndexOf(r);
                Capture = true;
                SetRowValue(r, ValueAt(r, e.X));
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragRow != null)
            {
                SetRowValue(dragRow, ValueAt(dragRow, e.X));
                return;
            }
            Row r = RowAt(e.Location);
            if (r != null && (!r.Enabled || r.IsMessage))
            {
                r = null;
            }
            int foot = 0;
            if (showLinkToggle && linkRect.Contains(e.Location))
            {
                foot = 1;
            }
            else if (settingsRect.Contains(e.Location))
            {
                foot = 2;
            }
            if (r != hoverRow || foot != hoverFoot)
            {
                hoverRow = r;
                hoverFoot = foot;
                Cursor = foot != 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragRow != null)
            {
                dragRow = null;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverRow != null || hoverFoot != 0)
            {
                hoverRow = null;
                hoverFoot = 0;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            wheelAcc += e.Delta;
            int notches = wheelAcc / 120;
            if (notches == 0)
            {
                return;
            }
            wheelAcc -= notches * 120;

            Row r = RowAt(PointToClient(Cursor.Position));
            if (r == null || !r.Enabled || r.IsMessage)
            {
                r = FirstEnabledRow();
            }
            if (r != null)
            {
                SetRowValue(r, r.Value + notches * app.Settings.WheelStep);
            }
            if (passive)
            {
                hideTimer.Stop();
                hideTimer.Start();
            }
        }

        private Row FirstEnabledRow()
        {
            if (focusIndex >= 0 && focusIndex < rows.Count && rows[focusIndex].Enabled && !rows[focusIndex].IsMessage)
            {
                return rows[focusIndex];
            }
            foreach (Row r in rows)
            {
                if (r.Enabled && !r.IsMessage)
                {
                    return r;
                }
            }
            return null;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Escape)
            {
                HidePopup();
                return true;
            }
            if (code == Keys.Tab)
            {
                MoveFocus((keyData & Keys.Shift) != 0 ? -1 : 1);
                return true;
            }
            Row r = FirstEnabledRow();
            if (r == null)
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }
            int target = -1;
            switch (code)
            {
                case Keys.Right:
                case Keys.Up:
                    target = r.Value + 1;
                    break;
                case Keys.Left:
                case Keys.Down:
                    target = r.Value - 1;
                    break;
                case Keys.PageUp:
                    target = r.Value + 10;
                    break;
                case Keys.PageDown:
                    target = r.Value - 10;
                    break;
                case Keys.Home:
                    target = 0;
                    break;
                case Keys.End:
                    target = 100;
                    break;
                default:
                    return base.ProcessCmdKey(ref msg, keyData);
            }
            keyboardUsed = true;
            focusIndex = rows.IndexOf(r);
            if (Clamp(target) == r.Value)
            {
                Invalidate();
            }
            else
            {
                SetRowValue(r, target);
            }
            return true;
        }

        private void MoveFocus(int step)
        {
            if (rows.Count == 0)
            {
                return;
            }
            keyboardUsed = true;
            int i = focusIndex;
            for (int n = 0; n < rows.Count; n++)
            {
                i = (i + step + rows.Count) % rows.Count;
                if (rows[i].Enabled && !rows[i].IsMessage)
                {
                    focusIndex = i;
                    break;
                }
            }
            Invalidate();
        }

        // ------------------------------------------------------------------ painting

        private const TextFormatFlags LeftText = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        private const TextFormatFlags RightText = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(pal.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            for (int i = 0; i < rows.Count; i++)
            {
                DrawRow(g, rows[i], keyboardUsed && i == focusIndex && rows.Count > 1);
            }
            DrawFooter(g);

            if (!roundedByDwm)
            {
                g.SmoothingMode = SmoothingMode.None;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                using (Pen pen = new Pen(pal.Border))
                {
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            }
        }

        private void DrawRow(Graphics g, Row r, bool focused)
        {
            int width = r.Bounds.Width;
            if (r.IsMessage)
            {
                Rectangle box = new Rectangle(S(PadX), r.Bounds.Top, width - 2 * S(PadX), r.Bounds.Height);
                TextRenderer.DrawText(g, r.Title, titleFont, box, pal.SubText, LeftText);
                return;
            }

            Rectangle titleBox = new Rectangle(S(PadX), r.Bounds.Top + S(4), width - 2 * S(PadX), S(20));
            Color titleColor = !r.Enabled ? pal.Disabled : (focused ? pal.Text : pal.SubText);
            TextRenderer.DrawText(g, r.Title, titleFont, titleBox, titleColor, LeftText);

            if (!r.Enabled)
            {
                Rectangle noteBox = new Rectangle(S(PadX), r.Y - S(11), width - 2 * S(PadX), S(22));
                TextRenderer.DrawText(g, r.Note ?? "", titleFont, noteBox, pal.Disabled, LeftText);
                return;
            }

            float sun = S(18);
            Theme.DrawSun(g, new RectangleF(S(PadX), r.Y - sun / 2f, sun, sun), pal.Text, false);

            float x = r.X1 + (r.X2 - r.X1) * r.Value / 100f;
            float thickness = Math.Max(2f, S(4));
            using (Pen rest = new Pen(pal.Track, thickness))
            using (Pen fill = new Pen(pal.Accent, thickness))
            {
                rest.StartCap = LineCap.Round;
                rest.EndCap = LineCap.Round;
                fill.StartCap = LineCap.Round;
                fill.EndCap = LineCap.Round;
                g.DrawLine(rest, r.X1, r.Y, r.X2, r.Y);
                if (x > r.X1)
                {
                    g.DrawLine(fill, r.X1, r.Y, x, r.Y);
                }
            }

            float outer = S(10);
            float inner = S(5) * (r == dragRow ? 0.85f : (r == hoverRow ? 1.25f : 1f));
            using (SolidBrush outerBrush = new SolidBrush(pal.ThumbOuter))
            using (Pen outerPen = new Pen(pal.ThumbBorder, 1f))
            using (SolidBrush innerBrush = new SolidBrush(pal.Accent))
            {
                g.FillEllipse(outerBrush, x - outer, r.Y - outer, outer * 2f, outer * 2f);
                g.DrawEllipse(outerPen, x - outer, r.Y - outer, outer * 2f, outer * 2f);
                g.FillEllipse(innerBrush, x - inner, r.Y - inner, inner * 2f, inner * 2f);
            }

            Rectangle valueBox = new Rectangle(width - S(PadX) - S(40), r.Y - S(12), S(40), S(24));
            TextRenderer.DrawText(g, r.Value.ToString(), valueFont, valueBox, pal.Text, RightText);
        }

        private void DrawFooter(Graphics g)
        {
            using (Pen sep = new Pen(pal.Separator, 1f))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.DrawLine(sep, 0, footRect.Top, footRect.Width, footRect.Top);
                g.SmoothingMode = SmoothingMode.AntiAlias;
            }
            int cy = footRect.Top + footRect.Height / 2;

            if (showLinkToggle)
            {
                int box = S(16);
                RectangleF check = new RectangleF(S(PadX), cy - box / 2f, box, box);
                bool on = app.Settings.Linked;
                using (GraphicsPath path = Rounded(check, S(3)))
                {
                    if (on)
                    {
                        using (SolidBrush b = new SolidBrush(pal.Accent))
                        {
                            g.FillPath(b, path);
                        }
                        using (Pen p = new Pen(pal.OnAccent, Math.Max(1.5f, S(2) * 0.8f)))
                        {
                            p.StartCap = LineCap.Round;
                            p.EndCap = LineCap.Round;
                            p.LineJoin = LineJoin.Round;
                            float u = box / 16f;
                            g.DrawLines(p, new PointF[]
                            {
                                new PointF(check.X + 4f * u, check.Y + 8.2f * u),
                                new PointF(check.X + 7f * u, check.Y + 11f * u),
                                new PointF(check.X + 12f * u, check.Y + 5.2f * u)
                            });
                        }
                    }
                    else
                    {
                        using (Pen p = new Pen(pal.SubText, 1f))
                        {
                            g.DrawPath(p, path);
                        }
                    }
                }
                Rectangle textBox = new Rectangle(S(PadX) + box + S(8), footRect.Top, linkRect.Right - (S(PadX) + box + S(8)), footRect.Height);
                TextRenderer.DrawText(g, Texts.T("link_short"), titleFont, textBox, hoverFoot == 1 ? pal.Text : pal.SubText, LeftText);
            }

            Rectangle settingsBox = new Rectangle(settingsRect.Left, footRect.Top, settingsRect.Width - S(4), footRect.Height);
            TextRenderer.DrawText(g, Texts.T("settings_short"), titleFont, settingsBox, hoverFoot == 2 ? pal.Text : pal.SubText, RightText);
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                hideTimer.Dispose();
                titleFont.Dispose();
                valueFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
