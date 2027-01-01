// WinWeather
// Copyright (c) 2026 Mario Lener
// SPDX-License-Identifier: Apache-2.0
//
// Developed with the assistance of Artificial Intelligence (AI).
//
// Licensed under the Apache License, Version 2.0.
// https://www.apache.org/licenses/LICENSE-2.0

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WinWeather
{
    static class Program
    {
        // Names for single-instance (per-session scope)
        private const string MutexName = "WinWeather_SingleInstance";
        private const string ShowEventName = "WinWeather_Show";
        private const string ExitEventName = "WinWeather_Exit";

        [STAThread]
        static void Main(string[] args)
        {
            // The events are created BEFORE the mutex check: a second process can always
            // signal the running one, even if it starts while this one is still starting up.
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
            using (EventWaitHandle exit = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName))
            {
                bool createdNew;
                using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
                {
                    bool esci = args != null && Array.IndexOf(args, "--esci") >= 0;

                    if (!createdNew)
                    {
                        // Already running: ask it to show itself, or to close with "--esci".
                        if (esci) exit.Set(); else show.Set();
                        return;
                    }
                    if (esci) return; // no instance running: nothing to close

                    // Must run before any window is created. Prefer per-monitor DPI awareness
                    // on Windows 10/11 and fall back to system DPI awareness on older systems.
                    InitializeDpiAwareness();

                    // TLS 1.2, plus TLS 1.3 when the runtime supports it.
                    // SecurityProtocolType.SystemDefault must NOT be used: the setter accepts it,
                    // but the handshake then fails with "invalid SslProtocolType" on this runtime.
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; } catch { } // 12288 = TLS 1.3

                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);

                    // The widget must never die silently: failures go to the log file.
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += (s, e) => MainForm.Log("UI thread: " + e.Exception);
                    AppDomain.CurrentDomain.UnhandledException += (s, e) => MainForm.Log("Domain: " + e.ExceptionObject);

                    using (MainForm form = new MainForm(show, exit))
                        Application.Run(form);
                }
            }
        }

        private const int ProcessPerMonitorDpiAware = 2;

        private static void InitializeDpiAwareness()
        {
            try
            {
                if (SetProcessDpiAwareness(ProcessPerMonitorDpiAware) == 0) return;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }

            try
            {
                if (!SetProcessDPIAware())
                    MainForm.Log("DPI: SetProcessDPIAware failed (Win32 error " + Marshal.GetLastWin32Error() + ").");
            }
            catch (Exception ex) { MainForm.Log("DPI: " + ex.Message); }
        }

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int value);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDPIAware();
    }

    public class MainForm : Form
    {
        public const string Version = "1.2.2";

        // ---------- Registry / log ----------
        private static readonly string SettingsPath = "Software\\WinWeather";
        private const string RunPath = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        private const string AppName = "WinWeather";
        private static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinWeather", "log.txt");
        private static readonly object LogGate = new object();

        // ---------- Geometry: design values at 96 dpi, then scaled ----------
        private const int DesignWidth = 660;
        private const int DesignHeight = 120;
        private static float DpiScale = GetSystemScale();

        private static int S(float designValue) { return (int)Math.Round(designValue * DpiScale); }

        private static float GetSystemScale()
        {
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float dpi = g.DpiY;
                    if (dpi >= 96f) return dpi / 96f;
                }
            }
            catch { }
            return 1f;
        }

        // ---------- Cached GDI+ resources (created once, not per Paint) ----------
        private static Font FontTitle = new Font("Segoe UI Semibold", 9.5f * DpiScale);
        private static Font FontSub = new Font("Segoe UI", 7.5f * DpiScale);
        private static Font FontDay = new Font("Segoe UI Semibold", 8.5f * DpiScale);
        private static Font FontDate = new Font("Segoe UI", 7f * DpiScale);
        private static Font FontTemp = new Font("Segoe UI Semibold", 9f * DpiScale);
        private static Font FontHint = new Font("Segoe UI", 6.5f * DpiScale);
        private static Font FontCenter = new Font("Segoe UI", 10f * DpiScale);
        // Bold font for the "Esci" menu item: ToolStripItem does not own its font,
        // so it is created once here and released with the other resources.
        private static Font FontMenuExit = new Font("Segoe UI", 9F, FontStyle.Bold);

        // Single source of truth for the window colour: the fill and its outline use the
        // exact same colour, so the widget has no coloured frame around it (1.1.2).
        private static readonly Color ColorBg = Color.FromArgb(255, 22, 26, 38);
        private static readonly Brush BrushBg = new SolidBrush(ColorBg);
        // The outline is kept (it covers the anti-aliased seam of the rounded rect) but it
        // is painted with the window colour, so it is invisible against the background.
        private static Pen PenBorder = new Pen(ColorBg, 1.5f * DpiScale);
        private static readonly Brush BrushWhite = new SolidBrush(Color.White);
        private static readonly Brush BrushSub = new SolidBrush(Color.FromArgb(160, 175, 200));
        private static readonly Brush BrushDate = new SolidBrush(Color.FromArgb(150, 165, 190));
        private static readonly Brush BrushMax = new SolidBrush(Color.FromArgb(255, 210, 90));
        private static readonly Brush BrushMin = new SolidBrush(Color.FromArgb(130, 180, 230));
        private static readonly Brush BrushHint = new SolidBrush(Color.FromArgb(110, 125, 150));
        private static readonly Brush BrushWarn = new SolidBrush(Color.FromArgb(255, 176, 120));
        private static Pen PenSeparator = new Pen(Color.FromArgb(50, 70, 100), 1f * DpiScale);
        // GenericTypographic: no extra layout padding, so the centering is optically correct
        private static readonly StringFormat Typo = new StringFormat(StringFormat.GenericTypographic);
        // Italian culture for date formatting: created once, not on every paint.
        private static readonly CultureInfo ItCi = new CultureInfo("it-IT");

        // Recreates only the resources whose size depends on DPI. New resources are created
        // before the old ones are released, so a failed allocation does not leave null fields.
        private static void RecreateDpiResources(float scale)
        {
            if (scale <= 0f || Math.Abs(scale - DpiScale) < 0.001f) return;

            Font title = new Font("Segoe UI Semibold", 9.5f * scale);
            Font sub = new Font("Segoe UI", 7.5f * scale);
            Font day = new Font("Segoe UI Semibold", 8.5f * scale);
            Font date = new Font("Segoe UI", 7f * scale);
            Font temp = new Font("Segoe UI Semibold", 9f * scale);
            Font hint = new Font("Segoe UI", 6.5f * scale);
            Font center = new Font("Segoe UI", 10f * scale);
            Pen border = new Pen(ColorBg, 1.5f * scale);
            Pen separator = new Pen(Color.FromArgb(50, 70, 100), 1f * scale);

            FontTitle.Dispose();
            FontSub.Dispose();
            FontDay.Dispose();
            FontDate.Dispose();
            FontTemp.Dispose();
            FontHint.Dispose();
            FontCenter.Dispose();
            PenBorder.Dispose();
            PenSeparator.Dispose();

            DpiScale = scale;
            FontTitle = title;
            FontSub = sub;
            FontDay = day;
            FontDate = date;
            FontTemp = temp;
            FontHint = hint;
            FontCenter = center;
            PenBorder = border;
            PenSeparator = separator;
        }

        // Releases process-lifetime GDI resources during normal shutdown.
        private static void DisposeGdiResources()
        {
            if (FontTitle != null) FontTitle.Dispose();
            if (FontSub != null) FontSub.Dispose();
            if (FontDay != null) FontDay.Dispose();
            if (FontDate != null) FontDate.Dispose();
            if (FontTemp != null) FontTemp.Dispose();
            if (FontHint != null) FontHint.Dispose();
            if (FontCenter != null) FontCenter.Dispose();
            if (PenBorder != null) PenBorder.Dispose();
            if (PenSeparator != null) PenSeparator.Dispose();
            if (BrushBg != null) BrushBg.Dispose();
            if (BrushWhite != null) BrushWhite.Dispose();
            if (BrushSub != null) BrushSub.Dispose();
            if (BrushDate != null) BrushDate.Dispose();
            if (BrushMax != null) BrushMax.Dispose();
            if (BrushMin != null) BrushMin.Dispose();
            if (BrushHint != null) BrushHint.Dispose();
            if (BrushWarn != null) BrushWarn.Dispose();
            if (Typo != null) Typo.Dispose();
            if (FontMenuExit != null) FontMenuExit.Dispose();
        }

        // ---------- Layered window ----------
        // Color key = near-black. With magenta the anti-aliased edge of the rounded
        // rectangle was blended with magenta, and since those pixels are not exactly the
        // key colour they stayed visible: the widget looked outlined in pink/purple.
        // A near-black key blends with the dark background instead, so the outline has the
        // same colour as the window (1.1.2). Nothing in the widget ever draws RGB(1,1,1),
        // so no pixel of the content can become transparent by accident.
        private const int ColorKey = 0x00010101;   // COLORREF 0x00BBGGRR
        private static readonly Color ColorKeyRgb = Color.FromArgb(1, 1, 1);
        private const int LWA_COLORKEY = 0x1;
        private const int LWA_ALPHA = 0x2;

        // ---------- Menu / timers ----------
        private readonly ContextMenuStrip _menu;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly EventWaitHandle _showEvent;
        private readonly EventWaitHandle _exitEvent;

        // ---------- Weather state ----------
        // Immutable snapshot: built on the worker thread and published with ONE assignment,
        // so Paint can never see a half-updated set of arrays.
        private sealed class WeatherData
        {
            public readonly string[] DayNames;
            public readonly string[] Dates;
            public readonly int[] Codes;
            public readonly double[] Tmax;
            public readonly double[] Tmin;
            public readonly string Place;
            public WeatherData(string[] dayNames, string[] dates, int[] codes, double[] tmax, double[] tmin, string place)
            {
                DayNames = dayNames; Dates = dates; Codes = codes;
                Tmax = tmax; Tmin = tmin; Place = place;
            }
        }

        private volatile WeatherData _data;
        private volatile bool _loading = true;
        private volatile bool _fetching;
        private volatile bool _fetchPending;
        private int _fetchGeneration;
        private volatile string _error = "";
        private volatile int _refreshMinutes = 30;
        private long _nextFetchTicks;      // read/written through Interlocked
        // Monotonic clock for fetch scheduling: DateTime.Now jumps when the
        // system clock is adjusted, which could spam or stall periodic fetches.
        private static readonly Stopwatch Uptime = Stopwatch.StartNew();
        private string _trayTip;           // read/written through Interlocked

        // ---------- Window dragging ----------
        private bool _dragging;
        private Point _dragStart;
        private Point _dragStartLocation;

        // ---------- Tray bar ----------
        private NotifyIcon _tray;
        private bool _startHidden = true;
        private bool _hasSavedPos;              // true if the user moved the window
        private DateTime _menuClosedAt = DateTime.MinValue; // for toggling the tray menu

        // ---------- Preferences ----------
        private int _transparency = 20;         // 0 = opaque, 100 = most transparent
        private bool _settingsDirty;            // sliders save with a small delay

        // ---------- Manually selected location (null = automatic via IP) ----------
        private string _placeName = null;
        private double _placeLat, _placeLon;

        public MainForm(EventWaitHandle showEvent, EventWaitHandle exitEvent)
        {
            _showEvent = showEvent;
            _exitEvent = exitEvent;

            AutoScaleMode = AutoScaleMode.None; // the widget scales itself (see S())
            DoubleBuffered = true;              // no flicker while dragging

            _transparency = LoadTransparency();
            _refreshMinutes = LoadRefreshMinutes();

            Text = "WinWeather";
            Icon = CreateSunIcon(); // same sun icon as the tray bar (also in the taskbar)
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(S(DesignWidth), S(DesignHeight));
            Location = LoadPosition(); // saved position, otherwise above the tray icon
            BackColor = ColorKeyRgb; // key colour: the area outside the rounded rect becomes transparent
            ShowInTaskbar = true;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = LoadTopMost(); // restore "always on top" preference
            LoadSavedLocation();

            _menu = BuildMenu();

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
            _tray.MouseClick += Tray_MouseClick;

            // Single UI-thread pump: show/exit requests from a second instance, tray tip,
            // deferred settings save and the periodic refresh. No cross-thread control access.
            _pollTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _pollTimer.Tick += PollTimer_Tick;
            _pollTimer.Start();
        }

        // ---------- Context menu ----------
        private ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();

            // Transparency slider: 0-100 scale (0 = opaque, 100 = most transparent)
            var transparencyLabel = new ToolStripMenuItem("Trasparenza finestra: " + _transparency + "%") { Enabled = false };
            var transparencySlider = new TrackBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = _transparency,
                TickStyle = TickStyle.None,
                AutoSize = false,
                Width = 190,
                Height = 28
            };
            transparencySlider.ValueChanged += (s, e) =>
            {
                _transparency = transparencySlider.Value;
                transparencyLabel.Text = "Trasparenza finestra: " + _transparency + "%";
                ApplyTransparency();
                _settingsDirty = true; // written by the poll timer: one registry write, not one per pixel
            };
            var transparencyHost = new ToolStripControlHost(transparencySlider) { AutoSize = false, Width = 200, Height = 32 };

            // Automatic refresh slider: 5..60 minutes, steps of 5 minutes
            var refreshLabel = new ToolStripMenuItem("Aggiornamento automatico: " + _refreshMinutes + " min") { Enabled = false };
            var refreshSlider = new TrackBar
            {
                Minimum = 5,
                Maximum = 60,
                SmallChange = 5,
                LargeChange = 5,
                TickStyle = TickStyle.None,
                AutoSize = false,
                Width = 190,
                Height = 28
            };
            refreshSlider.Value = _refreshMinutes;
            refreshSlider.ValueChanged += (s, e) =>
            {
                // A mouse click on the groove can land on any value: snap it to the 5-minute grid.
                int v = SnapStep(refreshSlider.Value, 5, 60, 5);
                if (v != refreshSlider.Value) { refreshSlider.Value = v; return; } // re-enters and applies
                _refreshMinutes = v;
                refreshLabel.Text = "Aggiornamento automatico: " + v + " min";
                Interlocked.Exchange(ref _nextFetchTicks, (Uptime.Elapsed + TimeSpan.FromMinutes(v)).Ticks);
                _settingsDirty = true;
            };
            var refreshHost = new ToolStripControlHost(refreshSlider) { AutoSize = false, Width = 200, Height = 32 };

            // Toggleable item for auto-start with Windows
            var autoStartItem = new ToolStripMenuItem("Avvio automatico")
            {
                CheckOnClick = true,
                Checked = AutoStartEnabled()
            };
            autoStartItem.Click += (s, e) =>
            {
                SetAutoStart(autoStartItem.Checked);
                autoStartItem.Checked = AutoStartEnabled();
            };

            // Location picker: choose a specific place via Open-Meteo geocoding
            var placeItem = new ToolStripMenuItem("Scegli località…");
            placeItem.Click += (s, e) => ShowLocationDialog();

            // Toggleable item: keep the window always on top of other windows
            var topMostItem = new ToolStripMenuItem("Sempre in primo piano")
            {
                CheckOnClick = true,
                Checked = TopMost // reuse the value already applied, not a second registry read
            };
            topMostItem.Click += (s, e) => { TopMost = topMostItem.Checked; SaveTopMost(topMostItem.Checked); };

            // Manual refresh: useful right after picking a place or after a network failure
            var refreshNowItem = new ToolStripMenuItem("Aggiorna adesso");
            refreshNowItem.Click += (s, e) => { _loading = _data == null; StartFetch(); };

            // Info item: shows the release number
            var infoItem = new ToolStripMenuItem("Info");
            infoItem.Click += (s, e) => MessageBox.Show(
                "WinWeather\nRelease " + Version + "\nMeteo: Open-Meteo",
                "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);

            var exitItem = new ToolStripMenuItem("Esci");
            exitItem.Font = FontMenuExit;
            exitItem.Click += (s, e) => ExitApp();

            menu.Items.Add(transparencyLabel);
            menu.Items.Add(transparencyHost);
            menu.Items.Add(refreshLabel);
            menu.Items.Add(refreshHost);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(autoStartItem);
            menu.Items.Add(placeItem);
            menu.Items.Add(topMostItem);
            menu.Items.Add(refreshNowItem);
            menu.Items.Add(infoItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            menu.Closed += (s, e) => _menuClosedAt = DateTime.Now;
            // ESC closes the menu
            menu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) menu.Close(); };
            return menu;
        }

        private static int SnapStep(int value, int min, int max, int step)
        {
            int v = (value / step) * step;
            if (v < min) v = min;
            if (v > max) v = max;
            return v;
        }

        // ---------- Startup / visibility ----------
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
                RefreshDpiForCurrentScreen();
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
                RefreshDpiForCurrentScreen();
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
            }
        }

        private void ExitApp()
        {
            _pollTimer.Stop();
            if (_tray != null) _tray.Visible = false;
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _pollTimer.Stop();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
            if (_menu != null) _menu.Dispose();
            DisposeGdiResources();
            base.OnFormClosing(e);
        }

        // Runs on the UI thread: it can touch every control safely.
        private void PollTimer_Tick(object sender, EventArgs e)
        {
            // A second instance asked to show the window
            if (_showEvent.WaitOne(0, false)) ShowWindow();

            // "WinWeather.exe --esci": graceful exit (also used by the deployment scripts)
            if (_exitEvent.WaitOne(0, false)) { ExitApp(); return; }

            // Tray tooltip prepared by the worker thread
            string tip = Interlocked.Exchange(ref _trayTip, null);
            if (tip != null && _tray != null) _tray.Text = tip;

            // Deferred save of the sliders
            if (_settingsDirty)
            {
                _settingsDirty = false;
                SaveTransparency();
                SaveRefreshMinutes();
            }

            // Start a refresh queued while another request was still active.
            if (_fetchPending && !_fetching) { StartFetch(); return; }

            // Periodic refresh (also while the window is hidden in the tray)
            if (!_fetching && Uptime.ElapsedTicks >= Interlocked.Read(ref _nextFetchTicks)) StartFetch();
        }

        // ---------- Tray bar interaction ----------
        // Left click = shows/hides window; right click = menu
        private void Tray_MouseClick(object sender, MouseEventArgs e)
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
        }

        // ---------- Sun icon drawn with GDI+ ----------
        private static Icon CreateSunIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawSun(g, 16, 16, 7, 1f);
                // GetHicon() returns an unmanaged handle that Icon.FromHandle does NOT own:
                // clone the icon (the clone owns its own handle) and release the original.
                IntPtr hicon = bmp.GetHicon();
                try
                {
                    using (var tmp = Icon.FromHandle(hicon))
                        return (Icon)tmp.Clone();
                }
                finally { DestroyIcon(hicon); }
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED: required by the color key + alpha
                return cp;
            }
        }

        private const int WmDpiChanged = 0x02E0;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int left, top, right, bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x, y;
        }

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out int dpiX, out int dpiY);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, int flags);

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmDpiChanged)
            {
                try
                {
                    int dpi = m.WParam.ToInt32() & 0xFFFF;
                    if (dpi > 0)
                    {
                        RecreateDpiResources(dpi / 96f);
                        if (m.LParam != IntPtr.Zero)
                        {
                            var suggested = (NativeRect)Marshal.PtrToStructure(m.LParam, typeof(NativeRect));
                            Location = new Point(suggested.left, suggested.top);
                            ClientSize = new Size(
                                Math.Max(1, suggested.right - suggested.left),
                                Math.Max(1, suggested.bottom - suggested.top));
                        }
                        Invalidate();
                    }
                }
                catch (Exception ex) { Log("DPI change: " + ex.Message); }
            }
            base.WndProc(ref m);
        }

        // Re-check the DPI of the monitor under the window: WM_DPICHANGED is
        // delivered only to windows with a live handle, so a widget hidden in
        // the tray while the display scaling changed would otherwise keep the
        // old fonts and size until the next restart.
        private void RefreshDpiForCurrentScreen()
        {
            try
            {
                POINT pt = new POINT { x = Location.X, y = Location.Y };
                IntPtr hMonitor = MonitorFromPoint(pt, 2); // MONITOR_DEFAULTTONEAREST
                int dpiX, dpiY;
                if (hMonitor != IntPtr.Zero &&
                    GetDpiForMonitor(hMonitor, 0, out dpiX, out dpiY) == 0 && // MDT_EFFECTIVE_DPI
                    dpiX > 0 && Math.Abs(dpiX / 96f - DpiScale) >= 0.001f)
                {
                    RecreateDpiResources(dpiX / 96f);
                    ClientSize = new Size(S(DesignWidth), S(DesignHeight));
                    Invalidate();
                }
            }
            catch (Exception ex) { Log("DPI refresh: " + ex.Message); }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyLayeredWindowAttributes();
        }

        // Maps 0-100 to alpha 255-50 (never fully invisible)
        private static byte AlphaFor(int transparency) { return (byte)(255 - transparency * 205 / 100); }

        private void ApplyTransparency()
        {
            ApplyLayeredWindowAttributes();
        }

        private void ApplyLayeredWindowAttributes()
        {
            if (!IsHandleCreated) return;
            if (!SetLayeredWindowAttributes(Handle, ColorKey, AlphaFor(_transparency), LWA_COLORKEY | LWA_ALPHA))
                Log("Layered window: SetLayeredWindowAttributes failed (Win32 error " + Marshal.GetLastWin32Error() + ").");
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, int crKey, byte bAlpha, int dwFlags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private void Form_Paint(object sender, PaintEventArgs e)
        {
            RenderWidget(e.Graphics);
        }

        // ---------- Weather retrieval ----------
        private sealed class FetchTarget
        {
            public string Name;
            public double Lat;
            public double Lon;
            public int Generation;
        }

        private int CurrentFetchGeneration()
        {
            return Interlocked.CompareExchange(ref _fetchGeneration, 0, 0);
        }

        private void StartFetch()
        {
            if (_fetching)
            {
                // Invalidate the current request and queue the latest location/refresh.
                // The UI timer starts the queued request after the worker finishes.
                _fetchPending = true;
                Interlocked.Increment(ref _fetchGeneration);
                return;
            }

            _fetchPending = false;
            _fetching = true;
            int generation = Interlocked.Increment(ref _fetchGeneration);
            Interlocked.Exchange(ref _nextFetchTicks, (Uptime.Elapsed + TimeSpan.FromMinutes(Math.Max(1, _refreshMinutes))).Ticks);

            // The location is copied here: the worker thread never reads form fields.
            try
            {
                ThreadPool.QueueUserWorkItem(FetchWorker,
                    new FetchTarget { Name = _placeName, Lat = _placeLat, Lon = _placeLon, Generation = generation });
            }
            catch (Exception ex)
            {
                // If the item cannot be queued the worker's finally block never
                // runs: clear the flag here, otherwise every later refresh
                // would stay queued and the widget would never update again.
                _fetching = false;
                _loading = false;
                Log("QueueUserWorkItem failed: " + ex.Message);
            }
        }

        private void FetchWorker(object state)
        {
            FetchTarget target = (FetchTarget)state;
            int generation = target.Generation;
            try
            {
                double lat, lon;
                string place;
                if (target.Name != null)
                {
                    // Manually selected location
                    lat = target.Lat; lon = target.Lon; place = target.Name;
                }
                else
                {
                    lat = 41.8919; lon = 12.5113; // fallback: Rome
                    place = "Roma";
                    try
                    {
                        var geo = JsonObject(Download("https://ipapi.co/json/"));
                        string city = JsonString(geo, "city");
                        double geoLat, geoLon;
                        if (TryJsonDouble(geo, "latitude", out geoLat) &&
                            TryJsonDouble(geo, "longitude", out geoLon) &&
                            IsValidCoordinate(geoLat, geoLon))
                        {
                            lat = geoLat;
                            lon = geoLon;
                            if (!string.IsNullOrEmpty(city)) place = city;
                        }
                        else Log("IP geolocation: invalid coordinates; using Rome fallback.");
                    }
                    catch (Exception ex) { Log("IP geolocation: " + ex.Message); }
                }

                if (!IsValidCoordinate(lat, lon)) throw new InvalidDataException("Invalid coordinates.");
                string url = string.Format(CultureInfo.InvariantCulture,
                    "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}" +
                    "&daily=weather_code,temperature_2m_max,temperature_2m_min" +
                    "&forecast_days=7&timezone=auto", lat, lon);
                WeatherData data = ParseForecast(Download(url), place);

                // A newer location or refresh request invalidates this response.
                if (generation != CurrentFetchGeneration()) return;
                _data = data;
                _error = "";
                _loading = false;
                Interlocked.Exchange(ref _trayTip,
                    BuildTrayTip(data.Place, data.Codes[0], data.Tmax[0], data.Tmin[0]));
            }
            catch (Exception ex)
            {
                Log("Fetch: " + ex.Message);
                if (generation != CurrentFetchGeneration()) return;
                _error = "Meteo non disponibile: " + ex.Message;
                _loading = false;
                // After a failure the retry comes sooner than the scheduled refresh.
                int retry = Math.Max(1, Math.Min(_refreshMinutes, 5));
                Interlocked.Exchange(ref _nextFetchTicks, (Uptime.Elapsed + TimeSpan.FromMinutes(retry)).Ticks);
            }
            finally
            {
                _fetching = false;
                // The handle may not exist (window hidden in the tray) or may be going away:
                // an exception here would crash the process, because it runs on a pool thread.
                try
                {
                    if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { Invalidate(); });
                }
                catch (Exception ex) { Log("Invalidate: " + ex.Message); }
            }
        }

        private static string BuildTrayTip(string place, int code, double tmax, double tmin)
        {
            var sb = new StringBuilder("WinWeather - ");
            sb.Append(place).Append(": ").Append(Describe(code));
            if (!double.IsNaN(tmax) && !double.IsNaN(tmin))
                sb.Append(' ').Append(Deg(tmax)).Append('/').Append(Deg(tmin));
            string tip = sb.ToString();
            if (tip.Length > 60)
            {
                tip = tip.Substring(0, 60);
                // Never leave half of a surrogate pair at the cut (place names
                // can contain astral characters).
                if (char.IsLowSurrogate(tip, tip.Length - 1))
                    tip = tip.Substring(0, tip.Length - 1);
            }
            return tip;
        }

        // HTTP GET with a real timeout and one retry (WebClient has no timeout at all)
        private const int MaxResponseBytes = 1024 * 1024;

        private static string Download(string url)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.UserAgent = "WinWeather/" + Version;
                    req.Timeout = 8000;          // connect + response
                    req.ReadWriteTimeout = 8000; // body transfer
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (Stream st = resp.GetResponseStream())
                    using (var ms = new MemoryStream())
                    {
                        byte[] buffer = new byte[8192];
                        long total = 0;
                        int read;
                        while ((read = st.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            total += read;
                            if (total > MaxResponseBytes)
                                throw new InvalidDataException("The server response is too large.");
                            ms.Write(buffer, 0, read);
                        }
                        return Encoding.UTF8.GetString(ms.ToArray());
                    }
                }
                catch (WebException ex)
                {
                    int delay;
                    if (attempt == 1 || !ShouldRetry(ex, out delay)) throw;
                    Thread.Sleep(delay);
                }
                catch (InvalidDataException)
                {
                    // A malformed or oversized response is not a transient network failure.
                    throw;
                }
                catch (IOException)
                {
                    if (attempt == 1) throw;
                    Thread.Sleep(500);
                }
            }
            throw new InvalidOperationException("Unreachable HTTP retry state.");
        }

        // Retries network failures and transient HTTP statuses only. Error responses are
        // disposed here so a failed request does not keep a connection open.
        private static bool ShouldRetry(WebException ex, out int delay)
        {
            delay = 500;
            var response = ex.Response as HttpWebResponse;
            if (response == null) return true;
            using (response)
            {
                int status = (int)response.StatusCode;
                if (status != 408 && status != 429 && status < 500) return false;
                string retryAfter = response.Headers["Retry-After"];
                int seconds;
                if (int.TryParse(retryAfter, NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds) && seconds >= 0)
                    delay = seconds > 5 ? 5000 : seconds * 1000;
                else
                {
                    // HTTP-date form: wait until that instant, still capped at 5 s.
                    DateTime when;
                    if (retryAfter != null &&
                        DateTime.TryParse(retryAfter, CultureInfo.InvariantCulture,
                            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when))
                    {
                        double wait = (when - DateTime.UtcNow).TotalSeconds;
                        if (wait > 0) delay = wait > 5 ? 5000 : (int)(wait * 1000);
                    }
                }
                return true;
            }
        }

        private static Dictionary<string, object> JsonObject(string json)
        {
            var serializer = new JavaScriptSerializer();
            var value = serializer.DeserializeObject(json) as Dictionary<string, object>;
            if (value == null) throw new InvalidDataException("Expected a JSON object.");
            return value;
        }

        private static string JsonString(Dictionary<string, object> obj, string key)
        {
            object value;
            return obj.TryGetValue(key, out value) ? value as string : null;
        }

        private static object[] JsonArray(Dictionary<string, object> obj, string key)
        {
            object value;
            if (!obj.TryGetValue(key, out value) || value == null) return new object[0];
            var enumerable = value as IEnumerable;
            if (enumerable == null || value is string || value is IDictionary) return new object[0];
            var list = new List<object>();
            foreach (object item in enumerable) list.Add(item);
            return list.ToArray();
        }

        private static bool TryJsonNumber(object raw, out double value)
        {
            value = double.NaN;
            if (raw == null) return false;
            try
            {
                if (raw is string)
                    return double.TryParse((string)raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                        && !double.IsNaN(value) && !double.IsInfinity(value);
                value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
            catch (Exception)
            {
                value = double.NaN;
                return false;
            }
        }

        private static bool TryJsonDouble(Dictionary<string, object> obj, string key, out double value)
        {
            value = double.NaN;
            object raw;
            return obj.TryGetValue(key, out raw) && TryJsonNumber(raw, out value);
        }

        private static double JsonDouble(object raw)
        {
            double value;
            return TryJsonNumber(raw, out value) ? value : double.NaN;
        }

        private static int JsonInt32(object raw)
        {
            double value;
            if (!TryJsonNumber(raw, out value) || value != Math.Floor(value)
                || value < int.MinValue || value > int.MaxValue) return -1;
            return (int)value;
        }

        private static bool IsValidCoordinate(double lat, double lon)
        {
            return !double.IsNaN(lat) && !double.IsInfinity(lat)
                && !double.IsNaN(lon) && !double.IsInfinity(lon)
                && lat >= -90 && lat <= 90 && lon >= -180 && lon <= 180;
        }

        private static WeatherData ParseForecast(string json, string place)
        {
            var root = JsonObject(json);
            object dailyValue;
            if (!root.TryGetValue("daily", out dailyValue)) throw new InvalidDataException("Missing daily forecast.");
            var daily = dailyValue as Dictionary<string, object>;
            if (daily == null) throw new InvalidDataException("Invalid daily forecast.");

            object[] rawDates = JsonArray(daily, "time");
            object[] rawCodes = JsonArray(daily, "weather_code");
            object[] rawTmax = JsonArray(daily, "temperature_2m_max");
            object[] rawTmin = JsonArray(daily, "temperature_2m_min");
            int n = Math.Min(7, rawDates.Length);
            if (n <= 0) throw new InvalidDataException("The forecast contains no days.");

            var ci = ItCi;
            var names = new string[n];
            var dates = new string[n];
            var codes = new int[n];
            var tmax = new double[n];
            var tmin = new double[n];
            for (int i = 0; i < n; i++)
            {
                string rawDate = rawDates[i] as string;
                if (rawDate == null) rawDate = "";
                DateTime day;
                if (DateTime.TryParseExact(rawDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                {
                    names[i] = i == 0 ? "Oggi" : ci.DateTimeFormat.GetAbbreviatedDayName(day.DayOfWeek);
                    dates[i] = day.ToString("dd/MM", ci);
                }
                else
                {
                    names[i] = rawDate.Length > 0 ? rawDate : "—";
                    dates[i] = "";
                }

                // Missing or invalid values remain placeholders at the same index.
                codes[i] = i < rawCodes.Length ? JsonInt32(rawCodes[i]) : -1;
                tmax[i] = i < rawTmax.Length ? JsonDouble(rawTmax[i]) : double.NaN;
                tmin[i] = i < rawTmin.Length ? JsonDouble(rawTmin[i]) : double.NaN;
            }
            return new WeatherData(names, dates, codes, tmax, tmin, place);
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
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // ClearType: at 6.5-9.5 pt grayscale anti-aliasing looked soft
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Semi-transparent rounded background
            var rect = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            using (var path = RoundedRect(rect, S(18)))
            {
                g.FillPath(BrushBg, path);
                g.DrawPath(PenBorder, path);
            }

            // One consistent snapshot for the whole frame
            WeatherData d = _data;
            string err = _error;

            if (_loading && d == null)
            {
                DrawCentered(g, "Caricamento previsioni…");
                return;
            }
            if (d == null || d.Codes.Length == 0)
            {
                DrawCentered(g, err.Length > 0 ? err : "Nessun dato disponibile");
                return;
            }

            // Header: keep the place/date text clear of the title and the right margin.
            DrawText(g, "WinWeather", FontTitle, BrushWhite, S(16), S(6));
            string sub = d.Place + "  ·  " + DateTime.Now.ToString("dddd d MMMM", ItCi);
            float titleWidth = Measure(g, "WinWeather", FontTitle).Width;
            float subMaxWidth = ClientSize.Width - S(32) - titleWidth - S(8);
            sub = FitText(g, sub, FontSub, subMaxWidth);
            DrawText(g, sub, FontSub, BrushSub, ClientSize.Width - S(16) - Measure(g, sub, FontSub).Width, S(9));

            // Day columns
            int n = Math.Min(7, d.Codes.Length);
            int colWidth = (ClientSize.Width - S(24)) / n;
            int top = S(28);

            for (int i = 0; i < n; i++)
            {
                int x = S(12) + i * colWidth;
                float center = x + colWidth / 2f;

                // Day name
                DrawText(g, d.DayNames[i], FontDay, BrushWhite, center - Measure(g, d.DayNames[i], FontDay).Width / 2, top);
                // Date
                DrawText(g, d.Dates[i], FontDate, BrushDate, center - Measure(g, d.Dates[i], FontDate).Width / 2, top + S(14));

                // Icon
                var iconRect = new RectangleF(center - S(16), top + S(28), S(32), S(32));
                DrawIcon(g, d.Codes[i], iconRect);

                // Temperatures ("--" when the service returned no value for that day)
                string tmax = TempText(d.Tmax[i]);
                string tmin = TempText(d.Tmin[i]);
                string sep = " / ";
                float tx = center - Measure(g, tmax + sep + tmin, FontTemp).Width / 2;
                float wMax = Measure(g, tmax, FontTemp).Width;
                float wSep = Measure(g, sep, FontTemp).Width;
                DrawText(g, tmax, FontTemp, BrushMax, tx, top + S(62));
                DrawText(g, sep, FontTemp, BrushDate, tx + wMax, top + S(62));
                DrawText(g, tmin, FontTemp, BrushMin, tx + wMax + wSep, top + S(62));

                // Vertical separator
                if (i > 0)
                    g.DrawLine(PenSeparator, x - 1, top + S(2), x - 1, top + S(78));
            }

            // Bottom line: usage hint, or the last error when the data on screen is stale
            string hint = "Trascina per spostare · Menu: tasto destro sul widget o sull'icona tray";
            Brush hintBrush = BrushHint;
            if (err.Length > 0) { hint = err; hintBrush = BrushWarn; }
            hint = FitText(g, hint, FontHint, ClientSize.Width - S(32));
            DrawText(g, hint, FontHint, hintBrush, S(16), ClientSize.Height - S(16));
        }

        private static string TempText(double value)
        {
            return double.IsNaN(value) ? "--" : Deg(value);
        }

        // AwayFromZero: 2.5° must become 3°, not 2° (the default is banker's rounding)
        private static string Deg(double value)
        {
            return ((int)Math.Round(value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "°";
        }

        private static SizeF Measure(Graphics g, string text, Font font)
        {
            return g.MeasureString(text, font, new PointF(0, 0), Typo);
        }

        // Binary-search the longest prefix that fits, including an ellipsis.
        private static string FitText(Graphics g, string text, Font font, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (maxWidth <= 0) return "";
            if (Measure(g, text, font).Width <= maxWidth) return text;
            const string ellipsis = "…";
            if (Measure(g, ellipsis, font).Width > maxWidth) return "";

            int low = 0;
            int high = text.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                string candidate = text.Substring(0, mid) + ellipsis;
                if (Measure(g, candidate, font).Width <= maxWidth) low = mid;
                else high = mid - 1;
            }
            return low > 0 ? text.Substring(0, low) + ellipsis : ellipsis;
        }

        private static void DrawText(Graphics g, string text, Font font, Brush brush, float x, float y)
        {
            g.DrawString(text, font, brush, new PointF(x, y), Typo);
        }

        private void DrawCentered(Graphics g, string text)
        {
            DrawCenteredWrapped(g, text, FontCenter, BrushWhite, ClientSize.Width, ClientSize.Width - S(40), ClientSize.Height / 2f);
        }

        // Long error messages are wrapped (up to 2 lines) instead of running off the widget
        private static void DrawCenteredWrapped(Graphics g, string text, Font font, Brush brush, int clientWidth, int maxWidth, float centerY)
        {
            var lines = new List<string>();
            var current = new StringBuilder();
            foreach (string rawWord in text.Split(' '))
            {
                // A single word wider than the line (long URL/token in an error
                // message) would otherwise overflow the widget: fit it first.
                string word = FitText(g, rawWord, font, maxWidth);
                string test = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && Measure(g, test, font).Width > maxWidth)
                {
                    lines.Add(current.ToString());
                    current = new StringBuilder(word);
                }
                else current = new StringBuilder(test);
            }
            if (current.Length > 0) lines.Add(current.ToString());

            if (lines.Count > 2)
            {
                string second = lines[1];
                while (second.Length > 1 && Measure(g, second + "…", font).Width > maxWidth)
                    second = second.Substring(0, second.Length - 1);
                lines = lines.GetRange(0, 2);
                lines[1] = second + "…";
            }

            float lineHeight = Measure(g, "Hg", font).Height;
            float y = centerY - lineHeight * (lines.Count - 1) / 2f;
            foreach (string line in lines)
            {
                DrawText(g, line, font, brush, (clientWidth - Measure(g, line, font).Width) / 2, y);
                y += lineHeight;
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
                DrawSun(g, cx, cy, r.Width * 0.32f, DpiScale);
                return;
            }
            if (code == 1 || code == 2)
            {
                DrawSun(g, r.X + r.Width * 0.32f, r.Y + r.Height * 0.30f, r.Width * 0.20f, DpiScale);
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
                using (var pen = new Pen(Color.FromArgb(150, 160, 175), 2f * DpiScale))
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
                using (var pen = new Pen(Color.FromArgb(90, 160, 240), 2.2f * DpiScale))
                {
                    int drops = (code == 82 || code == 65) ? 4 : 3;
                    for (int i = 0; i < drops; i++)
                    {
                        float x = cx - r.Width * 0.22f + i * (r.Width * 0.44f / Math.Max(1, drops - 1));
                        g.DrawLine(pen, x, cy + r.Height * 0.14f, x - S(3), cy + r.Height * 0.34f);
                    }
                }
            }
            else if ((code >= 71 && code <= 77) || code == 85 || code == 86)
            {
                using (var pen = new Pen(Color.White, 1.8f * DpiScale))
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float x = cx - r.Width * 0.20f + i * (r.Width * 0.20f);
                        float y = cy + r.Height * 0.24f;
                        float s = S(4);
                        g.DrawLine(pen, x - s, y - s, x + s, y + s);
                        g.DrawLine(pen, x - s, y + s, x + s, y - s);
                        g.DrawLine(pen, x, y - s - DpiScale, x, y + s + DpiScale);
                    }
                }
            }
            else if (code >= 95)
            {
                // Lightning bolt
                var pts = new PointF[]
                {
                    new PointF(cx + S(2), cy + r.Height * 0.08f),
                    new PointF(cx - S(6), cy + r.Height * 0.26f),
                    new PointF(cx + S(1), cy + r.Height * 0.26f),
                    new PointF(cx - S(3), cy + r.Height * 0.44f),
                    new PointF(cx + S(8), cy + r.Height * 0.20f),
                    new PointF(cx + S(1), cy + r.Height * 0.20f),
                    new PointF(cx + S(7), cy + r.Height * 0.08f)
                };
                using (var b = new SolidBrush(Color.FromArgb(255, 210, 60)))
                    g.FillPolygon(b, pts);
            }
        }

        // "scale" lets the fixed-size tray icon pass 1 so its rays stay inside
        // the 32x32 bitmap at any DPI, while the widget scales them normally.
        private static void DrawSun(Graphics g, float cx, float cy, float radius, float scale)
        {
            using (var b = new SolidBrush(Color.FromArgb(255, 205, 70)))
            using (var pen = new Pen(Color.FromArgb(255, 205, 70), 2.4f * scale))
            {
                g.FillEllipse(b, cx - radius, cy - radius, radius * 2, radius * 2);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    float x1 = cx + (float)Math.Cos(a) * (radius + 3f * scale);
                    float y1 = cy + (float)Math.Sin(a) * (radius + 3f * scale);
                    float x2 = cx + (float)Math.Cos(a) * (radius + 8f * scale);
                    float y2 = cy + (float)Math.Sin(a) * (radius + 8f * scale);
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
                _dragStartLocation = Location;
            }
            else if (e.Button == MouseButtons.Right)
            {
                // The same menu as the tray icon, also on the widget itself
                if (_menu.Visible) _menu.Close();
                else { _menu.Show(Cursor.Position); _menu.Focus(); SetForegroundWindow(_menu.Handle); }
            }
        }

        private void Panel_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                int x = Location.X + e.X - _dragStart.X;
                int y = Location.Y + e.Y - _dragStart.Y;
                // Keep the whole widget inside the virtual screen: a position
                // saved fully off-screen would make the window impossible to
                // reach again (see LoadPosition, which applies the same guard).
                Rectangle vs = SystemInformation.VirtualScreen;
                x = Math.Max(vs.Left, Math.Min(x, vs.Right - Width));
                y = Math.Max(vs.Top, Math.Min(y, vs.Bottom - Height));
                Location = new Point(x, y);
            }
        }

        private void Panel_MouseUp(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                // Only write the registry when the window actually moved.
                if (Location != _dragStartLocation) SavePosition();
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
                Invalidate();
                StartFetch();
            }
        }

        // Parses the Open-Meteo geocoding response without regex assumptions about
        // object nesting, numeric types or escaped strings.
        private static string[][] ParseGeocoding(string json)
        {
            var root = JsonObject(json);
            object[] results = JsonArray(root, "results");
            var list = new List<string[]>();
            foreach (object item in results)
            {
                var place = item as Dictionary<string, object>;
                if (place == null) continue;
                string name = JsonString(place, "name");
                double lat, lon;
                if (string.IsNullOrEmpty(name)
                    || !TryJsonDouble(place, "latitude", out lat)
                    || !TryJsonDouble(place, "longitude", out lon)
                    || !IsValidCoordinate(lat, lon)) continue;
                string country = JsonString(place, "country") ?? "";
                list.Add(new string[] {
                    name,
                    lat.ToString("R", CultureInfo.InvariantCulture),
                    lon.ToString("R", CultureInfo.InvariantCulture),
                    country
                });
            }
            return list.ToArray();
        }

        // Small dialog: search a place via the Open-Meteo geocoding API
        private class LocationForm : Form
        {
            public struct Place { public string Name; public double Lat; public double Lon; }
            public Place? SelectedPlace { get; set; } // null = back to the automatic (IP) location

            private readonly TextBox _search;
            private readonly ListBox _list;
            private string[][] _results; // name, lat, lon, country
            private volatile int _searchSeq;      // only the last search may update the list

            public LocationForm()
            {
                AutoScaleMode = AutoScaleMode.None; // sizes are already scaled by S()
                Font = new Font("Segoe UI", 9f * DpiScale); // keep text in proportion with the scaled sizes
                Text = "Scegli località";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                StartPosition = FormStartPosition.CenterParent;
                ClientSize = new Size(S(360), S(290));
                ShowInTaskbar = false;

                var label = new Label { Text = "Cerca una località:", Location = new Point(S(12), S(12)), AutoSize = true };
                _search = new TextBox { Location = new Point(S(12), S(32)), Width = S(262) };
                var searchBtn = new Button { Text = "Cerca", Location = new Point(S(280), S(30)), Size = new Size(S(68), S(26)) };
                _list = new ListBox { Location = new Point(S(12), S(64)), Size = new Size(S(336), S(160)) };
                var autoBtn = new Button { Text = "Località automatica (IP)", Location = new Point(S(12), S(234)), Size = new Size(S(200), S(28)) };
                var cancelBtn = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel, Location = new Point(S(278), S(234)), Size = new Size(S(70), S(28)) };

                searchBtn.Click += (s, e) => Search();
                // SuppressKeyPress stops AcceptButton from firing a second search.
                _search.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Search(); } };
                autoBtn.Click += (s, e) => { SelectedPlace = null; DialogResult = DialogResult.OK; Close(); };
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

                int seq = ++_searchSeq; // a slower, older response must be ignored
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
                    catch (Exception ex) { Log("Geocoding: " + ex.Message); }

                    if (seq != _searchSeq) return; // a newer search has been started
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (seq != _searchSeq) return;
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
                    catch (Exception ex) { Log("Geocoding callback: " + ex.Message); } // the dialog may be closed
                });
            }

            private void ConfirmSelection()
            {
                int i = _list.SelectedIndex;
                if (_results == null || i < 0 || i >= _results.Length) return;
                double lat, lon;
                if (!double.TryParse(_results[i][1], NumberStyles.Float, CultureInfo.InvariantCulture, out lat)) return;
                if (!double.TryParse(_results[i][2], NumberStyles.Float, CultureInfo.InvariantCulture, out lon)) return;
                SelectedPlace = new Place { Name = _results[i][0], Lat = lat, Lon = lon };
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        // ---------- Window position and auto-start ----------
        private Point LoadPosition()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsPath))
                {
                    if (k == null) return ComputeTrayAnchorPosition();
                    object ox = k.GetValue("X");
                    object oy = k.GetValue("Y");
                    if (ox == null || oy == null) return ComputeTrayAnchorPosition();

                    int x = Convert.ToInt32(ox, CultureInfo.InvariantCulture);
                    int y = Convert.ToInt32(oy, CultureInfo.InvariantCulture);
                    _hasSavedPos = true;

                    // The saved point must still be on a connected screen: with a different
                    // monitor setup (or after a resolution/DPI change) the widget is
                    // repositioned instead of being pulled back to the primary screen.
                    bool onScreen = false;
                    foreach (Screen s in Screen.AllScreens)
                        if (s.Bounds.Contains(new Point(x, y))) { onScreen = true; break; }
                    if (!onScreen)
                    {
                        Log("Posizione salvata fuori dagli schermi collegati: ricalcolo");
                        return ComputeTrayAnchorPosition();
                    }

                    var wa = Screen.FromPoint(new Point(x, y)).WorkingArea;
                    x = Math.Max(wa.Left, Math.Min(x, wa.Right - ClientSize.Width));
                    y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - ClientSize.Height));
                    return new Point(x, y);
                }
            }
            catch (Exception ex) { Log("LoadPosition: " + ex.Message); }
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
            catch (Exception ex) { Log("SavePosition: " + ex.Message); }
        }

        // Position in the corner near the notification area, on the screen that owns the
        // taskbar, with clamping: the window always stays fully visible.
        private Point ComputeTrayAnchorPosition()
        {
            Screen screen = Screen.PrimaryScreen;
            int edge = ABE_BOTTOM;
            bool found = false;
            try
            {
                // Enumerate all taskbar windows: FindWindow alone only covers the primary bar.
                var rectangles = new List<NativeRect>();
                var callback = new EnumWindowsProc((hwnd, lParam) =>
                {
                    var className = new StringBuilder(256);
                    GetClassName(hwnd, className, className.Capacity);
                    string name = className.ToString();
                    if (name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd")
                    {
                        NativeRect rect;
                        if (GetWindowRect(hwnd, out rect) && rect.right > rect.left && rect.bottom > rect.top)
                            rectangles.Add(rect);
                    }
                    return true;
                });
                EnumWindows(callback, IntPtr.Zero);

                foreach (NativeRect rect in rectangles)
                {
                    var center = new Point((rect.left + rect.right) / 2, (rect.top + rect.bottom) / 2);
                    foreach (Screen s in Screen.AllScreens)
                    {
                        if (!s.Bounds.Contains(center)) continue;
                        screen = s;
                        bool horizontal = (rect.bottom - rect.top) <= (rect.right - rect.left);
                        if (horizontal)
                            edge = center.Y <= s.Bounds.Top + s.Bounds.Height / 2 ? ABE_TOP : ABE_BOTTOM;
                        else
                            edge = center.X <= s.Bounds.Left + s.Bounds.Width / 2 ? ABE_LEFT : ABE_RIGHT;
                        found = true;
                        break;
                    }
                    if (found) break;
                }

                if (!found)
                {
                    // Fallback to the primary appbar when no taskbar window can be enumerated.
                    var abd = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), uMsg = ABM_GETTASKBARPOS };
                    abd.hWnd = FindWindow("Shell_TrayWnd", null);
                    if (abd.hWnd != IntPtr.Zero && SHAppBarMessage(ABM_GETTASKBARPOS, ref abd) != IntPtr.Zero)
                    {
                        edge = abd.state;
                        var center = new Point((abd.left + abd.right) / 2, (abd.top + abd.bottom) / 2);
                        foreach (Screen s in Screen.AllScreens)
                            if (s.Bounds.Contains(center)) { screen = s; break; }
                    }
                }
            }
            catch (Exception ex) { Log("TrayAnchor: " + ex.Message); }

            var wa = screen.WorkingArea;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int x, y;
            switch (edge)
            {
                case ABE_LEFT: x = wa.Left + S(8); y = wa.Top + S(8); break;
                case ABE_TOP: x = wa.Right - w - S(8); y = wa.Top + S(8); break;
                case ABE_RIGHT: x = wa.Right - w - S(8); y = wa.Top + S(8); break;
                default: x = wa.Right - w - S(8); y = wa.Bottom - h - S(8); break;
            }
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - w));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - h));
            return new Point(x, y);
        }

        private const int ABM_GETTASKBARPOS = 0x00000004;
        private const int ABE_LEFT = 0, ABE_TOP = 1, ABE_RIGHT = 2, ABE_BOTTOM = 3;

        // Layout must match the native APPBARDATA exactly (cbSize is validated)
        [StructLayout(LayoutKind.Sequential)]
        private struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public int uMsg;
            public int left, top, right, bottom;
            public int state;   // uEdge for ABM_GETTASKBARPOS
            public IntPtr lParam;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string cls, string title);

        [DllImport("shell32.dll")]
        private static extern IntPtr SHAppBarMessage(int dwMessage, ref APPBARDATA pData);

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        private static bool AutoStartEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunPath))
                {
                    if (k == null) return false;
                    string value = k.GetValue(AppName) as string;
                    if (string.IsNullOrEmpty(value)) return false;
                    // The entry must point to THIS executable: after a move the old path
                    // would leave a checked box and a broken auto-start.
                    return string.Equals(value.Trim('"'), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        private static void SetAutoStart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunPath, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue(AppName, "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                    else k.DeleteValue(AppName, false);
                }
            }
            catch (Exception ex) { Log("SetAutoStart: " + ex.Message); }
        }

        // ---------- Saved preferences ----------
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
                        && double.TryParse(k.GetValue("PlaceLat") as string, NumberStyles.Float, CultureInfo.InvariantCulture, out la)
                        && double.TryParse(k.GetValue("PlaceLon") as string, NumberStyles.Float, CultureInfo.InvariantCulture, out lo)
                        // A corrupted out-of-range value would fail every fetch
                        // forever: fall back to automatic (IP) location instead.
                        && IsValidCoordinate(la, lo))
                    {
                        _placeName = pn;
                        _placeLat = la;
                        _placeLon = lo;
                    }
                }
            }
            catch (Exception ex) { Log("LoadSavedLocation: " + ex.Message); }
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
            catch (Exception ex) { Log("SaveLocation: " + ex.Message); }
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
            catch (Exception ex) { Log("ClearLocation: " + ex.Message); }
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
            catch (Exception ex) { Log("SaveTopMost: " + ex.Message); }
        }

        // Transparency: 0 = opaque, 100 = most transparent (same scale as the slider)
        private static int LoadTransparency()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsPath))
                {
                    if (k == null) return 20;
                    object v = k.GetValue("Transparency");
                    if (v == null) return 20;
                    int t = Convert.ToInt32(v, CultureInfo.InvariantCulture);
                    return Math.Max(0, Math.Min(100, t));
                }
            }
            catch { return 20; }
        }

        private void SaveTransparency()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(SettingsPath))
                    k.SetValue("Transparency", _transparency, RegistryValueKind.DWord);
            }
            catch (Exception ex) { Log("SaveTransparency: " + ex.Message); }
        }

        // Automatic refresh interval: 5..60 minutes, steps of 5
        private static int LoadRefreshMinutes()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsPath))
                {
                    if (k == null) return 30;
                    object v = k.GetValue("RefreshMinutes");
                    if (v == null) return 30;
                    return SnapStep(Convert.ToInt32(v, CultureInfo.InvariantCulture), 5, 60, 5);
                }
            }
            catch { return 30; }
        }

        private void SaveRefreshMinutes()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(SettingsPath))
                    k.SetValue("RefreshMinutes", _refreshMinutes, RegistryValueKind.DWord);
            }
            catch (Exception ex) { Log("SaveRefreshMinutes: " + ex.Message); }
        }

        // ---------- Log ----------
        // Every catch writes here: a widget that fails silently is impossible to debug.
        public static void Log(string message)
        {
            try
            {
                lock (LogGate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                    var fi = new FileInfo(LogPath);
                    if (fi.Exists && fi.Length > 256 * 1024) fi.Delete(); // keep the file small
                    File.AppendAllText(LogPath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + message + Environment.NewLine,
                        Encoding.UTF8);
                }
            }
            catch { } // logging must never throw
        }
    }
}
