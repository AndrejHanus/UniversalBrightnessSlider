using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace UniversalBrightnessSlider
{
    /// <summary>A box that records a key combination: click it and press the keys.</summary>
    internal sealed class HotkeyBox : TextBox
    {
        private Hotkey value;

        public HotkeyBox()
        {
            ReadOnly = true;
            ShortcutsEnabled = false;
            BackColor = SystemColors.Window;
            TextAlign = HorizontalAlignment.Center;
            Cursor = Cursors.Hand;
            ShowValue();
        }

        public Hotkey Value
        {
            get { return value; }
            set
            {
                this.value = value;
                ShowValue();
            }
        }

        private void ShowValue()
        {
            Text = value.IsEmpty ? Texts.T("hk_none") : value.Display();
            ForeColor = value.IsEmpty ? SystemColors.GrayText : SystemColors.WindowText;
            BackColor = SystemColors.Window;    // also removes the "refused" highlight after a change
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            ShowValue();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;

            if (code == Keys.Tab || (code == Keys.Return && mods == Keys.None))
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu || code == Keys.LWin || code == Keys.RWin || code == Keys.None)
            {
                return true;    // only a modifier so far, wait for the main key
            }
            if (mods == Keys.None && (code == Keys.Back || code == Keys.Delete || code == Keys.Escape))
            {
                Value = new Hotkey(0, Keys.None);
                return true;
            }

            int m = 0;
            if ((mods & Keys.Control) != 0) m |= Native.MOD_CONTROL;
            if ((mods & Keys.Alt) != 0) m |= Native.MOD_ALT;
            if ((mods & Keys.Shift) != 0) m |= Native.MOD_SHIFT;
            try
            {
                if (Native.GetKeyState(Native.VK_LWIN) < 0 || Native.GetKeyState(Native.VK_RWIN) < 0)
                {
                    m |= Native.MOD_WIN;
                }
            }
            catch (Exception)
            {
            }

            bool functionKey = code >= Keys.F1 && code <= Keys.F24;
            bool strongModifier = (m & (Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_WIN)) != 0;
            if (!strongModifier && !functionKey)
            {
                // A plain letter or Shift+letter would be taken away from normal typing.
                Text = Texts.T("hk_need_mod");
                ForeColor = SystemColors.GrayText;
                return true;
            }
            Value = new Hotkey(m, code);
            return true;
        }
    }

    /// <summary>
    /// The settings window. Positions are computed by hand from measured text sizes, which keeps
    /// the layout predictable at every display scaling.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private sealed class KeyRow
        {
            public string Text;
            public string Name;
            public NumericUpDown Number;
        }

        private readonly TrayApp app;
        private readonly float scale;
        private readonly Font uiFont;
        private readonly List<KeyValuePair<string, HotkeyBox>> boxes = new List<KeyValuePair<string, HotkeyBox>>();
        private readonly Dictionary<string, string> labels = new Dictionary<string, string>();

        private CheckBox autostartBox;
        private CheckBox linkedBox;
        private CheckBox wheelBox;
        private CheckBox osdBox;
        private NumericUpDown wheelStep;
        private NumericUpDown hotkeyStep;
        private NumericUpDown preset1;
        private NumericUpDown preset2;
        private bool autostartInitial;

        public SettingsForm(TrayApp app)
        {
            this.app = app;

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
            uiFont = SystemFonts.MessageBoxFont;

            Text = Program.AppName + " \u2013 " + Texts.T("settings_short");
            Font = uiFont;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception)
            {
            }

            int pad = S(12);
            GroupBox general = BuildGeneral();
            GroupBox keys = BuildHotkeys();
            int width = Math.Max(general.Width, keys.Width);
            general.Width = width;
            keys.Width = width;
            general.Location = new Point(pad, pad);
            keys.Location = new Point(pad, general.Bottom + S(10));
            Controls.Add(general);
            Controls.Add(keys);

            Button ok = new Button();
            ok.Font = uiFont;
            ok.Text = Texts.T("ok");
            ok.Size = new Size(S(92), S(28));
            ok.Click += OnOk;

            Button cancel = new Button();
            cancel.Font = uiFont;
            cancel.Text = Texts.T("cancel");
            cancel.Size = new Size(S(92), S(28));
            cancel.Click += delegate { Close(); };

            int buttonTop = keys.Bottom + S(12);
            cancel.Location = new Point(pad + width - cancel.Width, buttonTop);
            ok.Location = new Point(cancel.Left - S(8) - ok.Width, buttonTop);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            ClientSize = new Size(width + 2 * pad, buttonTop + ok.Height + pad);
        }

        private int S(float v)
        {
            return (int)Math.Round(v * scale);
        }

        private int TextWidth(string text)
        {
            return TextRenderer.MeasureText(text, uiFont).Width;
        }

        private Label NewLabel(string text)
        {
            Label l = new Label();
            l.Font = uiFont;
            l.Text = text;
            l.AutoSize = true;
            return l;
        }

        private CheckBox NewCheck(string text, bool on)
        {
            CheckBox c = new CheckBox();
            c.Font = uiFont;
            c.Text = text;
            c.Checked = on;
            c.AutoSize = true;
            return c;
        }

        private NumericUpDown NewNumber(int value, int min, int max)
        {
            NumericUpDown n = new NumericUpDown();
            n.Font = uiFont;
            n.Minimum = min;
            n.Maximum = max;
            n.Value = Math.Max(min, Math.Min(max, value));
            n.Width = S(58);
            return n;
        }

        private GroupBox NewGroup(string title)
        {
            GroupBox box = new GroupBox();
            box.Font = uiFont;
            box.Text = title;
            return box;
        }

        private GroupBox BuildGeneral()
        {
            Settings s = app.Settings;
            GroupBox box = NewGroup(Texts.T("grp_general"));
            int x = S(12);
            int y = S(24);
            int contentWidth = 0;

            autostartInitial = Autostart.IsEnabled();
            autostartBox = NewCheck(Texts.T("menu_autostart"), autostartInitial);
            linkedBox = NewCheck(Texts.T("menu_link"), s.Linked);
            wheelBox = NewCheck(Texts.T("opt_traywheel"), s.TrayWheel);
            osdBox = NewCheck(Texts.T("opt_osd"), s.ShowOsd);
            CheckBox[] checks = new CheckBox[] { autostartBox, linkedBox, wheelBox, osdBox };
            foreach (CheckBox c in checks)
            {
                c.Location = new Point(x, y);
                box.Controls.Add(c);
                contentWidth = Math.Max(contentWidth, TextWidth(c.Text) + S(26));
                y += S(26);
            }
            y += S(6);

            string wheelText = Texts.T("wheel_step");
            string hotkeyText = Texts.T("hotkey_step");
            int labelWidth = Math.Max(TextWidth(wheelText), TextWidth(hotkeyText));
            int inputX = x + labelWidth + S(10);

            wheelStep = NewNumber(s.WheelStep, 1, 25);
            AddNumberRow(box, wheelText, wheelStep, x, inputX, y);
            y += S(30);

            hotkeyStep = NewNumber(s.HotkeyStep, 1, 25);
            AddNumberRow(box, hotkeyText, hotkeyStep, x, inputX, y);
            y += S(30);

            contentWidth = Math.Max(contentWidth, inputX - x + S(58) + S(24));
            box.Size = new Size(contentWidth + 2 * x, y + S(8));
            return box;
        }

        private void AddNumberRow(Control parent, string text, NumericUpDown number, int labelX, int inputX, int y)
        {
            Label label = NewLabel(text);
            label.Location = new Point(labelX, y + S(4));
            number.Location = new Point(inputX, y);
            Label unit = NewLabel("%");
            unit.Location = new Point(inputX + number.Width + S(4), y + S(4));
            parent.Controls.Add(label);
            parent.Controls.Add(number);
            parent.Controls.Add(unit);
        }

        private GroupBox BuildHotkeys()
        {
            Settings s = app.Settings;
            GroupBox box = NewGroup(Texts.T("grp_hotkeys"));

            preset1 = NewNumber(s.Preset1, 0, 100);
            preset2 = NewNumber(s.Preset2, 0, 100);

            List<KeyRow> rows = new List<KeyRow>();
            rows.Add(Row(Texts.T("hk_up_all"), null, Settings.HotkeyName("up", Settings.AllTarget)));
            rows.Add(Row(Texts.T("hk_down_all"), null, Settings.HotkeyName("down", Settings.AllTarget)));
            rows.Add(Row(Texts.T("hk_preset"), preset1, Settings.HotkeyName("preset1", Settings.AllTarget)));
            rows.Add(Row(Texts.T("hk_preset"), preset2, Settings.HotkeyName("preset2", Settings.AllTarget)));
            List<MonitorChannel> supported = app.SupportedChannels();
            if (supported.Count > 1)
            {
                foreach (MonitorChannel c in supported)
                {
                    rows.Add(Row(Texts.F("hk_up_one", c.Device.Name), null, Settings.HotkeyName("up", c.Device.Id)));
                    rows.Add(Row(Texts.F("hk_down_one", c.Device.Name), null, Settings.HotkeyName("down", c.Device.Id)));
                }
            }

            int x = S(12);
            int labelWidth = 0;
            foreach (KeyRow r in rows)
            {
                labelWidth = Math.Max(labelWidth, TextWidth(r.Text));
            }
            int numberX = x + labelWidth + S(10);
            int boxX = numberX + S(58) + S(26);
            int boxWidth = S(180);
            int rowHeight = S(30);

            // The rows live in their own panel so that a long list of monitors can scroll.
            Panel host = new Panel();
            host.Font = uiFont;
            int y = 0;
            foreach (KeyRow r in rows)
            {
                Label label = NewLabel(r.Text);
                label.Location = new Point(x, y + S(4));
                host.Controls.Add(label);
                if (r.Number != null)
                {
                    r.Number.Location = new Point(numberX, y);
                    Label unit = NewLabel("%");
                    unit.Location = new Point(numberX + r.Number.Width + S(4), y + S(4));
                    host.Controls.Add(r.Number);
                    host.Controls.Add(unit);
                }
                HotkeyBox hk = new HotkeyBox();
                hk.Font = uiFont;
                hk.Width = boxWidth;
                hk.Location = new Point(boxX, y);
                hk.Value = s.GetHotkey(r.Name);
                host.Controls.Add(hk);
                boxes.Add(new KeyValuePair<string, HotkeyBox>(r.Name, hk));
                labels[r.Name] = r.Number != null ? (r.Text + " " + (int)r.Number.Value + " %") : r.Text;
                y += rowHeight;
            }

            int hostWidth = boxX + boxWidth + x;
            int maxHeight = Math.Max(S(150), Screen.PrimaryScreen.WorkingArea.Height - S(440));
            if (y > maxHeight)
            {
                host.AutoScroll = true;
                host.Size = new Size(hostWidth + SystemInformation.VerticalScrollBarWidth, maxHeight);
            }
            else
            {
                host.Size = new Size(hostWidth, y);
            }
            host.Location = new Point(0, S(24));
            box.Controls.Add(host);

            string hintText = Texts.T("hk_hint");
            int hintWidth = host.Width - 2 * x;
            Size hintSize = TextRenderer.MeasureText(hintText, uiFont, new Size(hintWidth, 0), TextFormatFlags.WordBreak);
            Label hint = new Label();
            hint.Font = uiFont;
            hint.Text = hintText;
            hint.AutoSize = false;
            hint.ForeColor = SystemColors.GrayText;
            hint.Location = new Point(x, host.Bottom + S(6));
            hint.Size = new Size(hintWidth, hintSize.Height + S(4));
            box.Controls.Add(hint);

            box.Size = new Size(host.Width, hint.Bottom + S(8));
            return box;
        }

        private static KeyRow Row(string text, NumericUpDown number, string name)
        {
            KeyRow r = new KeyRow();
            r.Text = text;
            r.Number = number;
            r.Name = name;
            return r;
        }

        private void OnOk(object sender, EventArgs e)
        {
            foreach (KeyValuePair<string, HotkeyBox> kv in boxes)
            {
                kv.Value.BackColor = SystemColors.Window;
            }

            // The same combination must not be used twice.
            bool duplicate = false;
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    Hotkey a = boxes[i].Value.Value;
                    Hotkey b = boxes[j].Value.Value;
                    if (!a.IsEmpty && a.Same(b))
                    {
                        boxes[i].Value.BackColor = Color.MistyRose;
                        boxes[j].Value.BackColor = Color.MistyRose;
                        duplicate = true;
                    }
                }
            }
            if (duplicate)
            {
                MessageBox.Show(this, Texts.T("hk_duplicate"), Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Settings s = app.Settings;
            s.Linked = linkedBox.Checked;
            s.TrayWheel = wheelBox.Checked;
            s.ShowOsd = osdBox.Checked;
            s.WheelStep = (int)wheelStep.Value;
            s.HotkeyStep = (int)hotkeyStep.Value;
            s.Preset1 = (int)preset1.Value;
            s.Preset2 = (int)preset2.Value;
            foreach (KeyValuePair<string, HotkeyBox> kv in boxes)
            {
                s.SetHotkey(kv.Key, kv.Value.Value);
            }

            if (autostartBox.Checked != autostartInitial)
            {
                Autostart.Set(autostartBox.Checked);
                autostartInitial = Autostart.IsEnabled();
            }

            List<string> failed = app.CommitSettings();
            StringBuilder sb = new StringBuilder(Texts.T("hk_failed"));
            sb.AppendLine();
            bool anyShown = false;
            foreach (KeyValuePair<string, HotkeyBox> kv in boxes)
            {
                if (failed.Contains(kv.Key))
                {
                    kv.Value.BackColor = Color.MistyRose;
                    sb.AppendLine();
                    sb.Append(labels[kv.Key] + ":  " + kv.Value.Value.Display());
                    anyShown = true;
                }
            }
            if (anyShown)
            {
                // Keep the window open so the refused combinations can be changed.
                app.SuspendHotkeys();
                MessageBox.Show(this, sb.ToString(), Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Close();
        }
    }
}
