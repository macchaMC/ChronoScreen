using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ChronoScreen {
    static class Program {
        [STAThread]
        static void Main() {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            ReplaceExistingInstances();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => { };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { };
            Application.Run(new TrayAppContext());
        }

        private static void ReplaceExistingInstances() {
            try {
                using (var cur = Process.GetCurrentProcess()) {
                    foreach (var p in Process.GetProcessesByName(cur.ProcessName)) {
                        try {
                            if (p.Id != cur.Id) { p.Kill(); p.WaitForExit(1500); }
                        } catch { } finally { p.Dispose(); }
                    }
                }
            } catch { }
        }
    }

    static class Native {
        [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr hwProc);
        [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr lpdwProcessId);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }
    }
    enum ThemeAccent { Cyan = 0, Amber = 1, Emerald = 2, Rose = 3 }

    static class ThemePalette {
        public static Color GetEdgeColor(ThemeAccent t) {
            switch (t) {
                case ThemeAccent.Amber:   return Color.FromArgb(255, 215, 100);
                case ThemeAccent.Emerald: return Color.FromArgb(140, 255, 180);
                case ThemeAccent.Rose:    return Color.FromArgb(255, 155, 210);
                default:                  return Color.FromArgb(150, 245, 255);
            }
        }
        public static Color GetBaseColor(ThemeAccent t) {
            switch (t) {
                case ThemeAccent.Amber:   return Color.FromArgb(245, 135, 20);
                case ThemeAccent.Emerald: return Color.FromArgb(16, 210, 110);
                case ThemeAccent.Rose:    return Color.FromArgb(244, 55, 135);
                default:                  return Color.FromArgb(14, 185, 245);
            }
        }
        public static bool IsSystemLightTheme() {
            try {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false)) {
                    if (key != null) {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int) return ((int)val) == 1;
                    }
                }
            } catch { }
            return false;
        }
    }

    class AppConfig {
        public int CaptureIntervalMs = 1500;
        public int MaxFrames = 120;
        public long JpegQuality = 75L;
        public int ScalePercent = 85;
        public bool PauseOnFullscreen = true;
        public int PauseOnIdleSec = 30;
        public bool EnableHotkey = true;
        public bool FollowActiveMonitor = true;
        public bool CleanOcrSpaces = true;
        public double ChangeThreshold = 14.0;
        public double NoiseLearnRate = 0.18;
        public ThemeAccent Theme = ThemeAccent.Cyan;

        public void Save(string path) {
            string content = "# ChronoScreen Configuration\r\n" +
                "CaptureIntervalMs=" + CaptureIntervalMs + "\r\n" +
                "MaxFrames=" + MaxFrames + "\r\n" +
                "JpegQuality=" + JpegQuality + "\r\n" +
                "ScalePercent=" + ScalePercent + "\r\n" +
                "PauseOnFullscreen=" + PauseOnFullscreen.ToString().ToLower() + "\r\n" +
                "PauseOnIdleSec=" + PauseOnIdleSec + "\r\n" +
                "EnableHotkey=" + EnableHotkey.ToString().ToLower() + "\r\n" +
                "FollowActiveMonitor=" + FollowActiveMonitor.ToString().ToLower() + "\r\n" +
                "CleanOcrSpaces=" + CleanOcrSpaces.ToString().ToLower() + "\r\n" +
                "ChangeThreshold=" + ChangeThreshold + "\r\n" +
                "NoiseLearnRate=" + NoiseLearnRate + "\r\n" +
                "Theme=" + Theme + "\r\n";
            try { File.WriteAllText(path, content, Encoding.UTF8); } catch { }
        }

        public void Load(string path) {
            if (!File.Exists(path)) { Save(path); return; }
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8)) {
                var line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#") || !line.Contains("=")) continue;
                var kv = line.Split(new[] { '=' }, 2);
                var k = kv[0].Trim(); var v = kv[1].Trim();
                int i; bool b; double d; ThemeAccent th;
                if (k == "CaptureIntervalMs" && int.TryParse(v, out i)) CaptureIntervalMs = Math.Max(300, Math.Min(10000, i));
                else if (k == "MaxFrames" && int.TryParse(v, out i)) MaxFrames = Math.Max(20, Math.Min(500, i));
                else if (k == "JpegQuality" && int.TryParse(v, out i)) JpegQuality = Math.Max(30, Math.Min(98, i));
                else if (k == "ScalePercent" && int.TryParse(v, out i)) ScalePercent = Math.Max(40, Math.Min(100, i));
                else if (k == "PauseOnFullscreen" && bool.TryParse(v, out b)) PauseOnFullscreen = b;
                else if (k == "PauseOnIdleSec" && int.TryParse(v, out i)) PauseOnIdleSec = Math.Max(5, Math.Min(600, i));
                else if (k == "EnableHotkey" && bool.TryParse(v, out b)) EnableHotkey = b;
                else if (k == "FollowActiveMonitor" && bool.TryParse(v, out b)) FollowActiveMonitor = b;
                else if (k == "CleanOcrSpaces" && bool.TryParse(v, out b)) CleanOcrSpaces = b;
                else if (k == "ChangeThreshold" && double.TryParse(v, out d)) ChangeThreshold = Math.Max(2.0, Math.Min(80.0, d));
                else if (k == "NoiseLearnRate" && double.TryParse(v, out d)) NoiseLearnRate = Math.Max(0.02, Math.Min(0.60, d));
                else if (k == "Theme" && Enum.TryParse(v, true, out th)) Theme = th;
            }
        }
    }
    class ScreenFrame {
        public DateTime Timestamp;
        public string WindowTitle;
        public byte[] JpegBytes;
    }

    static class IconFactory {
        public static Icon CreateChronoIcon(bool active, ThemeAccent theme) {
            using (var bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp)) {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                Color edge = ThemePalette.GetEdgeColor(theme);
                Color baseCol = ThemePalette.GetBaseColor(theme);
                Color core1 = active ? edge : Color.FromArgb(255, 150, 150, 155);
                Color core2 = active ? baseCol : Color.FromArgb(255, 75, 75, 80);
                Color ringC = active ? Color.FromArgb(225, baseCol) : Color.FromArgb(145, 120, 120, 125);
                Color satC  = active ? edge : Color.FromArgb(200, 140, 140, 145);

                using (var gp = new GraphicsPath()) {
                    gp.AddEllipse(4, 4, 56, 56);
                    using (var pgb = new PathGradientBrush(gp)) {
                        pgb.CenterColor = active ? Color.FromArgb(120, baseCol) : Color.FromArgb(50, 100, 100, 100);
                        pgb.SurroundColors = new[] { Color.Transparent };
                        g.FillEllipse(pgb, 4, 4, 56, 56);
                    }
                }

                var state = g.Save();
                g.TranslateTransform(32, 32);
                g.RotateTransform(-28);
                using (var pen = new Pen(ringC, 3.4f)) g.DrawEllipse(pen, -26, -10, 52, 20);
                g.RotateTransform(56);
                using (var pen2 = new Pen(Color.FromArgb(active ? 155 : 85, ringC), 2.2f)) g.DrawEllipse(pen2, -24, -8, 48, 16);
                g.Restore(state);

                using (var lgb = new LinearGradientBrush(new Rectangle(18, 18, 28, 28), core1, core2, 45f)) g.FillEllipse(lgb, 19, 19, 26, 26);
                using (var coreDark = new SolidBrush(active ? Color.FromArgb(235, 16, 18, 24) : Color.FromArgb(235, 45, 45, 50))) g.FillEllipse(coreDark, 25, 25, 14, 14);
                using (var satBrush = new SolidBrush(satC)) { g.FillEllipse(satBrush, 47, 13, 8, 8); g.FillEllipse(satBrush, 10, 44, 6, 6); }

                IntPtr hIcon = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
                finally { Native.DestroyIcon(hIcon); }
            }
        }
    }

    class AdaptiveColorTable : ProfessionalColorTable {
        private readonly bool _light;
        private readonly Color _accent;
        public AdaptiveColorTable(bool light, Color accent) { _light = light; _accent = accent; }
        public override Color ToolStripDropDownBackground { get { return _light ? Color.FromArgb(245, 246, 250) : Color.FromArgb(28, 30, 35); } }
        public override Color MenuBorder { get { return _light ? Color.FromArgb(205, 208, 216) : Color.FromArgb(60, 62, 68); } }
        public override Color MenuItemBorder { get { return _accent; } }
        public override Color MenuItemSelected { get { return _light ? Color.FromArgb(226, 232, 242) : Color.FromArgb(55, 55, 62); } }
        public override Color MenuItemSelectedGradientBegin { get { return MenuItemSelected; } }
        public override Color MenuItemSelectedGradientEnd { get { return MenuItemSelected; } }
        public override Color ImageMarginGradientBegin { get { return ToolStripDropDownBackground; } }
        public override Color ImageMarginGradientMiddle { get { return ToolStripDropDownBackground; } }
        public override Color ImageMarginGradientEnd { get { return ToolStripDropDownBackground; } }
        public override Color SeparatorDark { get { return _light ? Color.FromArgb(215, 218, 224) : Color.FromArgb(60, 62, 68); } }
        public override Color SeparatorLight { get { return ToolStripDropDownBackground; } }
    }

    class AdaptiveMenuRenderer : ToolStripProfessionalRenderer {
        private readonly bool _light;
        private readonly Color _accent;
        public AdaptiveMenuRenderer(bool light, Color accent) : base(new AdaptiveColorTable(light, accent)) { _light = light; _accent = accent; RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
            Color enabledCol = _light ? Color.FromArgb(28, 30, 35) : Color.FromArgb(235, 238, 245);
            Color disabledCol = _light ? Color.FromArgb(145, 148, 156) : Color.FromArgb(120, 124, 134);
            e.TextColor = e.Item.Enabled ? enabledCol : disabledCol;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = _accent; base.OnRenderArrow(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) {
            var r = e.ImageRectangle;
            using (var b = new SolidBrush(_accent)) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.FillEllipse(b, r.X + 4, r.Y + 4, r.Width - 8, r.Height - 8); }
        }
    }
    class ScreenHistoryBuffer {
        private readonly List<ScreenFrame> _frames = new List<ScreenFrame>();
        private readonly ImageCodecInfo _jpgCodec;
        private readonly StringBuilder _sb = new StringBuilder(128);
        private const int GridW = 32, GridH = 18, GridTotal = 576;
        private readonly int[] _prevGrid = new int[GridTotal];
        private readonly double[] _noiseHeat = new double[GridTotal];
        private bool _hasPrev = false, _pendingTypingCommit = false;
        private uint _lastRecordedInputTick = 0, _lastTypingTick = 0;
        private int _lastBoundsW = 0, _lastBoundsH = 0;

        public int SkippedByLearning { get; private set; }
        public int LearnedNoiseBlocks { get { int c = 0; for (int i = 0; i < GridTotal; i++) if (_noiseHeat[i] > 0.50) c++; return c; } }
        public ScreenHistoryBuffer() { foreach (var c in ImageCodecInfo.GetImageEncoders()) if (c.FormatID == ImageFormat.Jpeg.Guid) { _jpgCodec = c; break; } }
        public int Count { get { lock (_frames) return _frames.Count; } }
        public long TotalBytes { get { lock (_frames) { long s = 0; foreach (var f in _frames) s += f.JpegBytes.Length; return s; } } }
        public void Clear() { lock (_frames) _frames.Clear(); }
        public List<ScreenFrame> GetSnapshotList() { lock (_frames) return new List<ScreenFrame>(_frames); }

        public bool IsFullscreenAppActive() {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == Native.GetShellWindow()) return false;
            _sb.Clear(); Native.GetClassName(fg, _sb, _sb.Capacity);
            string cls = _sb.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;
            Native.RECT r; if (!Native.GetWindowRect(fg, out r)) return false;
            var scr = Screen.FromHandle(fg).Bounds;
            return (r.Left <= scr.Left && r.Top <= scr.Top && r.Right >= scr.Right && r.Bottom >= scr.Bottom);
        }

        public bool IsUserIdle(int sec) {
            var lii = new Native.LASTINPUTINFO { cbSize = 8 };
            return Native.GetLastInputInfo(ref lii) && unchecked((uint)Environment.TickCount - lii.dwTime) > (uint)(sec * 1000);
        }

        private Rectangle GetTargetBounds(AppConfig cfg) {
            if (!cfg.FollowActiveMonitor) return Screen.PrimaryScreen.Bounds;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != Native.GetShellWindow()) {
                var scr = Screen.FromHandle(fg);
                if (scr != null) return scr.Bounds;
            }
            return Screen.FromPoint(Cursor.Position).Bounds;
        }

        public void AddSystemEvent(string eventTitle) {
            try {
                using (var bmp = new Bitmap(640, 360, PixelFormat.Format24bppRgb))
                using (var g = Graphics.FromImage(bmp))
                using (var fTitle = new Font("Yu Gothic UI", 14f, FontStyle.Bold))
                using (var fSub = new Font("Yu Gothic UI", 10f)) {
                    g.Clear(Color.FromArgb(28, 30, 35));
                    g.DrawString("SYSTEM EVENT LOG", fSub, Brushes.Cyan, 36, 40);
                    g.DrawString(eventTitle, fTitle, Brushes.White, 36, 72);
                    g.DrawString(DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss"), fSub, Brushes.Silver, 36, 115);
                    using (var ms = new MemoryStream()) {
                        bmp.Save(ms, _jpgCodec, null);
                        lock (_frames) _frames.Add(new ScreenFrame { Timestamp = DateTime.Now, WindowTitle = "[Event] " + eventTitle, JpegBytes = ms.ToArray() });
                    }
                }
            } catch { }
        }
        public void CaptureIfChanged(AppConfig cfg, bool force) {
            try {
                var bounds = GetTargetBounds(cfg);
                if (bounds.Width != _lastBoundsW || bounds.Height != _lastBoundsH) { _lastBoundsW = bounds.Width; _lastBoundsH = bounds.Height; _hasPrev = false; }
                int sw = Math.Max(320, bounds.Width * cfg.ScalePercent / 100), sh = Math.Max(200, bounds.Height * cfg.ScalePercent / 100);
                var lii = new Native.LASTINPUTINFO { cbSize = 8 };
                bool hasRecentUserInput = Native.GetLastInputInfo(ref lii) && (lii.dwTime != _lastRecordedInputTick);

                using (var rawBmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb))
                using (var gRaw = Graphics.FromImage(rawBmp)) {
                    gRaw.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
                    var bd = rawBmp.LockBits(new Rectangle(0, 0, bounds.Width, bounds.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                    bool[] changedMap = new bool[GridTotal]; double[] rawDiffMap = new double[GridTotal]; int rawChangedBlocks = 0;
                    try {
                        int stride = bd.Stride; IntPtr scan0 = bd.Scan0; byte[] rowBuf = new byte[stride];
                        for (int gy = 0; gy < GridH; gy++) {
                            int py = Math.Min(bounds.Height - 1, (gy * bounds.Height + bounds.Height / 2) / GridH);
                            Marshal.Copy(IntPtr.Add(scan0, py * stride), rowBuf, 0, stride);
                            for (int gx = 0; gx < GridW; gx++) {
                                int idx = gy * GridW + gx, px = Math.Min(bounds.Width - 1, (gx * bounds.Width + bounds.Width / 2) / GridW), off = px * 3;
                                int packed = (rowBuf[off + 2] << 16) | (rowBuf[off + 1] << 8) | rowBuf[off];
                                if (!_hasPrev) { _prevGrid[idx] = packed; continue; }
                                int diff = Math.Abs(rowBuf[off + 2] - ((_prevGrid[idx] >> 16) & 0xFF)) + Math.Abs(rowBuf[off + 1] - ((_prevGrid[idx] >> 8) & 0xFF)) + Math.Abs(rowBuf[off] - (_prevGrid[idx] & 0xFF));
                                _prevGrid[idx] = packed;
                                if (diff > 28) { changedMap[idx] = true; rawDiffMap[idx] = diff / 45.0; rawChangedBlocks++; }
                            }
                        }
                    } finally { rawBmp.UnlockBits(bd); }

                    bool isLocNoise = (rawChangedBlocks > 0 && rawChangedBlocks < GridTotal * 0.15 && !hasRecentUserInput);
                    double weightedChange = 0.0;
                    for (int i = 0; i < GridTotal; i++) {
                        if (changedMap[i]) {
                            weightedChange += rawDiffMap[i] * (1.0 - Math.Min(0.96, _noiseHeat[i] * 1.15 * (hasRecentUserInput ? 0.35 : 1.0)));
                            if (isLocNoise) _noiseHeat[i] = Math.Min(0.92, _noiseHeat[i] + cfg.NoiseLearnRate * 0.55);
                        } else _noiseHeat[i] = Math.Max(0.0, _noiseHeat[i] - cfg.NoiseLearnRate * 0.85);
                    }
                    if (LearnedNoiseBlocks > GridTotal * 0.25) for (int i = 0; i < GridTotal; i++) _noiseHeat[i] *= 0.6;

                    if (hasRecentUserInput) { _lastTypingTick = lii.dwTime; _pendingTypingCommit = true; }
                    bool typingSettled = _pendingTypingCommit && !hasRecentUserInput && rawChangedBlocks > 0 && (unchecked((uint)Environment.TickCount - _lastTypingTick) >= 1000);
                    bool shouldSave = force || !_hasPrev || Count == 0 || (weightedChange >= cfg.ChangeThreshold) || typingSettled;
                    if (shouldSave) _pendingTypingCommit = false;
                    _hasPrev = true;
                    if (!shouldSave) { if (rawChangedBlocks > 0) SkippedByLearning++; return; }
                    if (hasRecentUserInput) _lastRecordedInputTick = lii.dwTime;

                    using (var scaled = new Bitmap(sw, sh, PixelFormat.Format24bppRgb))
                    using (var gSc = Graphics.FromImage(scaled)) {
                        gSc.InterpolationMode = InterpolationMode.Bilinear; gSc.DrawImage(rawBmp, 0, 0, sw, sh);
                        using (var ms = new MemoryStream()) using (var ep = new EncoderParameters(1)) {
                            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, cfg.JpegQuality);
                            scaled.Save(ms, _jpgCodec, ep);
                            _sb.Clear(); IntPtr fg = Native.GetForegroundWindow(); if (fg != IntPtr.Zero) Native.GetWindowText(fg, _sb, _sb.Capacity);
                            lock (_frames) { _frames.Add(new ScreenFrame { Timestamp = DateTime.Now, WindowTitle = _sb.Length > 0 ? _sb.ToString() : "Desktop", JpegBytes = ms.ToArray() }); while (_frames.Count > cfg.MaxFrames) _frames.RemoveAt(0); }
                        }
                    }
                }
            } catch { }
        }
    }
    class TimelineFilmstrip : Control {
        public List<ScreenFrame> Frames = new List<ScreenFrame>();
        public int CurrentIndex = 0;
        public ThemeAccent Theme = ThemeAccent.Cyan;
        public event Action<int> IndexChanged;
        private readonly Dictionary<int, Bitmap> _thumbCache = new Dictionary<int, Bitmap>();
        private readonly Font _tipFont = new Font("Yu Gothic UI", 8f, FontStyle.Bold);
        private int _scrollOffsetX = 0, _dragStartX = 0, _dragStartScroll = 0, _hoverIdx = -1, _hoverMouseX = 0;
        private bool _isDragging = false, _moved = false;
        private const int ThumbW = 104, ThumbH = 60, Gap = 6, Pad = 10;

        public TimelineFilmstrip() { DoubleBuffered = true; Height = 82; Cursor = Cursors.Hand; }
        public void ClearThumbCache() { foreach (var b in _thumbCache.Values) b.Dispose(); _thumbCache.Clear(); }

        private Color GetAppColor(string title) {
            int hash = 17; string key = title ?? "";
            int dash = key.LastIndexOf('-'); if (dash > 0) key = key.Substring(dash);
            foreach (char c in key) hash = hash * 31 + c;
            double rad = (Math.Abs(hash) % 360) * Math.PI / 180.0;
            int r = (int)(130 + 95 * Math.Sin(rad)), g = (int)(140 + 95 * Math.Sin(rad + 2.1)), b = (int)(160 + 95 * Math.Sin(rad + 4.2));
            return Color.FromArgb(240, Math.Max(40, Math.Min(255, r)), Math.Max(40, Math.Min(255, g)), Math.Max(40, Math.Min(255, b)));
        }

        private Bitmap GetThumb(int idx) {
            Bitmap bmp;
            if (_thumbCache.TryGetValue(idx, out bmp)) return bmp;
            if (_thumbCache.Count > 45) ClearThumbCache();
            using (var ms = new MemoryStream(Frames[idx].JpegBytes))
            using (var src = Image.FromStream(ms)) {
                bmp = new Bitmap(ThumbW, ThumbH, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(bmp)) { g.InterpolationMode = InterpolationMode.Bilinear; g.DrawImage(src, 0, 0, ThumbW, ThumbH); }
            }
            _thumbCache[idx] = bmp;
            return bmp;
        }

        public void EnsureVisible(int idx) {
            int itemSpan = ThumbW + Gap;
            int totalW = Pad * 2 + Frames.Count * itemSpan - Gap;
            int maxScroll = Math.Max(0, totalW - Width);
            _scrollOffsetX = Math.Max(0, Math.Min(maxScroll, Pad + idx * itemSpan - (Width / 2 - ThumbW / 2)));
        }

        public void SetIdx(int idx, bool centerView) {
            if (Frames.Count == 0) return;
            CurrentIndex = Math.Max(0, Math.Min(Frames.Count - 1, idx));
            if (centerView) EnsureVisible(CurrentIndex);
            Invalidate();
            if (IndexChanged != null) IndexChanged(CurrentIndex);
        }

        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Frames.Count > 0) { _isDragging = true; _moved = false; _dragStartX = e.X; _dragStartScroll = _scrollOffsetX; } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) {
            if (_isDragging && Frames.Count > 0) {
                int dx = e.X - _dragStartX; if (Math.Abs(dx) > 4) _moved = true;
                int maxScroll = Math.Max(0, Pad * 2 + Frames.Count * (ThumbW + Gap) - Gap - Width);
                _scrollOffsetX = Math.Max(0, Math.Min(maxScroll, _dragStartScroll - dx)); _hoverIdx = -1; Invalidate();
            } else if (Frames.Count > 0) {
                int worldX = e.X + _scrollOffsetX - Pad, idx = worldX / (ThumbW + Gap);
                int newHover = (worldX >= 0 && idx >= 0 && idx < Frames.Count && (worldX % (ThumbW + Gap)) <= ThumbW) ? idx : -1;
                if (newHover != _hoverIdx || newHover != -1) { _hoverIdx = newHover; _hoverMouseX = e.X; Invalidate(); }
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { if (_hoverIdx != -1) { _hoverIdx = -1; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (_isDragging && !_moved && Frames.Count > 0) { int idx = (e.X + _scrollOffsetX - Pad) / (ThumbW + Gap); if (idx >= 0 && idx < Frames.Count) SetIdx(idx, false); } _isDragging = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { SetIdx(CurrentIndex + (e.Delta > 0 ? -1 : 1), true); base.OnMouseWheel(e); }

        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.FromArgb(24, 26, 31));
            if (Frames.Count == 0) return;
            Color edgeCol = ThemePalette.GetEdgeColor(Theme), baseCol = ThemePalette.GetBaseColor(Theme);
            int itemSpan = ThumbW + Gap, first = Math.Max(0, (_scrollOffsetX - Pad) / itemSpan), last = Math.Min(Frames.Count - 1, (_scrollOffsetX + Width) / itemSpan + 1);

            for (int i = first; i <= last; i++) {
                int x = Pad + i * itemSpan - _scrollOffsetX, y = 12;
                g.DrawImage(GetThumb(i), x, y, ThumbW, ThumbH);
                using (var bTop = new SolidBrush(GetAppColor(Frames[i].WindowTitle))) g.FillRectangle(bTop, x, y - 4, ThumbW, 3);
                if (i == CurrentIndex) { using (var penSel = new Pen(edgeCol, 2.5f)) g.DrawRectangle(penSel, x - 1, y - 1, ThumbW + 2, ThumbH + 2); }
                else {
                    using (var dim = new SolidBrush(Color.FromArgb(75, 10, 12, 16))) g.FillRectangle(dim, x, y, ThumbW, ThumbH);
                    using (var penDim = new Pen(Color.FromArgb(60, 62, 68), 1f)) g.DrawRectangle(penDim, x, y, ThumbW, ThumbH);
                }
            }

            if (_hoverIdx >= 0 && _hoverIdx < Frames.Count && !_isDragging) {
                var hf = Frames[_hoverIdx];
                string tip = string.Format("{0:HH:mm:ss} | {1}", hf.Timestamp, hf.WindowTitle);
                if (tip.Length > 42) tip = tip.Substring(0, 41) + "…";
                SizeF sz = g.MeasureString(tip, _tipFont);
                int bw = (int)sz.Width + 12, bh = 20, bx = Math.Max(6, Math.Min(Width - bw - 6, _hoverMouseX - bw / 2));
                using (var bBg = new SolidBrush(Color.FromArgb(235, 28, 30, 35))) g.FillRectangle(bBg, bx, 1, bw, bh);
                using (var pBd = new Pen(edgeCol, 1f)) g.DrawRectangle(pBd, bx, 1, bw, bh);
                using (var bTx = new SolidBrush(Color.FromArgb(235, 238, 245))) g.DrawString(tip, _tipFont, bTx, bx + 6, 3);
            }

            int totalW = Math.Max(1, Frames.Count * itemSpan), barTrackY = Height - 5;
            using (var trk = new SolidBrush(Color.FromArgb(42, 44, 52))) g.FillRectangle(trk, Pad, barTrackY, Width - Pad * 2, 3);
            int indW = Math.Max(28, (int)((Width - Pad * 2) * Math.Min(1.0, (double)Width / totalW)));
            int indX = Pad + (int)((Width - Pad * 2 - indW) * Math.Min(1.0, (double)_scrollOffsetX / Math.Max(1, totalW - Width + Pad * 2)));
            using (var ind = new SolidBrush(baseCol)) g.FillRectangle(ind, indX, barTrackY, indW, 3);
        }

        protected override void Dispose(bool disposing) { if (disposing) { ClearThumbCache(); _tipFont.Dispose(); } base.Dispose(disposing); }
    }
    static class NativeOcr {
        private static object _engine;
        private static System.Reflection.MethodInfo _asTaskMethod;

        private static object AwaitWinRt(object asyncOp, Type resultType) {
            if (_asTaskMethod == null) {
                var extType = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                foreach (var m in extType.GetMethods()) {
                    if (m.Name == "AsTask" && m.IsGenericMethod && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1") { _asTaskMethod = m; break; }
                }
            }
            var task = (System.Threading.Tasks.Task)_asTaskMethod.MakeGenericMethod(resultType).Invoke(null, new object[] { asyncOp });
            task.Wait();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        public static string CleanSpaces(string raw) {
            if (string.IsNullOrEmpty(raw)) return raw;
            var lines = raw.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder();
            for (int l = 0; l < lines.Length; l++) {
                string line = lines[l].Trim();
                for (int i = 0; i < line.Length; i++) {
                    if (line[i] == ' ' && i > 0 && i + 1 < line.Length) {
                        if (line[i - 1] > 0x2E80 || line[i + 1] > 0x2E80) continue;
                    }
                    sb.Append(line[i]);
                }
                if (l < lines.Length - 1) sb.AppendLine();
            }
            return sb.ToString();
        }

        public static string ExtractText(Image srcImage, Rectangle? normCrop) {
            try {
                var tOcr = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows.Media, ContentType=WindowsRuntime");
                var tDec = Type.GetType("Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics, ContentType=WindowsRuntime");
                var tSwBmp = Type.GetType("Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics, ContentType=WindowsRuntime");
                var tOcrRes = Type.GetType("Windows.Media.Ocr.OcrResult, Windows.Media, ContentType=WindowsRuntime");
                var tRas = Type.GetType("Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage, ContentType=WindowsRuntime");
                var tDw = Type.GetType("Windows.Storage.Streams.DataWriter, Windows.Storage, ContentType=WindowsRuntime");
                var tIRas = Type.GetType("Windows.Storage.Streams.IRandomAccessStream, Windows.Storage, ContentType=WindowsRuntime");
                if (tOcr == null || tDec == null) return "WinRT OCRランタイムが見つかりません。";

                if (_engine == null) {
                    _engine = tOcr.GetMethod("TryCreateFromUserProfileLanguages").Invoke(null, null);
                    if (_engine == null) return "OCRエンジンの初期化に失敗しました。";
                }
                Rectangle crop = new Rectangle(0, 0, srcImage.Width, srcImage.Height);
                if (normCrop.HasValue && normCrop.Value.Width > 8 && normCrop.Value.Height > 8) crop = Rectangle.Intersect(crop, normCrop.Value);
                int scale = (crop.Width < 1200 && crop.Height < 800) ? 2 : 1;
                int outW = Math.Max(32, crop.Width * scale), outH = Math.Max(32, crop.Height * scale);
                using (var upBmp = new Bitmap(outW, outH, PixelFormat.Format32bppPArgb))
                using (var g = Graphics.FromImage(upBmp)) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.SmoothingMode = SmoothingMode.HighQuality;
                    g.DrawImage(srcImage, new Rectangle(0, 0, outW, outH), crop, GraphicsUnit.Pixel);
                    using (var ms = new MemoryStream()) {
                        upBmp.Save(ms, ImageFormat.Bmp);
                        object ras = Activator.CreateInstance(tRas), dw = Activator.CreateInstance(tDw, new object[] { ras });
                        tDw.GetMethod("WriteBytes").Invoke(dw, new object[] { ms.ToArray() });
                        AwaitWinRt(tDw.GetMethod("StoreAsync").Invoke(dw, null), typeof(uint));
                        tDw.GetMethod("DetachStream").Invoke(dw, null);
                        tRas.GetMethod("Seek").Invoke(ras, new object[] { 0UL });

                        object dec = AwaitWinRt(tDec.GetMethod("CreateAsync", new[] { tIRas }).Invoke(null, new object[] { ras }), tDec);
                        object swBmp = AwaitWinRt(tDec.GetMethod("GetSoftwareBitmapAsync", Type.EmptyTypes).Invoke(dec, null), tSwBmp);
                        object res = AwaitWinRt(tOcr.GetMethod("RecognizeAsync").Invoke(_engine, new object[] { swBmp }), tOcrRes);

                        var sb = new StringBuilder();
                        foreach (var line in (System.Collections.IEnumerable)tOcrRes.GetProperty("Lines").GetValue(res, null)) {
                            string txt = (string)line.GetType().GetProperty("Text").GetValue(line, null);
                            if (!string.IsNullOrEmpty(txt)) sb.AppendLine(txt);
                        }
                        if (swBmp is IDisposable) ((IDisposable)swBmp).Dispose();
                        if (ras is IDisposable) ((IDisposable)ras).Dispose();
                        string outTxt = sb.ToString().Trim();
                        return string.IsNullOrEmpty(outTxt) ? "(指定範囲から文字は検出されませんでした)" : outTxt;
                    }
                }
            } catch (Exception ex) { return "OCRエラー: " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message); }
        }
    }

    class OcrToastCard : Control {
        public ThemeAccent Theme = ThemeAccent.Cyan;
        private string _title = "", _body = "";
        private int _alpha = 0, _holdTicks = 0;
        private readonly Timer _animTimer;
        private readonly Font _fTitle = new Font("Yu Gothic UI", 8.8f, FontStyle.Bold), _fHint = new Font("Yu Gothic UI", 7.5f), _fBody = new Font("Yu Gothic UI", 8.8f);

        public OcrToastCard() {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent; Width = 360; Height = 112; Visible = false; Cursor = Cursors.Hand;
            _animTimer = new Timer { Interval = 25 };
            _animTimer.Tick += (s, e) => { if (_holdTicks > 0) { _holdTicks--; return; } _alpha = Math.Max(0, _alpha - 16); if (_alpha == 0) { _animTimer.Stop(); Visible = false; } Invalidate(); };
            Click += (s, e) => { _holdTicks = 0; _alpha = 0; _animTimer.Stop(); Visible = false; };
        }

        public void ShowToast(string title, string body) {
            _title = title; _body = body.Length > 140 ? body.Substring(0, 138) + "…" : body;
            _alpha = 242; _holdTicks = 160; Visible = true; BringToFront(); Invalidate(); _animTimer.Start();
        }

        protected override void OnPaint(PaintEventArgs e) {
            if (_alpha <= 0) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; int a = _alpha;
            Color edge = ThemePalette.GetEdgeColor(Theme), baseCol = ThemePalette.GetBaseColor(Theme);
            var rect = new Rectangle(1, 1, Width - 3, Height - 3);
            using (var bg = new SolidBrush(Color.FromArgb(a, 28, 30, 35))) g.FillRectangle(bg, rect);
            using (var acc = new LinearGradientBrush(new Rectangle(1, 1, 4, Height - 3), Color.FromArgb(a, edge), Color.FromArgb(a, baseCol), 90f)) g.FillRectangle(acc, 1, 1, 4, Height - 3);
            using (var border = new Pen(Color.FromArgb(Math.Min(255, a), 60, 62, 68), 1f)) g.DrawRectangle(border, rect);
            using (var bTitle = new SolidBrush(Color.FromArgb(a, edge))) g.DrawString(_title, _fTitle, bTitle, 14, 10);
            using (var bHint = new SolidBrush(Color.FromArgb((int)(a * 0.6), 170, 180, 195))) g.DrawString("クリックで閉じる", _fHint, bHint, Width - 86, 12);
            using (var bBody = new SolidBrush(Color.FromArgb(a, 235, 238, 245))) g.DrawString(_body, _fBody, bBody, new RectangleF(14, 32, Width - 26, Height - 40));
        }

        protected override void Dispose(bool disposing) { if (disposing) { _animTimer.Dispose(); _fTitle.Dispose(); _fHint.Dispose(); _fBody.Dispose(); } base.Dispose(disposing); }
    }
    class HistoryCanvas : Panel {
        public Image CanvasImage;
        public HistoryCanvas() {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(18, 22, 32);
            Cursor = Cursors.Cross;
            TabStop = true;
        }
        protected override void Dispose(bool disposing) {
            if (disposing && CanvasImage != null) { CanvasImage.Dispose(); CanvasImage = null; }
            base.Dispose(disposing);
        }
    }

    class HistoryViewerForm : Form {
        private readonly List<ScreenFrame> _allFrames;
        private List<ScreenFrame> _frames;
        private readonly AppConfig _cfg;
        private readonly HistoryCanvas _pic;
        private readonly Label _lblHeader, _lblStatusLeft, _lblStatusMid, _lblStatusRight;
        private readonly TimelineFilmstrip _filmstrip;
        private readonly Button _btnPin;
        private readonly TextBox _txtSearch;
        private readonly OcrToastCard _toast;
        private bool _selecting = false, _panning = false, _spaceDown = false;
        private Point _selStart, _selEnd, _panStart;
        private PointF _panOffset = PointF.Empty, _panStartOffset = PointF.Empty;
        private float _zoomFactor = 1.0f;
        private Rectangle _selRectCtrl = Rectangle.Empty;

        public HistoryViewerForm(List<ScreenFrame> frames, AppConfig cfg) {
            _cfg = cfg; _allFrames = frames; _frames = new List<ScreenFrame>(frames);
            Color edgeCol = ThemePalette.GetEdgeColor(cfg.Theme);
            Text = "ChronoScreen - スクリーン履歴ビューア";
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(20, 22, 26); ForeColor = Color.FromArgb(235, 238, 245);
            TopMost = true; KeyPreview = true; DoubleBuffered = true;
            var wa = Screen.PrimaryScreen.WorkingArea;
            Width = (int)(wa.Width * 0.82); Height = (int)(wa.Height * 0.84);

            var topBar = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Color.FromArgb(28, 30, 35), Padding = new Padding(12, 6, 10, 6) };
            _lblHeader = new Label { Dock = DockStyle.Fill, Text = "  ChronoScreen  |  左ドラッグ:文字認識コピー / Ctrl+ホイール:拡大 / Space+左ドラッグ:移動", Font = new Font("Yu Gothic UI", 9.0f, FontStyle.Bold), ForeColor = edgeCol, TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.SizeAll };
            MouseEventHandler dragHandler = (s, e) => { if (e.Button == MouseButtons.Left) { ActiveControl = _pic; Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, 0x2, 0); } };
            topBar.MouseDown += dragHandler; _lblHeader.MouseDown += dragHandler;

            var btnClose = MakeFlatBtn("✕", Color.FromArgb(180, 50, 68), 36); btnClose.Click += (s, e) => Close();
            var btnSave = MakeFlatBtn("PNG保存", Color.FromArgb(55, 55, 62), 72); btnSave.Click += OnSaveClick;
            var btnCopy = MakeFlatBtn("画像コピー", Color.FromArgb(42, 110, 190), 82); btnCopy.Click += OnCopyClick;
            var btnNextApp = MakeFlatBtn("次のウィンドウ >|", Color.FromArgb(55, 55, 62), 106); btnNextApp.Click += (s, e) => { ActiveControl = _pic; JumpApp(1); };
            var btnPrevApp = MakeFlatBtn("|< 前のウィンドウ", Color.FromArgb(55, 55, 62), 106); btnPrevApp.Click += (s, e) => { ActiveControl = _pic; JumpApp(-1); };

            _txtSearch = new TextBox { Width = 165, Dock = DockStyle.Right, TabStop = false, BackColor = Color.FromArgb(20, 22, 26), ForeColor = Color.FromArgb(235, 238, 245), BorderStyle = BorderStyle.FixedSingle, Font = new Font("Yu Gothic UI", 9f), Margin = new Padding(0, 2, 8, 2) };
            _txtSearch.TextChanged += (s, e) => ApplyFilter(_txtSearch.Text);
            _txtSearch.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape) {
                    if (e.KeyCode == Keys.Escape && _txtSearch.Text.Length > 0) _txtSearch.Clear();
                    ActiveControl = _pic; _pic.Focus(); e.SuppressKeyPress = true; e.Handled = true;
                }
            };
            var lblSearch = new Label { Text = "絞り込み:", Width = 62, Dock = DockStyle.Right, ForeColor = Color.FromArgb(175, 185, 200), Font = new Font("Yu Gothic UI", 8.5f), TextAlign = ContentAlignment.MiddleRight };
            topBar.Controls.AddRange(new Control[] { _lblHeader, lblSearch, _txtSearch, btnPrevApp, btnNextApp, btnCopy, btnSave, btnClose });

            _filmstrip = new TimelineFilmstrip { Dock = DockStyle.Bottom, Frames = _frames, Theme = cfg.Theme };
            _filmstrip.IndexChanged += ShowFrame;
            _filmstrip.MouseDown += (s, e) => { ActiveControl = _pic; _pic.Focus(); };

            var statusBar = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Color.FromArgb(28, 30, 35), Padding = new Padding(10, 0, 12, 0) };
            _btnPin = new Button { Text = "最前面: 有効", Dock = DockStyle.Left, Width = 96, TabStop = false, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(28, 30, 35), ForeColor = Color.FromArgb(210, 214, 224), Font = new Font("Yu Gothic UI", 8.5f), TextAlign = ContentAlignment.MiddleLeft };
            _btnPin.FlatAppearance.BorderSize = 0; _btnPin.Click += (s, e) => { TopMost = !TopMost; _btnPin.Text = TopMost ? "最前面: 有効" : "最前面: 無効"; ActiveControl = _pic; };
            _lblStatusLeft = new Label { Dock = DockStyle.Left, Width = 148, ForeColor = Color.FromArgb(175, 180, 192), Font = new Font("Yu Gothic UI", 8.5f), TextAlign = ContentAlignment.MiddleLeft };
            _lblStatusMid = new Label { Dock = DockStyle.Fill, ForeColor = Color.FromArgb(235, 238, 245), Font = new Font("Yu Gothic UI", 8.5f), TextAlign = ContentAlignment.MiddleLeft };
            _lblStatusRight = new Label { Dock = DockStyle.Right, Width = 135, ForeColor = edgeCol, Font = new Font("Yu Gothic UI", 8.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            statusBar.Controls.AddRange(new Control[] { _lblStatusMid, _lblStatusLeft, _btnPin, _lblStatusRight });

            _toast = new OcrToastCard { Theme = cfg.Theme };
            _pic = new HistoryCanvas { Dock = DockStyle.Fill };
            _pic.Controls.Add(_toast);
            _pic.Resize += (s, e) => { _toast.Location = new Point(_pic.ClientSize.Width - _toast.Width - 16, _pic.ClientSize.Height - _toast.Height - 16); };
            _pic.MouseWheel += OnPicMouseWheel; _pic.MouseDown += OnPicMouseDown; _pic.MouseMove += OnPicMouseMove; _pic.MouseUp += OnPicMouseUp;
            _pic.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Right) ResetZoom(); };
            _pic.Paint += OnPicPaint;

            Controls.AddRange(new Control[] { _pic, topBar, _filmstrip, statusBar });
            Shown += (s, e) => { ActiveControl = _pic; _pic.Focus(); };
            KeyDown += OnViewerKeyDown;
            KeyUp += (s, e) => { if (e.KeyCode == Keys.Space) { _spaceDown = false; _panning = false; _pic.Cursor = Cursors.Cross; } };
            if (_frames.Count > 0) _filmstrip.SetIdx(_frames.Count - 1, true);
        }
        private void OnViewerKeyDown(object sender, KeyEventArgs e) {
            if (_txtSearch.Focused) return;
            if (e.KeyCode == Keys.Space) {
                if (!_spaceDown) { _spaceDown = true; _pic.Cursor = Cursors.SizeAll; }
                e.SuppressKeyPress = true; e.Handled = true;
            }
            else if (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0) ResetZoom();
            else if (e.Control && e.KeyCode == Keys.F) { _txtSearch.Focus(); _txtSearch.SelectAll(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) {
                if (_selRectCtrl.Width > 0) { _selRectCtrl = Rectangle.Empty; _pic.Invalidate(); }
                else if (_zoomFactor > 1.01f) ResetZoom();
                else Close();
            }
            else if (e.KeyCode == Keys.Left) _filmstrip.SetIdx(_filmstrip.CurrentIndex - 1, true);
            else if (e.KeyCode == Keys.Right) _filmstrip.SetIdx(_filmstrip.CurrentIndex + 1, true);
        }

        private void ApplyFilter(string query) {
            string q = (query ?? "").Trim();
            if (string.IsNullOrEmpty(q)) _frames = new List<ScreenFrame>(_allFrames);
            else {
                var filtered = new List<ScreenFrame>();
                foreach (var f in _allFrames) if (f.WindowTitle != null && f.WindowTitle.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) filtered.Add(f);
                _frames = filtered;
            }
            _filmstrip.ClearThumbCache();
            _filmstrip.Frames = _frames;
            if (_frames.Count > 0) _filmstrip.SetIdx(_frames.Count - 1, true);
            else { if (_pic.CanvasImage != null) { _pic.CanvasImage.Dispose(); _pic.CanvasImage = null; } _pic.Invalidate(); _lblStatusMid.Text = "一致する履歴がありません"; _lblStatusRight.Text = "0/0"; }
        }

        private void ResetZoom() { _zoomFactor = 1.0f; _panOffset = PointF.Empty; _selRectCtrl = Rectangle.Empty; _pic.Invalidate(); UpdateZoomLabel(); }
        private void UpdateZoomLabel() { if (_frames.Count > 0) _lblStatusRight.Text = string.Format("{0:F0}% | {1}/{2}", _zoomFactor * 100, _filmstrip.CurrentIndex + 1, _frames.Count); }
        private RectangleF GetDisplayRect() { if (_pic.CanvasImage == null) return RectangleF.Empty; int iw = _pic.CanvasImage.Width, ih = _pic.CanvasImage.Height, cw = _pic.ClientSize.Width, ch = _pic.ClientSize.Height; float eff = Math.Min((float)cw / iw, (float)ch / ih) * _zoomFactor; return new RectangleF((cw - iw * eff) * 0.5f + _panOffset.X, (ch - ih * eff) * 0.5f + _panOffset.Y, iw * eff, ih * eff); }

        private void OnPicMouseWheel(object sender, MouseEventArgs e) {
            if ((ModifierKeys & Keys.Control) == Keys.Control && _pic.CanvasImage != null) {
                float oldZoom = _zoomFactor, nextZoom = Math.Max(1.0f, Math.Min(6.0f, _zoomFactor * (e.Delta > 0 ? 1.25f : 0.8f)));
                if (Math.Abs(nextZoom - 1.0f) < 0.05f) { ResetZoom(); return; }
                float ratio = nextZoom / oldZoom, cx = _pic.ClientSize.Width * 0.5f, cy = _pic.ClientSize.Height * 0.5f;
                _panOffset = new PointF((e.X - cx) - ((e.X - cx) - _panOffset.X) * ratio, (e.Y - cy) - ((e.Y - cy) - _panOffset.Y) * ratio);
                _zoomFactor = nextZoom; _selRectCtrl = Rectangle.Empty; _pic.Invalidate(); UpdateZoomLabel();
            } else _filmstrip.SetIdx(_filmstrip.CurrentIndex + (e.Delta > 0 ? -1 : 1), true);
        }

        private void OnPicMouseDown(object sender, MouseEventArgs e) {
            ActiveControl = _pic; _pic.Focus();
            if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && _spaceDown)) { _panning = true; _panStart = e.Location; _panStartOffset = _panOffset; _pic.Cursor = Cursors.SizeAll; }
            else if (e.Button == MouseButtons.Left) { _selecting = true; _selStart = _selEnd = e.Location; _selRectCtrl = Rectangle.Empty; _pic.Invalidate(); }
            else if (e.Button == MouseButtons.Right) { _selRectCtrl = Rectangle.Empty; _pic.Invalidate(); _lblStatusMid.Text = "範囲選択を解除しました"; }
        }
        private void OnPicMouseMove(object sender, MouseEventArgs e) {
            if (_panning) { _panOffset = new PointF(_panStartOffset.X + (e.X - _panStart.X), _panStartOffset.Y + (e.Y - _panStart.Y)); _selRectCtrl = Rectangle.Empty; _pic.Invalidate(); }
            else if (_selecting) { _selEnd = e.Location; _selRectCtrl = new Rectangle(Math.Min(_selStart.X, _selEnd.X), Math.Min(_selStart.Y, _selEnd.Y), Math.Abs(_selEnd.X - _selStart.X), Math.Abs(_selEnd.Y - _selStart.Y)); _pic.Invalidate(); }
        }

        private void OnPicMouseUp(object sender, MouseEventArgs e) {
            if (_panning) { _panning = false; _pic.Cursor = _spaceDown ? Cursors.SizeAll : Cursors.Cross; }
            if (_selecting) {
                _selecting = false;
                if (_selRectCtrl.Width < 8 || _selRectCtrl.Height < 8) { _selRectCtrl = Rectangle.Empty; _pic.Invalidate(); return; }
                _pic.Invalidate();
                RunAutoSelectionOcr();
            }
        }

        private void RunAutoSelectionOcr() {
            var crop = GetImageCropRect();
            if (!crop.HasValue || _pic.CanvasImage == null) return;
            string text = NativeOcr.ExtractText(_pic.CanvasImage, crop);
            _toast.Location = new Point(_pic.ClientSize.Width - _toast.Width - 16, _pic.ClientSize.Height - _toast.Height - 16);
            if (!text.StartsWith("(") && !text.StartsWith("OCR")) {
                if (_cfg != null && _cfg.CleanOcrSpaces) text = NativeOcr.CleanSpaces(text);
                Clipboard.SetText(text);
                _toast.ShowToast("文字を認識してクリップボードへコピーしました", text);
                _lblStatusMid.Text = "選択範囲の文字をコピーしました";
            } else _toast.ShowToast("文字が検出されませんでした", text);
        }

        private void OnPicPaint(object sender, PaintEventArgs e) {
            e.Graphics.Clear(Color.FromArgb(18, 22, 32)); if (_pic.CanvasImage != null) { e.Graphics.InterpolationMode = _zoomFactor > 1.5f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear; e.Graphics.DrawImage(_pic.CanvasImage, GetDisplayRect()); }
            if (_selRectCtrl.Width > 2 && _selRectCtrl.Height > 2) {
                Color baseCol = ThemePalette.GetBaseColor(_cfg.Theme), edgeCol = ThemePalette.GetEdgeColor(_cfg.Theme);
                using (var fill = new SolidBrush(Color.FromArgb(45, baseCol))) e.Graphics.FillRectangle(fill, _selRectCtrl);
                using (var pen = new Pen(edgeCol, 2f)) e.Graphics.DrawRectangle(pen, _selRectCtrl);
            }
        }

        private Rectangle? GetImageCropRect() {
            if (_pic.CanvasImage == null || _selRectCtrl.Width < 8 || _selRectCtrl.Height < 8) return null;
            var disp = GetDisplayRect(); float scale = disp.Width / _pic.CanvasImage.Width;
            var r = Rectangle.Intersect(new Rectangle(0, 0, _pic.CanvasImage.Width, _pic.CanvasImage.Height), new Rectangle((int)Math.Round((_selRectCtrl.X - disp.X) / scale), (int)Math.Round((_selRectCtrl.Y - disp.Y) / scale), (int)Math.Round(_selRectCtrl.Width / scale), (int)Math.Round(_selRectCtrl.Height / scale)));
            return (r.Width > 4 && r.Height > 4) ? (Rectangle?)r : null;
        }

        public void ForceFocusWindow() {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            IntPtr fg = Native.GetForegroundWindow(); uint fgThread = Native.GetWindowThreadProcessId(fg, IntPtr.Zero), curThread = Native.GetCurrentThreadId();
            if (fgThread != 0 && fgThread != curThread) { Native.AttachThreadInput(curThread, fgThread, true); Native.BringWindowToTop(Handle); Native.SetForegroundWindow(Handle); Native.AttachThreadInput(curThread, fgThread, false); }
            else { Native.BringWindowToTop(Handle); Native.SetForegroundWindow(Handle); }
            Activate(); ActiveControl = _pic; _pic.Focus();
        }

        protected override void WndProc(ref Message m) { if (m.Msg == 0x84) { base.WndProc(ref m); Point pt = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16)); int grip = 8; if (pt.X >= Width - grip && pt.Y >= Height - grip) m.Result = (IntPtr)17; else if (pt.X <= grip && pt.Y >= Height - grip) m.Result = (IntPtr)16; else if (pt.X >= Width - grip) m.Result = (IntPtr)11; else if (pt.X <= grip) m.Result = (IntPtr)10; else if (pt.Y >= Height - grip) m.Result = (IntPtr)15; return; } base.WndProc(ref m); }
        private Button MakeFlatBtn(string text, Color bg, int w) { var b = new Button { Text = text, Width = w, Dock = DockStyle.Right, TabStop = false, FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White, Font = new Font("Yu Gothic UI", 8.5f, FontStyle.Bold), Margin = new Padding(4, 0, 0, 0) }; b.FlatAppearance.BorderSize = 0; return b; }
        private void JumpApp(int dir) { if (_frames.Count == 0) return; int idx = _filmstrip.CurrentIndex; string curTitle = _frames[idx].WindowTitle; for (int i = idx + dir; i >= 0 && i < _frames.Count; i += dir) if (_frames[i].WindowTitle != curTitle) { _filmstrip.SetIdx(i, true); return; } _filmstrip.SetIdx(dir < 0 ? 0 : _frames.Count - 1, true); }
        private void ShowFrame(int idx) { if (idx < 0 || idx >= _frames.Count) return; _selRectCtrl = Rectangle.Empty; var f = _frames[idx]; var diff = DateTime.Now - f.Timestamp; string ago = diff.TotalSeconds < 60 ? string.Format("{0:F0}秒前", diff.TotalSeconds) : string.Format("{0:F1}分前", diff.TotalMinutes); _lblStatusLeft.Text = string.Format("経過: {0} ({1:HH:mm:ss})", ago, f.Timestamp); _lblStatusMid.Text = f.WindowTitle; UpdateZoomLabel(); using (var ms = new MemoryStream(f.JpegBytes)) { var old = _pic.CanvasImage; _pic.CanvasImage = Image.FromStream(ms); if (old != null) old.Dispose(); } _pic.Invalidate(); }
        private void OnCopyClick(object sender, EventArgs e) { ActiveControl = _pic; if (_pic.CanvasImage == null) return; var crop = GetImageCropRect(); if (crop.HasValue) { using (var sub = new Bitmap(crop.Value.Width, crop.Value.Height)) using (var g = Graphics.FromImage(sub)) { g.DrawImage(_pic.CanvasImage, new Rectangle(0, 0, sub.Width, sub.Height), crop.Value, GraphicsUnit.Pixel); Clipboard.SetImage(sub); } _lblStatusMid.Text = "選択範囲の画像をコピーしました"; } else { Clipboard.SetImage(_pic.CanvasImage); _lblStatusMid.Text = "画像をクリップボードへコピーしました"; } }
        private void OnSaveClick(object sender, EventArgs e) {
            ActiveControl = _pic;
            if (_pic.CanvasImage == null) return;
            using (var sfd = new SaveFileDialog()) {
                sfd.Title = "名前を付けて保存";
                sfd.Filter = "PNG 画像 (*.png)|*.png|JPEG 画像 (*.jpg)|*.jpg";
                sfd.DefaultExt = "png";
                sfd.AddExtension = true;
                sfd.AutoUpgradeEnabled = true;
                sfd.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                sfd.FileName = "Chrono_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                if (sfd.ShowDialog(this) == DialogResult.OK) {
                    var fmt = sfd.FilterIndex == 2 ? ImageFormat.Jpeg : ImageFormat.Png;
                    var crop = GetImageCropRect();
                    if (crop.HasValue) {
                        using (var sub = new Bitmap(crop.Value.Width, crop.Value.Height))
                        using (var g = Graphics.FromImage(sub)) {
                            g.DrawImage(_pic.CanvasImage, new Rectangle(0, 0, sub.Width, sub.Height), crop.Value, GraphicsUnit.Pixel);
                            sub.Save(sfd.FileName, fmt);
                        }
                        _lblStatusMid.Text = "選択範囲を保存しました: " + Path.GetFileName(sfd.FileName);
                    } else {
                        _pic.CanvasImage.Save(sfd.FileName, fmt);
                        _lblStatusMid.Text = "保存完了: " + Path.GetFileName(sfd.FileName);
                    }
                }
            }
            ActiveControl = _pic; _pic.Focus();
        }
        protected override void Dispose(bool disposing) { if (disposing && _pic.CanvasImage != null) { _pic.CanvasImage.Dispose(); _pic.CanvasImage = null; } base.Dispose(disposing); }
    }
    class HotkeySink : NativeWindow, IDisposable {
        public event Action HotkeyPressed;
        public HotkeySink() { CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x0312 && m.WParam.ToInt32() == 9001 && HotkeyPressed != null) HotkeyPressed(); base.WndProc(ref m); }
        public void Dispose() { Native.UnregisterHotKey(Handle, 9001); DestroyHandle(); }
    }

    class TrayAppContext : ApplicationContext {
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly Timer _timer;
        private readonly AppConfig _cfg = new AppConfig();
        private readonly ScreenHistoryBuffer _buffer = new ScreenHistoryBuffer();
        private readonly HotkeySink _hkSink = new HotkeySink();
        private readonly Font _menuFont = new Font("Yu Gothic UI", 9.5f);
        private readonly Font _menuBoldFont = new Font("Yu Gothic UI", 9.5f, FontStyle.Bold);
        private readonly string _cfgPath;
        private Icon _currentIcon;
        private bool _lastIconActive = true, _recording = true, _isSessionLocked = false;
        private ThemeAccent _lastIconTheme = ThemeAccent.Cyan;
        private string _lastPauseReason = "";
        private long _tickCount = 0;
        private ToolStripMenuItem _miStatus, _miStats;
        private HistoryViewerForm _viewer = null;

        public TrayAppContext() {
            _cfgPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ChronoScreen.cfg");
            _cfg.Load(_cfgPath);
            _lastIconActive = true; _lastIconTheme = _cfg.Theme;
            _currentIcon = IconFactory.CreateChronoIcon(true, _cfg.Theme);

            _menu = new ContextMenuStrip { ShowImageMargin = true, Font = _menuFont };
            ApplyMenuTheme();
            BuildMenu();

            _tray = new NotifyIcon { Icon = _currentIcon, ContextMenuStrip = _menu, Visible = true, Text = "ChronoScreen [監視中] - 左クリックでON/OFF" };
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleRecording(); };
            _tray.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) OpenHistoryViewer(); };

            if (_cfg.EnableHotkey) {
                Native.RegisterHotKey(_hkSink.Handle, 9001, 0x0002 | 0x0001, (uint)Keys.Z);
                _hkSink.HotkeyPressed += OpenHistoryViewer;
            }

            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            _timer = new Timer { Interval = _cfg.CaptureIntervalMs };
            _timer.Tick += OnTick;
            _timer.Start();
            TrimMemory();
        }
        private void ApplyMenuTheme() {
            _menu.Renderer = new AdaptiveMenuRenderer(ThemePalette.IsSystemLightTheme(), ThemePalette.GetBaseColor(_cfg.Theme));
        }

        private void UpdateTrayIcon() {
            if (_recording == _lastIconActive && _cfg.Theme == _lastIconTheme) return;
            _lastIconActive = _recording; _lastIconTheme = _cfg.Theme;
            var next = IconFactory.CreateChronoIcon(_recording, _cfg.Theme);
            var old = _currentIcon;
            _currentIcon = next;
            _tray.Icon = _currentIcon;
            if (old != null) old.Dispose();
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e) {
            if (e.Reason == SessionSwitchReason.SessionLock) { _isSessionLocked = true; _buffer.AddSystemEvent("PCロック開始 (記録自動一時停止)"); }
            else if (e.Reason == SessionSwitchReason.SessionUnlock) { _isSessionLocked = false; _buffer.AddSystemEvent("PCロック解除・ログイン復帰"); CheckRecentCrashEvents(); }
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) {
            if (e.Category == UserPreferenceCategory.General) ApplyMenuTheme();
        }

        private void BuildMenu() {
            _miStatus = new ToolStripMenuItem("● バックグラウンド監視: 有効 (ON)") { Font = _menuBoldFont };
            _miStatus.Click += (s, e) => ToggleRecording();
            _menu.Items.Add(_miStatus);

            _miStats = new ToolStripMenuItem("保持フレーム: 0枚 (0.0 MB)") { Enabled = false };
            _menu.Items.Add(_miStats);
            _menu.Items.Add(new ToolStripSeparator());

            _menu.Items.Add("履歴アーカイブを開く (Ctrl+Alt+Z)", null, (s, e) => OpenHistoryViewer());
            _menu.Items.Add("現在の画面を即時記録", null, (s, e) => { _buffer.CaptureIfChanged(_cfg, true); UpdateStats(); });
            _menu.Items.Add(new ToolStripSeparator());

            var mInt = new ToolStripMenuItem("記録間隔プリセット");
            mInt.DropDownItems.Add("高精細トレース (0.8秒間隔)", null, (s, e) => SetInterval(800));
            mInt.DropDownItems.Add("標準バランス (1.5秒間隔)", null, (s, e) => SetInterval(1500));
            mInt.DropDownItems.Add("省メモリ長時間 (3.0秒間隔)", null, (s, e) => SetInterval(3000));
            _menu.Items.Add(mInt);

            var mOpt = new ToolStripMenuItem("動作・省電力オプション");
            mOpt.DropDownItems.AddRange(new ToolStripItem[] {
                MakeToggleOpt("アクティブモニターに自動追従 (マルチモニター)", _cfg.FollowActiveMonitor, v => _cfg.FollowActiveMonitor = v),
                MakeToggleOpt("フルスクリーン時は記録一時停止", _cfg.PauseOnFullscreen, v => _cfg.PauseOnFullscreen = v),
                MakeToggleOpt("離席中(30秒無操作)は記録一時停止", _cfg.PauseOnIdleSec > 0, v => _cfg.PauseOnIdleSec = v ? 30 : 0),
                MakeToggleOpt("文字認識コピー時に不自然な半角空白を自動除去", _cfg.CleanOcrSpaces, v => _cfg.CleanOcrSpaces = v)
            });
            _menu.Items.Add(mOpt);
            var mTheme = new ToolStripMenuItem("アクセントカラー");
            mTheme.DropDownItems.AddRange(new ToolStripItem[] {
                MakeThemeOpt("シアン (Cyan)", ThemeAccent.Cyan),
                MakeThemeOpt("アンバー (Amber)", ThemeAccent.Amber),
                MakeThemeOpt("エメラルド (Emerald)", ThemeAccent.Emerald),
                MakeThemeOpt("ローズ (Rose)", ThemeAccent.Rose)
            });
            mTheme.DropDownOpening += (s, e) => { foreach (ToolStripMenuItem item in mTheme.DropDownItems) item.Checked = ((ThemeAccent)item.Tag == _cfg.Theme); };
            _menu.Items.Add(mTheme);

            var miStartup = new ToolStripMenuItem("Windows起動時に自動起動 (スタートアップ)") { Checked = IsStartupEnabled() };
            miStartup.Click += (s, e) => { SetStartupEnabled(!miStartup.Checked); miStartup.Checked = IsStartupEnabled(); };
            _menu.Items.Add(miStartup);
            _menu.Items.Add("メモリ上の履歴をすべて消去", null, (s, e) => { _buffer.Clear(); UpdateStats(); TrimMemory(); });
            _menu.Items.Add("設定ファイル (.cfg) を開く", null, (s, e) => Process.Start("notepad.exe", _cfgPath));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("終了", null, (s, e) => ExitApp());
            _menu.Opening += (s, e) => UpdateStats();
        }

        private ToolStripMenuItem MakeThemeOpt(string label, ThemeAccent accent) {
            var item = new ToolStripMenuItem(label) { Tag = accent, Checked = (_cfg.Theme == accent) };
            item.Click += (s, e) => { _cfg.Theme = accent; _cfg.Save(_cfgPath); ApplyMenuTheme(); UpdateTrayIcon(); };
            return item;
        }

        private ToolStripMenuItem MakeToggleOpt(string text, bool init, Action<bool> setter) { var i = new ToolStripMenuItem(text) { Checked = init }; i.Click += (s, e) => { i.Checked = !i.Checked; setter(i.Checked); _cfg.Save(_cfgPath); }; return i; }
        private void SetInterval(int ms) { _cfg.CaptureIntervalMs = ms; _timer.Interval = ms; _cfg.Save(_cfgPath); }
        private void UpdateStats() { double mb = _buffer.TotalBytes / (1024.0 * 1024.0); _miStats.Text = string.Format("保持: {0}/{1}枚 ({2:F1}MB) | 学習除外: {3}ブロック / {4}回スキップ", _buffer.Count, _cfg.MaxFrames, mb, _buffer.LearnedNoiseBlocks, _buffer.SkippedByLearning); }

        private void ToggleRecording() {
            _recording = !_recording;
            UpdateTrayIcon();
            _tray.Text = _recording ? "ChronoScreen [監視中] - 左クリックで停止" : "ChronoScreen [停止中] - 左クリックで再開";
            _miStatus.Text = _recording ? "● バックグラウンド監視: 有効 (ON)" : "● バックグラウンド監視: 停止中 (OFF)";
            if (_recording) _timer.Start(); else _timer.Stop();
            TrimMemory();
        }

        private void OpenHistoryViewer() {
            if (_viewer != null && !_viewer.IsDisposed) { _viewer.Close(); return; }
            var list = _buffer.GetSnapshotList();
            if (list.Count == 0) { _buffer.CaptureIfChanged(_cfg, false); list = _buffer.GetSnapshotList(); }
            _viewer = new HistoryViewerForm(list, _cfg);
            _viewer.FormClosed += (s, e) => { _viewer.Dispose(); _viewer = null; TrimMemory(); };
            _viewer.Show(); _viewer.ForceFocusWindow();
        }

        private void CheckRecentCrashEvents() {
            try {
                using (var log = new EventLog("Application")) {
                    var cutoff = DateTime.Now.AddMinutes(-15);
                    for (int i = log.Entries.Count - 1; i >= 0 && log.Entries[i].TimeGenerated > cutoff; i--) {
                        var ent = log.Entries[i];
                        if (ent.EntryType == EventLogEntryType.Error && (((ent.InstanceId & 0xFFFF) == 1000 || (ent.InstanceId & 0xFFFF) == 1002))) {
                            _buffer.AddSystemEvent("ロック中のアプリ異常終了検知: " + ent.Message.Split('\n')[0].Trim());
                            break;
                        }
                    }
                }
            } catch { }
        }

        private void SetPauseReason(string reason) {
            if (_lastPauseReason == reason) return;
            _lastPauseReason = reason;
            if (!_recording) return;
            _tray.Text = string.IsNullOrEmpty(reason) ? "ChronoScreen [監視中] - 左クリックで停止" : "ChronoScreen [一時停止: " + reason + "]";
        }

        private void OnTick(object sender, EventArgs e) {
            if (!_recording || (_viewer != null && !_viewer.IsDisposed)) return;
            if (_isSessionLocked) { SetPauseReason("PCロック中"); return; }
            if (++_tickCount % 20 == 0) TrimMemory();
            if (_cfg.PauseOnFullscreen && _buffer.IsFullscreenAppActive()) { SetPauseReason("フルスクリーン検知"); return; }
            if (_cfg.PauseOnIdleSec > 0 && _buffer.IsUserIdle(_cfg.PauseOnIdleSec)) { SetPauseReason("離席中(無操作)"); return; }
            SetPauseReason("");
            _buffer.CaptureIfChanged(_cfg, false);
        }

        private bool IsStartupEnabled() { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false)) return key != null && key.GetValue("ChronoScreen") != null; }
        private void SetStartupEnabled(bool enable) { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) { if (key == null) return; if (enable) key.SetValue("ChronoScreen", "\"" + Application.ExecutablePath + "\""); else key.DeleteValue("ChronoScreen", false); } }
        private void TrimMemory() { GC.Collect(); Native.EmptyWorkingSet(Process.GetCurrentProcess().Handle); }

        private void ExitApp() {
            _timer.Stop(); _timer.Dispose();
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _hkSink.Dispose(); _buffer.Clear();
            _tray.Visible = false; _tray.Dispose();
            if (_currentIcon != null) _currentIcon.Dispose();
            _menu.Dispose(); _menuFont.Dispose(); _menuBoldFont.Dispose();
            Application.Exit();
        }
    }
}
