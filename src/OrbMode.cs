using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WorkReminder
{
    /// <summary>
    /// The always-on-top floating ball. It is a per-pixel-alpha layered window painted every frame:
    /// glossy coral sphere, breathing glow, expanding pulse rings, hover/press feedback, drag support
    /// and a live pending-count badge. It never steals keyboard focus from the user's current app.
    /// </summary>
    public class FloatingOrbForm : Form
    {
        public const int CanvasSize = 128;
        public const float CenterPoint = 64f;
        public const float RestRadius = 29.5f;
        public const float RestDiameter = 59f;
        private const int Supersample = 2;

        private readonly MainForm _host;
        private readonly Timer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Bitmap _canvas;
        private readonly Graphics _graphics;
        private readonly Bitmap _renderCanvas;
        private readonly Graphics _renderGraphics;
        private long _entranceStartMs;
        private long _exitStartMs = -1;
        private long _lastFrameMs;
        private Action _exitCallback;
        private bool _exitSignaled;
        private float _scale = 1f;
        private float _targetScale = 1f;
        private float _hoverMix;
        private float _badgeEnergy;
        private float _visualRadius = RestRadius;
        private int _pending;
        private bool _hover;
        private bool _pressed;
        private bool _dragging;
        private Point _dragStartCursor;
        private Point _dragStartLocation;
        private static int _diagnosticsWritten;
        private bool _debugFrameSaved;

        public FloatingOrbForm(MainForm host)
        {
            _host = host;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.FromArgb(24, 44, 39);
            ClientSize = new Size(CanvasSize, CanvasSize);
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _canvas = new Bitmap(CanvasSize, CanvasSize, PixelFormat.Format32bppPArgb);
            _graphics = Graphics.FromImage(_canvas);
            // Draw at 2x and downsample for silky anti-aliased edges on the small sphere and badge.
            _renderCanvas = new Bitmap(CanvasSize * Supersample, CanvasSize * Supersample, PixelFormat.Format32bppPArgb);
            _renderGraphics = Graphics.FromImage(_renderCanvas);
            _timer = new Timer();
            _timer.Interval = 20; // 50 fps: silky motion while staying light on battery
            _timer.Tick += OnFrame;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW (no taskbar / Alt+Tab entry)
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
                return cp;
            }
        }

        public Point CenterScreen
        {
            get { return new Point(Left + CanvasSize / 2, Top + CanvasSize / 2); }
        }

        public void SetPendingCount(int count)
        {
            if (count < 0) count = 0;
            if (count == _pending) return;
            _pending = count;
            _badgeEnergy = 1f;
            if (Visible && IsHandleCreated) RenderFrame();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _entranceStartMs = _clock.ElapsedMilliseconds;
            _lastFrameMs = _entranceStartMs;
            _scale = 1f;
            _targetScale = 1f;
            try { RenderFrame(); }
            catch (Exception ex) { LogOrbIssue("OnShown " + ex); }
            _timer.Start();
        }

        private static void LogOrbIssue(string message)
        {
            if (_diagnosticsWritten >= 4) return;
            _diagnosticsWritten++;
            try
            {
                Directory.CreateDirectory(DataStore.DataDirectory);
                File.AppendAllText(Path.Combine(DataStore.DataDirectory, "orb-diagnostics.log"), DateTime.Now.ToString("s") + " " + message + Environment.NewLine);
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // The visible surface is composed by UpdateLayeredWindow, not by WM_PAINT.
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging && _pressed)
            {
                Point now = Control.MousePosition;
                Point desired = new Point(_dragStartLocation.X + now.X - _dragStartCursor.X, _dragStartLocation.Y + now.Y - _dragStartCursor.Y);
                Rectangle wa = Screen.FromPoint(now).WorkingArea;
                int minX = wa.Left + 38 - (CanvasSize / 2);
                int maxX = wa.Right - 38 - (CanvasSize / 2);
                int minY = wa.Top + 38 - (CanvasSize / 2);
                int maxY = wa.Bottom - 38 - (CanvasSize / 2);
                desired.X = Math.Max(minX, Math.Min(maxX, desired.X));
                desired.Y = Math.Max(minY, Math.Min(maxY, desired.Y));
                if (desired != Location) Location = desired;
                return;
            }
            if (_pressed)
            {
                Point now = Control.MousePosition;
                if (Math.Abs(now.X - _dragStartCursor.X) > SystemInformation.DragSize.Width / 2 + 1 ||
                    Math.Abs(now.Y - _dragStartCursor.Y) > SystemInformation.DragSize.Height / 2 + 1)
                {
                    _dragging = true;
                    _hover = true;
                    _targetScale = 1.035f;
                    Cursor = Cursors.SizeAll;
                }
                return;
            }
            bool inside = InsideOrb(e.Location, 5f);
            if (inside != _hover)
            {
                _hover = inside;
                Cursor = inside ? Cursors.Hand : Cursors.Default;
            }
            UpdateTargetScale();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_pressed && _hover)
            {
                _hover = false;
                Cursor = Cursors.Default;
                UpdateTargetScale();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _exitStartMs >= 0) return;
            if (!InsideOrb(e.Location, 7f)) return;
            _pressed = true;
            _dragging = false;
            _badgeEnergy = Math.Max(_badgeEnergy, 0.55f);
            _dragStartCursor = Control.MousePosition;
            _dragStartLocation = Location;
            try { Capture = true; } catch { }
            UpdateTargetScale();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !_pressed) return;
            bool wasDragging = _dragging;
            _pressed = false;
            _dragging = false;
            try { Capture = false; } catch { }
            if (wasDragging)
            {
                Cursor = InsideOrb(e.Location, 8f) ? Cursors.Hand : Cursors.Default;
                UpdateTargetScale();
                _host.OnOrbMovedByUser(Location);
                return;
            }
            if (InsideOrb(e.Location, 9f))
            {
                _host.RestoreFromOrb(null);
            }
            else
            {
                UpdateTargetScale();
            }
        }

        private void UpdateTargetScale()
        {
            _targetScale = _pressed ? (_dragging ? 1.035f : 0.925f) : (_hover ? 1.075f : 1f);
        }

        private bool InsideOrb(Point p, float tolerance)
        {
            float dx = p.X - CenterPoint;
            float dy = p.Y - CenterPoint;
            float r = _visualRadius + tolerance;
            return dx * dx + dy * dy <= r * r;
        }

        /// <summary>Play a quick squeeze-and-vanish exit, then notify the host to expand the main window.</summary>
        public void PlayExit(Action completed)
        {
            if (_exitStartMs >= 0) return;
            _exitStartMs = _clock.ElapsedMilliseconds;
            _exitCallback = completed;
            _hover = false;
            _pressed = false;
            _dragging = false;
            Cursor = Cursors.Default;
        }

        /// <summary>Called by the host before hiding the orb without the exit flourish (app shutdown).</summary>
        public void StopAnimation()
        {
            _timer.Stop();
        }

        private void OnFrame(object sender, EventArgs e)
        {
            try
            {
                RenderFrame();
            }
            catch (Exception ex)
            {
                // Never let a transient painting/GDI issue crash the reminder process.
                LogOrbIssue("OnFrame " + ex);
            }
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float x = t - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        private float ComputeEntrance(long now)
        {
            if (_entranceStartMs <= 0) return 1f;
            float age = now - _entranceStartMs;
            const float delay = 70f;
            const float duration = 640f;
            if (age <= delay) return 0f;
            float p = Clamp01((age - delay) / duration);
            return EaseOutBack(p);
        }

        private void RenderFrame()
        {
            if (!IsHandleCreated || _canvas == null) return;
            long now = _clock.ElapsedMilliseconds;
            float dt = _lastFrameMs > 0 ? Math.Max(0f, Math.Min(50f, now - _lastFrameMs)) : 16f;
            _lastFrameMs = now;
            float smooth = 1f - (float)Math.Exp(-dt * 0.016f);
            UpdateTargetScale();
            _scale += (_targetScale - _scale) * smooth;
            _hoverMix += ((_hover || _dragging ? 1f : 0f) - _hoverMix) * smooth;
            _badgeEnergy *= (float)Math.Exp(-dt * 0.0048f);
            if (_badgeEnergy < 0.005f) _badgeEnergy = 0f;

            float time = now / 1000f;
            float intro = ComputeEntrance(now);
            float exitFactor = 1f;
            bool exitFinished = false;
            if (_exitStartMs >= 0)
            {
                float ep = Clamp01((now - _exitStartMs) / 145f);
                // tiny anticipation swell, then pull inward and vanish
                if (ep < 0.28f) exitFactor = 1f + (float)Math.Sin(ep / 0.28f * Math.PI) * 0.085f;
                else
                {
                    float q = (ep - 0.28f) / 0.72f;
                    exitFactor = 1f - q * q * (3f - 2f * q);
                }
                if (ep >= 1f) { exitFactor = 0f; exitFinished = true; }
            }
            float breathing = 1f + 0.018f * (float)Math.Sin(time * 2.55f);
            float r = RestRadius * _scale * intro * exitFactor * breathing * (1f + 0.025f * _hoverMix);
            if (r > 46f) r = 46f;
            if (intro <= 0f || exitFactor <= 0f || r < 1.5f)
            {
                DrawEmpty();
                UpdateLayered();
                if (exitFinished && !_exitSignaled) SignalExitFinished();
                return;
            }
            _visualRadius = r;
            float bob = _dragging ? 0f : 1.15f * (float)Math.Sin(time * 1.85f);
            float cy = CenterPoint + bob + (_pressed ? 0.8f : 0f);
            float cx = CenterPoint;
            float presence = Clamp01((now - _entranceStartMs - 90f) / 380f) * (1f - Clamp01((_exitStartMs >= 0 ? (now - _exitStartMs) / 120f : 0f)));
            _renderGraphics.ResetTransform();
            _renderGraphics.Clear(Color.Transparent);
            DrawOrb(_renderGraphics, time, cx, cy, r, presence, intro, exitFactor);
            _graphics.ResetTransform();
            _graphics.CompositingMode = CompositingMode.SourceCopy;
            _graphics.CompositingQuality = CompositingQuality.HighQuality;
            _graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            _graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _graphics.Clear(Color.Transparent);
            _graphics.DrawImage(_renderCanvas, new Rectangle(0, 0, CanvasSize, CanvasSize), 0, 0, CanvasSize * Supersample, CanvasSize * Supersample, GraphicsUnit.Pixel);
            UpdateLayered();
            if (!_debugFrameSaved && now - _entranceStartMs > 1250 && Environment.GetEnvironmentVariable("WORKREMINDER_ORB_DEBUG") == "1")
            {
                _debugFrameSaved = true;
                try { _canvas.Save(Path.Combine(DataStore.DataDirectory, "orb-frame.png"), ImageFormat.Png); } catch { }
                try { _renderCanvas.Save(Path.Combine(DataStore.DataDirectory, "orb-frame-hi.png"), ImageFormat.Png); } catch { }
            }
            if (exitFinished && !_exitSignaled) SignalExitFinished();
        }

        private void SignalExitFinished()
        {
            _exitSignaled = true;
            _timer.Stop();
            Action cb = _exitCallback;
            if (cb != null && IsHandleCreated && !IsDisposed)
            {
                try { BeginInvoke(cb); } catch { }
            }
        }

        private void DrawEmpty()
        {
            _renderGraphics.ResetTransform();
            _renderGraphics.Clear(Color.Transparent);
            _graphics.Clear(Color.Transparent);
        }

        private void UpdateLayered()
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                hBitmap = _canvas.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBitmap);
                POINT dst = new POINT();
                dst.X = Left;
                dst.Y = Top;
                SIZE size = new SIZE();
                size.CX = CanvasSize;
                size.CY = CanvasSize;
                POINT src = new POINT();
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1; // AC_SRC_ALPHA
                bool updated = UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2); // ULW_ALPHA
                if (!updated) LogOrbIssue("UpdateLayeredWindow failed, win32=" + Marshal.GetLastWin32Error());
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void DrawOrb(Graphics g, float t, float cx, float cy, float r, float presence, float intro, float exitFactor)
        {
            g.Clear(Color.Transparent);
            g.ScaleTransform(Supersample, Supersample);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // --- breathing pulse rings ---
            if (presence > 0.01f && intro > 0.6f && exitFactor > 0.9f && !_dragging)
            {
                for (int k = 0; k < 2; k++)
                {
                    float phase = (t / 2.9f + k * 0.5f) % 1f;
                    float rr = r + 4.5f + phase * 21f;
                    float fade = (1f - phase);
                    int alpha = (int)(105f * fade * fade * presence * (0.70f + 0.30f * _hoverMix));
                    if (alpha > 1)
                    {
                        using (Pen ring = new Pen(Color.FromArgb(alpha, 247, 150, 104), 1.5f + fade * 1.2f))
                        {
                            g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
                        }
                    }
                }
            }

            // --- warm hover halo ---
            if (_hoverMix > 0.02f && exitFactor > 0.8f)
            {
                float hr = r + 17f;
                RectangleF halo = new RectangleF(cx - hr, cy - hr, hr * 2f, hr * 2f);
                using (GraphicsPath hp = new GraphicsPath())
                {
                    hp.AddEllipse(halo);
                    using (PathGradientBrush hb = new PathGradientBrush(hp))
                    {
                        hb.CenterPoint = new PointF(cx, cy);
                        hb.CenterColor = Color.FromArgb((int)(48f * _hoverMix), 255, 166, 112);
                        hb.SurroundColors = new Color[] { Color.FromArgb(0, 255, 166, 112) };
                        g.FillPath(hb, hp);
                    }
                }
            }

            // --- soft contact shadow floating beneath the sphere ---
            RectangleF shadow = new RectangleF(cx - r * 0.82f, cy + r * 0.45f, r * 1.64f, r * 0.84f + 8f);
            using (GraphicsPath sp = new GraphicsPath())
            {
                sp.AddEllipse(shadow);
                using (PathGradientBrush sb = new PathGradientBrush(sp))
                {
                    sb.CenterPoint = new PointF(cx, cy + r * 0.82f + 4f);
                    int sa = (int)((54f + 24f * _hoverMix) * exitFactor * Clamp01(intro));
                    sb.CenterColor = Color.FromArgb(sa, 102, 42, 28);
                    sb.SurroundColors = new Color[] { Color.FromArgb(0, 102, 42, 28) };
                    g.FillPath(sb, sp);
                }
            }

            RectangleF orb = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
            using (GraphicsPath circle = new GraphicsPath())
            {
                circle.AddEllipse(orb);
                // base luminous radial gradient (peach light from upper-left, warm coral rim)
                using (PathGradientBrush body = new PathGradientBrush(circle))
                {
                    body.CenterPoint = new PointF(cx - r * 0.32f, cy - r * 0.38f);
                    body.CenterColor = Color.FromArgb(255, 255, 222, 174);
                    body.SurroundColors = new Color[] { Color.FromArgb(255, 232, 83, 65) };
                    body.FocusScales = new PointF(0.10f, 0.10f);
                    g.FillPath(body, circle);
                }
                // deepen the lower-right side for a glassy spherical volume
                GraphicsState inner = g.Save();
                g.SetClip(circle);
                using (LinearGradientBrush shade = new LinearGradientBrush(new RectangleF(cx - r, cy - r, r * 2f, r * 2f), Color.FromArgb(0, 150, 26, 32), Color.FromArgb(82, 150, 26, 32), 48f))
                {
                    Blend shadeBlend = new Blend(3);
                    shadeBlend.Positions = new float[] { 0f, 0.55f, 1f };
                    shadeBlend.Factors = new float[] { 0f, 0.16f, 1f };
                    shade.Blend = shadeBlend;
                    g.FillRectangle(shade, orb);
                }
                // warm bounced light on the lower-right rim
                using (PathGradientBrush bounce = new PathGradientBrush(circle))
                {
                    bounce.CenterPoint = new PointF(cx + r * 0.60f, cy + r * 0.72f);
                    bounce.CenterColor = Color.FromArgb(75, 255, 203, 142);
                    bounce.SurroundColors = new Color[] { Color.FromArgb(0, 255, 203, 142) };
                    bounce.FocusScales = new PointF(0.02f, 0.02f);
                    g.FillPath(bounce, circle);
                }
                g.Restore(inner);
                // rim light
                RectangleF rim = new RectangleF(cx - r + 0.8f, cy - r + 0.8f, r * 2f - 1.6f, r * 2f - 1.6f);
                using (Pen rimPen = new Pen(Color.FromArgb(112, 255, 239, 214), Math.Max(1f, r * 0.045f)))
                {
                    g.DrawArc(rimPen, rim, 186f, 118f);
                }
                using (Pen rimDark = new Pen(Color.FromArgb(70, 150, 32, 36), Math.Max(1f, r * 0.045f)))
                {
                    g.DrawArc(rimDark, rim, 12f, 118f);
                }
            }

            // --- glossy specular highlights ---
            GraphicsState glass = g.Save();
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(orb);
                g.SetClip(clip);
                float shimmer = 1.3f * (float)Math.Sin(t * 1.15f) + 0.6f * _hoverMix;
                float hrx = r * 0.64f;
                float hry = r * 0.35f;
                GraphicsState shineState = g.Save();
                g.TranslateTransform(cx, cy, MatrixOrder.Append);
                g.RotateTransform(-27f, MatrixOrder.Append);
                using (GraphicsPath sp2 = new GraphicsPath())
                {
                    sp2.AddEllipse(new RectangleF(-r * 0.47f + shimmer, -r * 0.66f, hrx, hry));
                    using (SolidBrush sb2 = new SolidBrush(Color.FromArgb(78, 255, 255, 255))) g.FillPath(sb2, sp2);
                }
                g.Restore(shineState);
                Ui.Circle(g, cx - r * 0.25f + shimmer * 0.5f, cy - r * 0.44f, Math.Max(1.1f, r * 0.075f), Color.FromArgb(155, 255, 255, 255));
                Ui.Circle(g, cx + r * 0.47f, cy + r * 0.36f, Math.Max(1f, r * 0.045f), Color.FromArgb(72, 255, 240, 214));
                g.Restore(glass);
            }

            // --- crisp white bell silhouette ---
            float bellH = r * 1.03f;
            Color bell = Color.FromArgb((int)(255f * Clamp01(exitFactor)), 255, 252, 245);
            Ui.DrawBellGlyph(g, cx + 0.3f, cy + 1.35f, bellH, Color.FromArgb((int)(38f * exitFactor), 130, 30, 28));
            Ui.DrawBellGlyph(g, cx, cy - 0.15f + (_pressed ? 0.4f : 0f), bellH, bell);

            // --- pending reminder badge ---
            if (_pending > 0 && exitFactor > 0.82f && intro > 0.78f)
            {
                float br = 10.2f * (1f + Math.Min(0.20f, _badgeEnergy * 0.16f));
                float bx = cx + r * 0.715f;
                float by = cy - r * 0.735f;
                Ui.Circle(g, bx, by + 1.2f, br + 0.8f, Color.FromArgb(46, 74, 28, 20));
                Ui.Circle(g, bx, by, br + 1.4f, Color.FromArgb(238, 255, 243, 230));
                using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(bx - br, by - br, br * 2f, br * 2f), Theme.Hex("#1D6555"), Theme.Hex("#0F3D34"), 55f))
                {
                    g.FillEllipse(bg, bx - br, by - br, br * 2f, br * 2f);
                }
                string txt = _pending > 99 ? "99+" : _pending.ToString();
                Font bf = Theme.Num(txt.Length > 2 ? 6.3f : 7.5f, true);
                using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush tb = new SolidBrush(Color.White)) g.DrawString(txt, bf, tb, new RectangleF(bx - br - 2f, by - br - 0.4f, br * 2f + 4f, br * 2f + 1f), sf);
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            try { _graphics.Dispose(); } catch { }
            try { _canvas.Dispose(); } catch { }
            try { _renderGraphics.Dispose(); } catch { }
            try { _renderCanvas.Dispose(); } catch { }
            base.OnFormClosed(e);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int CX; public int CY; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    }

    /// <summary>
    /// A short-lived borderless top-most overlay that smoothly shrinks the main window snapshot into the orb
    /// (or expands it back). It paints a single bitmap each frame, so it stays fast and never flickers.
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
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly int _duration;
        private const float ExpandFadeFraction = 0.32f;
        private const float OrbAnchorMorph = 0.80f;
        private bool _signaled;
        private bool _prepared;

        public OrbMorphOverlay(Bitmap snapshot, Rectangle windowRect, Point orbCenter, float orbDiameter, bool expanding, Action completed)
        {
            _snapshot = snapshot;
            _windowRect = windowRect;
            _orbCenter = orbCenter;
            _orbDiameter = orbDiameter;
            _expanding = expanding;
            _completed = completed;
            _duration = expanding ? 440 : 330;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _timer = new Timer();
            _timer.Interval = 15;
            _timer.Tick += OnTick;
            ApplyProgress(_expanding ? 1f : 0f);
            // When expanding, the real orb stays visible underneath and this snapshot blooms in
            // over it instead of replacing it abruptly.
            if (_expanding) Opacity = 0.01;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // tool window
                cp.ExStyle |= 0x08000000; // no activate
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_prepared)
            {
                _prepared = true;
                _clock.Restart();
                ApplyProgress(_expanding ? 1f : 0f);
            }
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
            float raw = (float)Math.Min(1.0, _clock.Elapsed.TotalMilliseconds / _duration);
            float eased = Smooth(raw);
            // Expanding: circle -> full window. Collapsing: full window -> circle.
            ApplyProgress(_expanding ? 1f - eased : eased);
            if (_expanding)
            {
                float fade = Math.Min(1f, raw / ExpandFadeFraction);
                fade = fade * fade * (3f - 2f * fade);
                Opacity = 0.01 + 0.99 * fade;
            }
            if (raw >= 1f && !_signaled)
            {
                if (_expanding) Opacity = 1.0;
                _signaled = true;
                _timer.Stop();
                Action cb = _completed;
                if (cb != null && IsHandleCreated && !IsDisposed)
                {
                    try { BeginInvoke(cb); } catch { }
                }
            }
        }

        /// <summary>morph in [0..1]: 0 = full main window, 1 = orb-sized circle.</summary>
        private void ApplyProgress(float morph)
        {
            float m = Math.Max(0f, Math.Min(1f, morph));
            float w = _windowRect.Width + (_orbDiameter - _windowRect.Width) * m;
            float h = _windowRect.Height + (_orbDiameter - _windowRect.Height) * m;
            float cx = _windowRect.Left + _windowRect.Width / 2f;
            float cy = _windowRect.Top + _windowRect.Height / 2f;
            // While the overlay is still small (m >= 0.80) it stays perfectly concentric with
            // the real floating orb. This lets the orb bloom into the expanding snapshot instead
            // of leaving a second ball trailing beside it. Only after it fully covers the orb
            // does the bubble glide toward the main window's centre.
            float travel = 0f;
            if (m < OrbAnchorMorph)
            {
                travel = Smooth((OrbAnchorMorph - m) / OrbAnchorMorph);
            }
            float tx = _orbCenter.X + (cx - _orbCenter.X) * travel;
            float ty = _orbCenter.Y + (cy - _orbCenter.Y) * travel;
            int iw = Math.Max(12, (int)Math.Round(w));
            int ih = Math.Max(12, (int)Math.Round(h));
            Bounds = new Rectangle((int)Math.Round(tx - w / 2f), (int)Math.Round(ty - h / 2f), iw, ih);
            float corner = Math.Min(iw, ih) / 2f;
            float radius = m < 0.55f ? 16f + (corner - 16f) * (m / 0.55f) : corner;
            radius = Math.Max(4f, Math.Min(corner, radius));
            using (GraphicsPath gp = Ui.Rounded(new RectangleF(0, 0, iw, ih), radius))
            {
                Region old = Region;
                Region = new Region(gp);
                if (old != null) old.Dispose();
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Theme.Bg);
            if (_snapshot != null)
            {
                g.DrawImage(_snapshot, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), 0, 0, _snapshot.Width, _snapshot.Height, GraphicsUnit.Pixel);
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
            base.OnFormClosed(e);
        }
    }
}
