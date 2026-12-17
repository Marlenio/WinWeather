// WinWeather
// Copyright (c) 2026 Mario Lener
// SPDX-License-Identifier: Apache-2.0
//
// Developed with the assistance of Artificial Intelligence (AI).
//
// Licensed under the Apache License, Version 2.0.
// https://www.apache.org/licenses/LICENSE-2.0

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Net;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace WinWeather
{
    static class Program
    {
        // Names for single-instance (per-user scope)
        private const string MutexName = "WinWeather_SingleInstance";
        private const string ShowEventName = "WinWeather_Show";

        [STAThread]
        static void Main()
        {
            // Single instance: if already running, do not start a second copy.
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // Ask the active instance to show itself, then exit.
                    try
                    {
                        using (EventWaitHandle show = EventWaitHandle.OpenExisting(ShowEventName))
                            show.Set();
                    }
                    catch { }
                    return;
                }

                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    MainForm form = new MainForm();
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        while (true)
                        {
                            show.WaitOne();
                            try { form.BeginInvoke((Action)form.ShowWindow); } catch { }
                        }
                    });
                    Application.Run(form);
                }
            }
        }
    }

    public class MainForm : Form
    {
        private readonly ContextMenuStrip _menu;

        // Weather data (7 days: today + 6)
        private string[] _dayNames;
        private string[] _dates;
        private int[] _codes;
        private double[] _tmax;
        private double[] _tmin;
        private string _place = "";
        private string _error = "";
        private bool _loading = true;

        // Window dragging
        private bool _dragging;
        private Point _dragStart;

        // Tray bar: sun icon, click shows/hides the window
        private NotifyIcon _tray;
        private bool _startHidden = true;
        private bool _hasSavedPos; // true if the user moved the window
        private DateTime _menuClosedAt = DateTime.MinValue; // for toggling the tray menu

        // Manually selected location (null = automatic via IP)
        private string _placeName = null;
        private double _placeLat, _placeLon;

        public MainForm()
        {
            Text = "WinWeather";
            Icon = CreateSunIcon(); // same sun icon as the tray bar (also in the taskbar)
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(660, 120);
            Location = LoadPosition(); // saved position, otherwise above the tray icon
            BackColor = Color.Magenta; // key color: becomes transparent
            ShowInTaskbar = true;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = LoadTopMost(); // restore "always on top" preference
            LoadSavedLocation();

            _menu = new ContextMenuStrip();

            // Transparency slider: 0-100 scale (0 = opaque, 100 = most transparent)
            var labelItem = new ToolStripMenuItem("Trasparenza finestra: 20%") { Enabled = false };
            var slider = new TrackBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = 20,
                TickStyle = TickStyle.None,
                AutoSize = false,
                Width = 190,
                Height = 28
            };
            slider.ValueChanged += (s, e) =>
            {
                // Map 0-100 to alpha 255-50 (never fully invisible)
                byte alpha = (byte)(255 - slider.Value * 205 / 100);
                SetLayeredWindowAttributes(Handle, 0x00FF00FF, alpha, 0x1 | 0x2);
                labelItem.Text = "Trasparenza finestra: " + slider.Value + "%";
            };
            var sliderHost = new ToolStripControlHost(slider) { AutoSize = false, Width = 200, Height = 32 };

            // Toggleable item for auto-start with Windows
            var autoStartItem = new ToolStripMenuItem("Avvio automatico")
            {
                CheckOnClick = true,
                Checked = AutoStartEnabled()
            };
            autoStartItem.Click += (s, e) => SetAutoStart(autoStartItem.Checked);

            // Location picker: choose a specific place via Open-Meteo geocoding
            var placeItem = new ToolStripMenuItem("Scegli località…");
            placeItem.Click += (s, e) => ShowLocationDialog();

            // Toggleable item: keep the window always on top of other windows
            var topMostItem = new ToolStripMenuItem("Sempre in primo piano")
            {
                CheckOnClick = true,
                Checked = LoadTopMost()
            };
            topMostItem.Click += (s, e) => { TopMost = topMostItem.Checked; SaveTopMost(topMostItem.Checked); };

            // Info item: shows the release number
            var infoItem = new ToolStripMenuItem("Info");
            infoItem.Click += (s, e) => MessageBox.Show(
                "WinWeather\nRelease 1.1.0\nMeteo: Open-Meteo",
                "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);

            var exitItem = new ToolStripMenuItem("Esci");
            exitItem.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            exitItem.Click += (s, e) =>
            {
                if (_tray != null) _tray.Visible = false;
                Application.Exit();
            };

            _menu.Items.Add(labelItem);
            _menu.Items.Add(sliderHost);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(autoStartItem);
            _menu.Items.Add(placeItem);
            _menu.Items.Add(topMostItem);
            _menu.Items.Add(infoItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exitItem);

            MouseDown += Panel_MouseDown;
            MouseMove += Panel_MouseMove;
            MouseUp += Panel_MouseUp;
            Paint += Form_Paint;

            // Sun icon in the tray bar: click = shows/hides the window
            _tray = new NotifyIcon
            {
                Icon = CreateSunIcon(),
                Text = "WinWeather",
                Visible = true
            };
            // Left click = shows/hides window; right click = menu
            _tray.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) ToggleWindow();
                else if (e.Button == MouseButtons.Right)
                {
                    // Right click again with the menu open: closes it.
                    // If the menu just closed (same click), do not reopen it.
                    bool justClosed = (DateTime.Now - _menuClosedAt).TotalMilliseconds < 500;
                    if (_menu.Visible) _menu.Close();
                    else if (!justClosed) { _menu.Show(Cursor.Position); _menu.Focus(); SetForegroundWindow(_menu.Handle); }
                }
            };
            _menu.Closed += (s, e) => _menuClosedAt = DateTime.Now;
            // ESC closes the menu
            _menu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) _menu.Close(); };

            // At startup the app starts minimized to the tray: the window is not shown
            FetchWeather();
        }

        // Prevents the initial window show (starts in the tray bar)
        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden && value) value = false;
            base.SetVisibleCore(value);
        }

        // Shows the window (used when a second launch is attempted)
        public void ShowWindow()
        {
            _startHidden = false;
            if (!Visible)
            {
                if (!_hasSavedPos) Location = ComputeTrayAnchorPosition();
                Show();
                WindowState = FormWindowState.Normal;
            }
            Activate();
        }

        private void ToggleWindow()
        {
            _startHidden = false;
            if (Visible)
            {
                Hide();
            }
            else
            {
                // If never moved by the user: reappears above the sun icon in the tray bar
                if (!_hasSavedPos) Location = ComputeTrayAnchorPosition();
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
            }
        }

        // Sun icon drawn with GDI+ (style of the widget's weather icons)
        private static Icon CreateSunIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawSun(g, 16, 16, 7);
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED: required by UpdateLayeredWindow
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Magenta color key (transparent rounded corners) + uniform alpha (glass effect)
            SetLayeredWindowAttributes(Handle, 0x00FF00FF, 215, 0x1 | 0x2); // LWA_COLORKEY | LWA_ALPHA
        }

        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, int crKey, byte bAlpha, int dwFlags);

        private void Form_Paint(object sender, PaintEventArgs e)
        {
            RenderWidget(e.Graphics);
        }

        // ---------- Weather retrieval ----------

        private void FetchWeather()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                double lat, lon;
                string place;
                if (_placeName != null)
                {
                    // Manually selected location
                    lat = _placeLat; lon = _placeLon; place = _placeName;
                }
                else
                {
                    lat = 41.8919; lon = 12.5113; // fallback: Rome
                    place = "Roma";
                    try
                    {
                        string geo = Download("https://ipapi.co/json/");
                        string city = MatchValue(geo, "city");
                        string la = MatchValue(geo, "latitude");
                        string lo = MatchValue(geo, "longitude");
                        if (city != null && city.Length > 0) place = city;
                        double tmp;
                        if (la != null && double.TryParse(la, NumberStyles.Any, CultureInfo.InvariantCulture, out tmp)) lat = tmp;
                        if (lo != null && double.TryParse(lo, NumberStyles.Any, CultureInfo.InvariantCulture, out tmp)) lon = tmp;
                    }
                    catch { /* keep fallback */ }
                }

                try
                {
                    string url = string.Format(CultureInfo.InvariantCulture,
                        "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}" +
                        "&daily=weather_code,temperature_2m_max,temperature_2m_min" +
                        "&forecast_days=7&timezone=auto", lat, lon);
                    string json = Download(url);

                    _dayNames = ExtractArray(json, "time");
                    _codes = ExtractInts(json, "weather_code");
                    _tmax = ExtractDoubles(json, "temperature_2m_max");
                    _tmin = ExtractDoubles(json, "temperature_2m_min");

                    var ci = new CultureInfo("it-IT");
                    var names = new string[_dayNames.Length];
                    var dates = new string[_dayNames.Length];
                    for (int i = 0; i < _dayNames.Length; i++)
                    {
                        DateTime d;
                        if (DateTime.TryParse(_dayNames[i], out d))
                        {
                            names[i] = i == 0 ? "Oggi" : ci.DateTimeFormat.GetAbbreviatedDayName(d.DayOfWeek);
                            dates[i] = d.ToString("dd/MM", ci);
                        }
                        else { names[i] = _dayNames[i]; dates[i] = ""; }
                    }
                    _dayNames = names;
                    _dates = dates;
                    _place = place;
                    _loading = false;
                }
                catch (Exception ex)
                {
                    _error = "Meteo non disponibile: " + ex.Message;
                    _loading = false;
                }
                finally
                {
                    // At startup the window is hidden: the handle may not exist yet
                    if (IsHandleCreated)
                        BeginInvoke((MethodInvoker)delegate { Invalidate(); });
                }
            });
        }

        private static string Download(string url)
        {
            using (var wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "WinWeather/1.1");
                return wc.DownloadString(url);
            }
        }

        private static string MatchValue(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static string[] ExtractArray(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (!m.Success) return new string[0];
            var raw = m.Groups[1].Value.Split(',');
            var list = new System.Collections.Generic.List<string>();
            foreach (var item in raw)
            {
                var v = item.Trim().Trim('"');
                if (v.Length > 0) list.Add(v);
            }
            return list.ToArray();
        }

        private static int[] ExtractInts(string json, string key)
        {
            var parts = ExtractArray(json, key);
            var list = new System.Collections.Generic.List<int>();
            foreach (var p in parts)
            {
                int v;
                if (int.TryParse(p, out v)) list.Add(v);
            }
            return list.ToArray();
        }

        private static double[] ExtractDoubles(string json, string key)
        {
            var parts = ExtractArray(json, key);
            var list = new System.Collections.Generic.List<double>();
            foreach (var p in parts)
            {
                double v;
                if (double.TryParse(p, NumberStyles.Any, CultureInfo.InvariantCulture, out v)) list.Add(v);
            }
            return list.ToArray();
        }

        // ---------- Weather descriptions (WMO codes) ----------

        private static string Describe(int code)
        {
            if (code == 0) return "Sereno";
            if (code == 1) return "Poco nuvoloso";
            if (code == 2) return "Parz. nuvoloso";
            if (code == 3) return "Nuvoloso";
            if (code == 45 || code == 48) return "Nebbia";
            if (code >= 51 && code <= 57) return "Pioviggine";
            if (code >= 61 && code <= 65) return "Pioggia";
            if (code >= 66 && code <= 67) return "Pioggia gelata";
            if (code >= 71 && code <= 77) return "Neve";
            if (code == 80 || code == 81) return "Rovesci";
            if (code == 82) return "Rovesci forti";
            if (code == 85 || code == 86) return "Rovesci di neve";
            if (code >= 95) return "Temporale";
            return "Variabile";
        }

        // ---------- Drawing ----------

        private void RenderWidget(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            // Semi-transparent rounded background
            var rect = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            using (var path = RoundedRect(rect, 18))
            using (var bg = new SolidBrush(Color.FromArgb(255, 22, 26, 38)))
            using (var border = new Pen(Color.FromArgb(110, 140, 180), 1.5f))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }

            if (_loading)
            {
                DrawCentered(g, "Caricamento previsioni…", 50);
                return;
            }
            if (_error != null && _error.Length > 0)
            {
                DrawCentered(g, _error, 50);
                return;
            }
            if (_codes == null || _codes.Length == 0)
            {
                DrawCentered(g, "Nessun dato disponibile", 50);
                return;
            }

            // Header
            using (var titleFont = new Font("Segoe UI Semibold", 9.5F))
            using (var titleBrush = new SolidBrush(Color.White))
            using (var subFont = new Font("Segoe UI", 7.5F))
            using (var subBrush = new SolidBrush(Color.FromArgb(160, 175, 200)))
            {
                g.DrawString("WinWeather", titleFont, titleBrush, 16, 6);
                string sub = _place + "  ·  " + DateTime.Now.ToString("dddd d MMMM", new CultureInfo("it-IT"));
                var subSize = g.MeasureString(sub, subFont);
                g.DrawString(sub, subFont, subBrush, ClientSize.Width - 16 - subSize.Width, 9);
            }

            // Day columns
            int n = Math.Min(7, _codes.Length);
            int colWidth = (ClientSize.Width - 24) / n;
            int top = 28;

            using (var dayFont = new Font("Segoe UI Semibold", 8.5F))
            using (var dateFont = new Font("Segoe UI", 7F))
            using (var tempFont = new Font("Segoe UI Semibold", 9F))
            using (var dayBrush = new SolidBrush(Color.White))
            using (var dateBrush = new SolidBrush(Color.FromArgb(150, 165, 190)))
            using (var maxBrush = new SolidBrush(Color.FromArgb(255, 210, 90)))
            using (var minBrush = new SolidBrush(Color.FromArgb(130, 180, 230)))
            using (var sepPen = new Pen(Color.FromArgb(50, 70, 100), 1f))
            {
                for (int i = 0; i < n; i++)
                {
                    int x = 12 + i * colWidth;
                    var center = new PointF(x + colWidth / 2f, 0);

                    // Day name
                    var daySize = g.MeasureString(_dayNames[i], dayFont);
                    g.DrawString(_dayNames[i], dayFont, dayBrush, center.X - daySize.Width / 2, top);
                    // Date
                    var dateSize = g.MeasureString(_dates[i], dateFont);
                    g.DrawString(_dates[i], dateFont, dateBrush, center.X - dateSize.Width / 2, top + 14);

                    // Icon
                    var iconRect = new RectangleF(x + colWidth / 2f - 16, top + 28, 32, 32);
                    DrawIcon(g, _codes[i], iconRect);

                    // Temperatures
                    string tmax = Math.Round(_tmax[i]).ToString("0") + "°";
                    string tmin = Math.Round(_tmin[i]).ToString("0") + "°";
                    var tSize = g.MeasureString(tmax + " / " + tmin, tempFont);
                    float tx = center.X - tSize.Width / 2;
                    g.DrawString(tmax, tempFont, maxBrush, tx, top + 62);
                    float wMax = g.MeasureString(tmax, tempFont).Width;
                    g.DrawString(" / ", tempFont, dateBrush, tx + wMax, top + 62);
                    float wSep = g.MeasureString(" / ", tempFont).Width;
                    g.DrawString(tmin, tempFont, minBrush, tx + wMax + wSep, top + 62);

                    // Vertical separator
                    if (i > 0)
                        g.DrawLine(sepPen, x - 1, top + 2, x - 1, top + 78);
                }
            }

            // Context menu hint
            using (var hintFont = new Font("Segoe UI", 6.5F))
            using (var hintBrush = new SolidBrush(Color.FromArgb(110, 125, 150)))
                g.DrawString("Trascina per spostare · Menu: tasto destro sull'icona tray", hintFont, hintBrush, 16, ClientSize.Height - 14);
        }

        private void DrawCentered(Graphics g, string text, float y)
        {
            using (var f = new Font("Segoe UI", 10F))
            using (var b = new SolidBrush(Color.White))
            {
                var s = g.MeasureString(text, f);
                g.DrawString(text, f, b, (ClientSize.Width - s.Width) / 2, y);
            }
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // ---------- Weather icons (drawn with GDI+) ----------

        private static void DrawIcon(Graphics g, int code, RectangleF r)
        {
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;

            if (code == 0)
            {
                DrawSun(g, cx, cy, r.Width * 0.32f);
                return;
            }
            if (code == 1 || code == 2)
            {
                DrawSun(g, r.X + r.Width * 0.32f, r.Y + r.Height * 0.30f, r.Width * 0.20f);
                DrawCloud(g, cx + r.Width * 0.05f, cy + r.Height * 0.10f, r.Width * 0.62f, Color.FromArgb(225, 230, 240));
                return;
            }
            if (code == 3)
            {
                DrawCloud(g, cx, cy, r.Width * 0.70f, Color.FromArgb(170, 180, 195));
                return;
            }
            if (code == 45 || code == 48)
            {
                DrawCloud(g, cx, cy - r.Height * 0.10f, r.Width * 0.62f, Color.FromArgb(170, 180, 195));
                using (var pen = new Pen(Color.FromArgb(150, 160, 175), 2f))
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float y = cy + r.Height * (0.18f + i * 0.12f);
                        g.DrawLine(pen, cx - r.Width * 0.28f, y, cx + r.Width * 0.28f, y);
                    }
                }
                return;
            }

            // Rain, snow, thunderstorm: cloud + effects
            DrawCloud(g, cx, cy - r.Height * 0.12f, r.Width * 0.66f, Color.FromArgb(150, 165, 190));

            if ((code >= 51 && code <= 67) || code == 80 || code == 81 || code == 82)
            {
                using (var pen = new Pen(Color.FromArgb(90, 160, 240), 2.2f))
                {
                    int drops = (code == 82 || code == 65) ? 4 : 3;
                    for (int i = 0; i < drops; i++)
                    {
                        float x = cx - r.Width * 0.22f + i * (r.Width * 0.44f / Math.Max(1, drops - 1));
                        g.DrawLine(pen, x, cy + r.Height * 0.14f, x - 3, cy + r.Height * 0.34f);
                    }
                }
            }
            else if ((code >= 71 && code <= 77) || code == 85 || code == 86)
            {
                using (var pen = new Pen(Color.White, 1.8f))
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float x = cx - r.Width * 0.20f + i * (r.Width * 0.20f);
                        float y = cy + r.Height * 0.24f;
                        float s = 4f;
                        g.DrawLine(pen, x - s, y - s, x + s, y + s);
                        g.DrawLine(pen, x - s, y + s, x + s, y - s);
                        g.DrawLine(pen, x, y - s - 1, x, y + s + 1);
                    }
                }
            }
            else if (code >= 95)
            {
                // Lightning bolt
                var pts = new PointF[]
                {
                    new PointF(cx + 2, cy + r.Height * 0.08f),
                    new PointF(cx - 6, cy + r.Height * 0.26f),
                    new PointF(cx + 1, cy + r.Height * 0.26f),
                    new PointF(cx - 3, cy + r.Height * 0.44f),
                    new PointF(cx + 8, cy + r.Height * 0.20f),
                    new PointF(cx + 1, cy + r.Height * 0.20f),
                    new PointF(cx + 7, cy + r.Height * 0.08f)
                };
                using (var b = new SolidBrush(Color.FromArgb(255, 210, 60)))
                    g.FillPolygon(b, pts);
            }
        }

        private static void DrawSun(Graphics g, float cx, float cy, float radius)
        {
            using (var b = new SolidBrush(Color.FromArgb(255, 205, 70)))
            using (var pen = new Pen(Color.FromArgb(255, 205, 70), 2.4f))
            {
                g.FillEllipse(b, cx - radius, cy - radius, radius * 2, radius * 2);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    float x1 = cx + (float)Math.Cos(a) * (radius + 3);
                    float y1 = cy + (float)Math.Sin(a) * (radius + 3);
                    float x2 = cx + (float)Math.Cos(a) * (radius + 8);
                    float y2 = cy + (float)Math.Sin(a) * (radius + 8);
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }
        }

        private static void DrawCloud(Graphics g, float cx, float cy, float width, Color color)
        {
            using (var b = new SolidBrush(color))
            {
                float h = width * 0.38f;
                g.FillEllipse(b, cx - width * 0.50f, cy - h * 0.10f, width * 0.45f, h);
                g.FillEllipse(b, cx - width * 0.22f, cy - h * 0.55f, width * 0.50f, h * 1.3f);
                g.FillEllipse(b, cx + width * 0.05f, cy - h * 0.25f, width * 0.45f, h);
                g.FillRectangle(b, cx - width * 0.45f, cy + h * 0.35f, width * 0.92f, h * 0.45f);
            }
        }

        // ---------- Interaction ----------

        private void Panel_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragStart = e.Location;
            }
        }

        private void Panel_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                Location = new Point(Location.X + e.X - _dragStart.X, Location.Y + e.Y - _dragStart.Y);
            }
        }

        private void Panel_MouseUp(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                SavePosition(); // store the new position (registry)
            }
        }

        // ---------- Location picker (Open-Meteo geocoding) ----------

        // Opens the location dialog; on confirmation saves the choice and refreshes the forecast
        private void ShowLocationDialog()
        {
            using (var dlg = new LocationForm())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (dlg.SelectedPlace != null)
                {
                    LocationForm.Place p = dlg.SelectedPlace.Value;
                    _placeName = p.Name;
                    _placeLat = p.Lat;
                    _placeLon = p.Lon;
                    SaveLocation(_placeName, _placeLat, _placeLon);
                }
                else
                {
                    _placeName = null; // back to automatic (IP) location
                    ClearLocation();
                }
                _loading = true;
                _error = "";
                if (IsHandleCreated) Invalidate();
                FetchWeather();
            }
        }

        // Parse geocoding results: each result object is flat (no nesting).
        // Note: latitude/longitude are numbers (unquoted), name/country are strings.
        private static string[][] ParseGeocoding(string json)
        {
            var list = new System.Collections.Generic.List<string[]>();
            foreach (Match m in Regex.Matches(json, "\\{[^{}]*\\}"))
            {
                string name = MatchValue(m.Value, "name");
                string la = MatchNumber(m.Value, "latitude");
                string lo = MatchNumber(m.Value, "longitude");
                if (name == null || la == null || lo == null) continue;
                string country = MatchValue(m.Value, "country");
                list.Add(new string[] { name, la, lo, country ?? "" });
            }
            return list.ToArray();
        }

        // Extracts a numeric JSON value (with or without quotes)
        private static string MatchNumber(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"?(-?[0-9.]+)\"?");
            return m.Success ? m.Groups[1].Value : null;
        }

        // Small dialog: search a place via the Open-Meteo geocoding API
        private class LocationForm : Form
        {
            public struct Place { public string Name; public double Lat; public double Lon; }
            public Place? SelectedPlace; // null + UseAuto = back to IP location
            public bool UseAuto;

            private readonly TextBox _search;
            private readonly ListBox _list;
            private string[][] _results; // name, lat, lon, country

            public LocationForm()
            {
                Text = "Scegli località";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                StartPosition = FormStartPosition.CenterParent;
                ClientSize = new Size(360, 290);
                ShowInTaskbar = false;

                var label = new Label { Text = "Cerca una località:", Location = new Point(12, 12), AutoSize = true };
                _search = new TextBox { Location = new Point(12, 32), Width = 262 };
                var searchBtn = new Button { Text = "Cerca", Location = new Point(280, 30), Size = new Size(68, 26) };
                _list = new ListBox { Location = new Point(12, 64), Size = new Size(336, 160) };
                var autoBtn = new Button { Text = "Località automatica (IP)", Location = new Point(12, 234), Size = new Size(200, 28) };
                var cancelBtn = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel, Location = new Point(278, 234), Size = new Size(70, 28) };

                searchBtn.Click += (s, e) => Search();
                _search.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) Search(); };
                autoBtn.Click += (s, e) => { UseAuto = true; DialogResult = DialogResult.OK; Close(); };
                _list.DoubleClick += (s, e) => ConfirmSelection();

                Controls.Add(label);
                Controls.Add(_search);
                Controls.Add(searchBtn);
                Controls.Add(_list);
                Controls.Add(autoBtn);
                Controls.Add(cancelBtn);
                AcceptButton = searchBtn;
                CancelButton = cancelBtn;
            }

            private void Search()
            {
                string query = _search.Text.Trim();
                if (query.Length == 0) return;
                _results = null;
                _list.Items.Clear();
                _list.Items.Add("Ricerca in corso…");
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string[][] results = null;
                    try
                    {
                        string url = "https://geocoding-api.open-meteo.com/v1/search?name=" +
                            Uri.EscapeDataString(query) + "&count=10&language=it&format=json";
                        results = ParseGeocoding(Download(url));
                    }
                    catch { }
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _list.Items.Clear();
                            if (results == null || results.Length == 0)
                            {
                                _list.Items.Add("Nessun risultato");
                            }
                            else
                            {
                                _results = results;
                                foreach (var r in results)
                                    _list.Items.Add(r[0] + (r[3].Length > 0 ? " (" + r[3] + ")" : ""));
                            }
                        });
                    }
                    catch { }
                });
            }

            private void ConfirmSelection()
            {
                int i = _list.SelectedIndex;
                if (_results == null || i < 0 || i >= _results.Length) return;
                SelectedPlace = new Place
                {
                    Name = _results[i][0],
                    Lat = double.Parse(_results[i][1], CultureInfo.InvariantCulture),
                    Lon = double.Parse(_results[i][2], CultureInfo.InvariantCulture)
                };
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        // ---------- Window position and auto-start ----------

        private static readonly string SettingsPath = "Software\\WinWeather";
        private const string RunPath = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        private const string AppName = "WinWeather";

        private Point LoadPosition()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsPath))
                {
                    if (k != null && k.GetValue("X") != null && k.GetValue("Y") != null)
                    {
                        _hasSavedPos = true;
                        var wa = Screen.PrimaryScreen.WorkingArea;
                        int x = (int)(int)k.GetValue("X");
                        int y = (int)(int)k.GetValue("Y");
                        // if the resolution changed, keep the window fully visible
                        x = Math.Max(wa.Left, Math.Min(x, wa.Right - ClientSize.Width));
                        y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - ClientSize.Height));
                        return new Point(x, y);
                    }
                }
            }
            catch { /* use the default */ }
            return ComputeTrayAnchorPosition();
        }

        private void SavePosition()
        {
            _hasSavedPos = true;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(SettingsPath))
                {
                    k.SetValue("X", Location.X, RegistryValueKind.DWord);
                    k.SetValue("Y", Location.Y, RegistryValueKind.DWord);
                }
            }
            catch { /* not critical */ }
        }

        // Position above the sun icon in the tray bar (notification area),
        // with clamping: the window always stays fully visible,
        // even at low resolutions or with the icon close to the right edge.
        private Point ComputeTrayAnchorPosition()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            int right = wa.Right;
            int top = wa.Bottom; // top edge of the taskbar
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                IntPtr notify = tray != IntPtr.Zero
                    ? FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null) : IntPtr.Zero;
                IntPtr toolbar = notify != IntPtr.Zero
                    ? FindWindowEx(notify, IntPtr.Zero, "ToolbarWindow32", null) : IntPtr.Zero;
                RECT tr;
                if (toolbar != IntPtr.Zero && GetWindowRect(toolbar, out tr)
                    && tr.Right > tr.Left && tr.Bottom > tr.Top)
                {
                    right = tr.Right;
                    top = tr.Top;
                }
            }
            catch { /* fallback: bottom-right corner */ }

            int x = right - ClientSize.Width;
            int y = top - ClientSize.Height - 8;
            if (x < wa.Left) x = wa.Left;
            if (x > wa.Right - ClientSize.Width) x = wa.Right - ClientSize.Width;
            if (y < wa.Top) y = wa.Top;
            return new Point(x, y);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string cls, string title);

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr prev, string cls, string title);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        private static bool AutoStartEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunPath))
                    return k != null && k.GetValue(AppName) != null;
            }
            catch { return false; }
        }

        private static void SetAutoStart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunPath, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue(AppName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(AppName, false);
                }
            }
            catch { /* not critical */ }
        }

        // ---------- Saved location and always-on-top preference ----------

        // Restore the manually selected location (if any)
        private void LoadSavedLocation()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsPath))
                {
                    if (k == null) return;
                    string pn = k.GetValue("PlaceName") as string;
                    double la, lo;
                    if (pn != null && pn.Length > 0
                        && double.TryParse(k.GetValue("PlaceLat") as string, NumberStyles.Any, CultureInfo.InvariantCulture, out la)
                        && double.TryParse(k.GetValue("PlaceLon") as string, NumberStyles.Any, CultureInfo.InvariantCulture, out lo))
                    {
                        _placeName = pn;
                        _placeLat = la;
                        _placeLon = lo;
                    }
                }
            }
            catch { /* use automatic location */ }
        }

        private static void SaveLocation(string name, double lat, double lon)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(SettingsPath))
                {
                    k.SetValue("PlaceName", name, RegistryValueKind.String);
                    k.SetValue("PlaceLat", lat.ToString(CultureInfo.InvariantCulture), RegistryValueKind.String);
                    k.SetValue("PlaceLon", lon.ToString(CultureInfo.InvariantCulture), RegistryValueKind.String);
                }
            }
            catch { /* not critical */ }
        }

        private static void ClearLocation()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsPath, true))
                {
                    if (k == null) return;
                    k.DeleteValue("PlaceName", false);
                    k.DeleteValue("PlaceLat", false);
                    k.DeleteValue("PlaceLon", false);
                }
            }
            catch { /* not critical */ }
        }

        private static bool LoadTopMost()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsPath))
                    return k != null && "1".Equals(k.GetValue("TopMost") as string);
            }
            catch { return false; }
        }

        private static void SaveTopMost(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(SettingsPath))
                    k.SetValue("TopMost", on ? "1" : "0", RegistryValueKind.String);
            }
            catch { /* not critical */ }
        }

    }
}