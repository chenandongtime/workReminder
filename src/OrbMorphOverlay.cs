using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>
    /// GPU-composited morph layer. Unlike a normal WinForms window whose Region/Opacity are mutated
    /// every tick (which can produce partial repaints and visible micro-flicker), this is a true
    /// per-pixel-alpha layered window. Every frame is rendered off-screen into a fresh 32-bpp
    /// premultiplied bitmap and handed to UpdateLayeredWindow in one atomic present. The compositor
    /// never sees an intermediate window shape, resize, clear or repaint.
    /// </summary>
    public class OrbMorphOverlay : Form
    {
        private readonly Bitmap _snapshot;
        private readonly Rectangle _windowRect;
        private readonly Point _orbCenter;
        private readonly float _orbDiameter;
        private readonly bool _expanding;
        private readonly Action _completed;
        private readonly Timer _timer;
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly Stopwatch _fadeClock = new Stopwatch();
        private readonly int _duration;
        private bool _signaled;
        private bool _started;
        private bool _coveredSignaled;
        private bool _fadeOutPhase;
        private Bitmap _fullFrame;
        private FrameGeometry _fullFrameGeo;
        private static int _diagnosticsWritten;
        private static readonly bool TraceEnabled = Environment.GetEnvironmentVariable("WORKREMINDER_ANIM_TRACE") == "1";
        private static readonly Stopwatch TraceWatch = Stopwatch.StartNew();

        /// <summary>Raised once the fading snapshot has become fully opaque and fully covers the orb.</summary>
        public event Action Covered;
        /// <summary>Raised when the snapshot has reached full-window bounds and the live window should be painted underneath for the final cross-fade.</summary>
        public event Action LiveWindowRequested;

        // Restore: the snapshot stays concentric with the real orb while it fades in and grows.
        private const float ExpandFadeFraction = 0.28f;
        // By 86% of the restore growth timeline the snapshot has reached the exact full-window
        // bounds. A separate clock then drives a guaranteed cross-fade to the live window, even
        // if preparing the real window underneath took a few milliseconds.
        private const float ExpandGeometryEnd = 0.86f;
        private const float OrbAnchorMorph = 0.80f;
        private const float FadeOutDurationMs = 110f;

        private struct FrameGeometry
        {
            public int X, Y, W, H;
            public float Radius;
        }

        public OrbMorphOverlay(Bitmap snapshot, Rectangle windowRect, Point orbCenter, float orbDiameter, bool expanding, Action completed)
        {
            _snapshot = snapshot;
            _windowRect = windowRect;
            _orbCenter = orbCenter;
            _orbDiameter = orbDiameter;
            _expanding = expanding;
            _completed = completed;
            _duration = expanding ? 500 : 340;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.Black;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _timer = new Timer();
            _timer.Interval = 15;
            _timer.Tick += OnTick;
            FrameGeometry initial = Geometry(_expanding ? 1f : 0f);
            Bounds = new Rectangle(initial.X, initial.Y, initial.W, initial.H);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED (per-pixel alpha, compositor-managed)
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // All pixels are presented through UpdateLayeredWindow.
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_started) return;
            _started = true;
            _clock.Restart();
            try { PresentGrowth(0f); }
            catch (Exception ex) { LogIssue("initial frame " + ex); }
            Trace("first-frame presented");
            _timer.Start();
        }

        private static float Smooth(float t)
        {
            if (t < 0f) return 0f;
            if (t > 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        private void OnTick(object sender, EventArgs e)
        {
            try
            {
                if (_expanding)
                {
                    if (_fadeOutPhase)
                    {
                        float fade = (float)Math.Min(1.0, _fadeClock.Elapsed.TotalMilliseconds / FadeOutDurationMs);
                        int alpha = PresentFadeOut(fade);
                        Trace("fade-out fade=" + fade.ToString("0.000") + " intensity=" + alpha);
                        if (fade >= 1f) SignalCompleted();
                        return;
                    }
                    float raw = (float)Math.Min(1.0, _clock.Elapsed.TotalMilliseconds / _duration);
                    if (!_coveredSignaled && raw >= ExpandFadeFraction)
                    {
                        _coveredSignaled = true;
                        Action h = Covered;
                        if (h != null) h();
                    }
                    if (raw >= ExpandGeometryEnd)
                    {
                        // First frame at exact full-window bounds: the snapshot is still fully
                        // opaque. Ask the host to paint the live window beneath it now.
                        Action live = LiveWindowRequested;
                        if (live != null) live();
                        PresentGrowth(raw);
                        Trace("live window prepared; opaque full-window frame presented");
                        // Start a fresh fade clock only after the host has finished preparing and
                        // activating the real window, so the dissolve always gets its full frames.
                        _fadeOutPhase = true;
                        _fadeClock.Restart();
                        return;
                    }
                    PresentGrowth(raw);
                    return;
                }
                float collapseRaw = (float)Math.Min(1.0, _clock.Elapsed.TotalMilliseconds / _duration);
                PresentGrowth(collapseRaw);
                if (collapseRaw >= 1f) SignalCompleted();
            }
            catch (Exception ex)
            {
                LogIssue("frame at " + _clock.ElapsedMilliseconds + "ms " + ex);
            }
        }

        private void SignalCompleted()
        {
            if (_signaled) return;
            _signaled = true;
            _timer.Stop();
            Trace("completed");
            Action cb = _completed;
            if (cb != null && IsHandleCreated && !IsDisposed)
            {
                try { BeginInvoke(cb); } catch { }
            }
        }

        private static void LogIssue(string text)
        {
            if (_diagnosticsWritten >= 3) return;
            _diagnosticsWritten++;
            try
            {
                Directory.CreateDirectory(DataStore.DataDirectory);
                File.AppendAllText(Path.Combine(DataStore.DataDirectory, "orb-overlay-diagnostics.log"), DateTime.Now.ToString("s") + " " + text + Environment.NewLine);
            }
            catch { }
        }

        private static void Trace(string text)
        {
            if (!TraceEnabled) return;
            try
            {
                Directory.CreateDirectory(DataStore.DataDirectory);
                File.AppendAllText(Path.Combine(DataStore.DataDirectory, "orb-animation-trace.log"), TraceWatch.ElapsedMilliseconds + "ms " + text + Environment.NewLine);
            }
            catch { }
        }

        private void PresentGrowth(float raw)
        {
            float geometryRaw = _expanding ? Math.Min(1f, raw / ExpandGeometryEnd) : raw;
            float eased = Smooth(geometryRaw);
            // Collapse: full window (morph 0) -> orb-sized circle (morph 1).
            // Restore: circle (morph 1) -> full window (morph 0).
            float morph = _expanding ? 1f - eased : eased;
            int intensity = 255;
            if (_expanding)
            {
                float fade = Smooth(Math.Min(1f, raw / ExpandFadeFraction));
                // Fade the snapshot IN over the real orb during the first part of the bloom.
                intensity = Math.Max(1, (int)Math.Round(255f * fade));
            }
            RenderFrame(morph, intensity);
        }

        /// <summary>Final phase: the live window is painted underneath; dissolve the screenshot over it.</summary>
        private int PresentFadeOut(float fade)
        {
            float visibility = Smooth(fade);
            int intensity = (int)Math.Round(255f * (1f - visibility));
            if (fade >= 1f) intensity = 0;
            RenderFrame(0f, intensity);
            return intensity;
        }

        private void RenderFrame(float morph, int intensity)
        {
            FrameGeometry geo = Geometry(morph);
            // The final dissolve only changes global opacity of the exact full-window frame.
            // Render that frame once and reuse its pixels, so every remaining fade tick is just
            // one cheap atomic UpdateLayeredWindow present at the full timer cadence.
            if (_expanding && morph <= 0f)
            {
                if (_fullFrame == null)
                {
                    Bitmap cached = new Bitmap(geo.W, geo.H, PixelFormat.Format32bppPArgb);
                    using (Graphics cg = Graphics.FromImage(cached)) PaintSnapshot(cg, geo);
                    _fullFrame = cached;
                    _fullFrameGeo = geo;
                }
                PresentLayered(_fullFrame, _fullFrameGeo.X, _fullFrameGeo.Y, _fullFrameGeo.W, _fullFrameGeo.H, intensity);
                return;
            }
            using (Bitmap frame = new Bitmap(geo.W, geo.H, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(frame))
                {
                    PaintSnapshot(g, geo);
                }
                PresentLayered(frame, geo.X, geo.Y, geo.W, geo.H, intensity);
            }
        }

        private void PaintSnapshot(Graphics g, FrameGeometry geo)
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.CompositingMode = CompositingMode.SourceOver;
            using (GraphicsPath clip = Ui.Rounded(new RectangleF(0, 0, geo.W, geo.H), geo.Radius))
            {
                g.SetClip(clip, CombineMode.Replace);
                g.DrawImage(_snapshot, new Rectangle(0, 0, geo.W, geo.H), 0, 0, _snapshot.Width, _snapshot.Height, GraphicsUnit.Pixel);
            }
        }

        private FrameGeometry Geometry(float morph)
        {
            float m = Math.Max(0f, Math.Min(1f, morph));
            float w = _windowRect.Width + (_orbDiameter - _windowRect.Width) * m;
            float h = _windowRect.Height + (_orbDiameter - _windowRect.Height) * m;
            float mainCx = _windowRect.Left + _windowRect.Width / 2f;
            float mainCy = _windowRect.Top + _windowRect.Height / 2f;
            // While the bubble is small it is pinned concentrically to the orb. Only after it has
            // grown enough to fully cover the ball does it glide toward the main window's centre.
            float travel = 0f;
            if (m < OrbAnchorMorph)
            {
                travel = Smooth((OrbAnchorMorph - m) / OrbAnchorMorph);
            }
            float tx = _orbCenter.X + (mainCx - _orbCenter.X) * travel;
            float ty = _orbCenter.Y + (mainCy - _orbCenter.Y) * travel;
            int iw = Math.Max(12, (int)Math.Round(w));
            int ih = Math.Max(12, (int)Math.Round(h));
            float corner = Math.Min(iw, ih) / 2f;
            float radius = m < 0.55f ? 16f + (corner - 16f) * (m / 0.55f) : corner;
            radius = Math.Max(4f, Math.Min(corner, radius));
            FrameGeometry geo = new FrameGeometry();
            geo.X = (int)Math.Round(tx - w / 2f);
            geo.Y = (int)Math.Round(ty - h / 2f);
            geo.W = iw;
            geo.H = ih;
            geo.Radius = radius;
            return geo;
        }

        private void PresentLayered(Bitmap frame, int x, int y, int w, int h, int intensity)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                hBitmap = frame.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBitmap);
                UL_POINT dst = new UL_POINT();
                dst.X = x;
                dst.Y = y;
                UL_SIZE size = new UL_SIZE();
                size.CX = w;
                size.CY = h;
                UL_POINT src = new UL_POINT();
                UL_BLEND blend = new UL_BLEND();
                blend.BlendOp = 0; // AC_SRC_OVER
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = (byte)Math.Max(0, Math.Min(255, intensity));
                blend.AlphaFormat = 1; // AC_SRC_ALPHA
                bool ok = UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2); // ULW_ALPHA
                if (!ok) LogIssue("UpdateLayeredWindow failed: " + Marshal.GetLastWin32Error());
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void StopForShutdown()
        {
            _signaled = true;
            try { _timer.Stop(); } catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            if (_fullFrame != null) { try { _fullFrame.Dispose(); } catch { } _fullFrame = null; }
            base.OnFormClosed(e);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct UL_POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct UL_SIZE { public int CX; public int CY; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct UL_BLEND { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref UL_POINT pptDst, ref UL_SIZE psize, IntPtr hdcSrc, ref UL_POINT pptSrc, uint crKey, ref UL_BLEND pblend, uint dwFlags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    }
}
