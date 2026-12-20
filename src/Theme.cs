using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace WorkReminder
{
    /// <summary>Colour palette, cached fonts and GDI+ drawing helpers shared by every surface.</summary>
    public static class Theme
    {
        public static readonly Color Bg = Hex("#F4F1EA");
        public static readonly Color SidebarTop = Hex("#143E35");
        public static readonly Color SidebarBottom = Hex("#0D2D27");
        public static readonly Color SidebarActive = Hex("#285A4E");
        public static readonly Color SidebarHover = Hex("#1D4B41");
        public static readonly Color SidebarText = Hex("#EAF3EF");
        public static readonly Color SidebarMuted = Hex("#9CBEB4");
        public static readonly Color SidebarFaint = Hex("#6F9990");
        public static readonly Color Mint = Hex("#9FE0CB");
        public static readonly Color Card = Hex("#FFFFFF");
        public static readonly Color CardBorder = Hex("#ECE7DD");
        public static readonly Color CardSoft = Hex("#FAF8F3");
        public static readonly Color Field = Hex("#F7F5EF");
        public static readonly Color FieldBorder = Hex("#E4DED2");
        public static readonly Color Divider = Hex("#EFEAE0");
        public static readonly Color Text = Hex("#1D2C28");
        public static readonly Color TextSoft = Hex("#5F706A");
        public static readonly Color TextMuted = Hex("#8D9A94");
        public static readonly Color TextFaint = Hex("#B4BDB7");
        public static readonly Color Green = Hex("#1D6C5A");
        public static readonly Color GreenDark = Hex("#154F41");
        public static readonly Color GreenHover = Hex("#185D4E");
        public static readonly Color GreenLight = Hex("#2E9077");
        public static readonly Color GreenSoft = Hex("#E9F4EF");
        public static readonly Color GreenBorder = Hex("#CFE4DA");
        public static readonly Color Coral = Hex("#E97051");
        public static readonly Color CoralDark = Hex("#D15A3D");
        public static readonly Color CoralSoft = Hex("#FCEDE7");
        public static readonly Color Amber = Hex("#E7A347");
        public static readonly Color AmberSoft = Hex("#FCF3E2");
        public static readonly Color Danger = Hex("#D45243");
        public static readonly Color DangerSoft = Hex("#FBEBE8");
        public static readonly Color ShadowColor = Hex("#1B342D");

        public const string IconFamily = "Segoe MDL2 Assets";
        public const string UiFamily = "Microsoft YaHei UI";
        public const string LatinFamily = "Segoe UI";

        public const int IcoAdd = 0xE710;
        public const int IcoEdit = 0xE70F;
        public const int IcoDelete = 0xE74D;
        public const int IcoClose = 0xE711;
        public const int IcoCheck = 0xE73E;
        public const int IcoCheckCircle = 0xE930;
        public const int IcoCalendar = 0xE787;
        public const int IcoClock = 0xE823;
        public const int IcoBell = 0xEA8F;
        public const int IcoRepeat = 0xE8EE;
        public const int IcoFlag = 0xE7C1;
        public const int IcoStar = 0xE735;
        public const int IcoInfo = 0xE946;
        public const int IcoSearch = 0xE721;
        public const int IcoSettings = 0xE713;
        public const int IcoList = 0xE8FD;
        public const int IcoHome = 0xE80F;
        public const int IcoDown = 0xE70D;
        public const int IcoUp = 0xE70E;
        public const int IcoLeft = 0xE76B;
        public const int IcoRight = 0xE76C;
        public const int IcoRefresh = 0xE72C;
        public const int IcoSave = 0xE74E;
        public const int IcoFolder = 0xE8B7;
        public const int IcoDownload = 0xE896;
        public const int IcoUpload = 0xE898;
        public const int IcoSync = 0xE895;

        private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();

        public static Color Hex(string hex)
        {
            hex = hex.TrimStart('#');
            int r = Convert.ToInt32(hex.Substring(0, 2), 16);
            int g = Convert.ToInt32(hex.Substring(2, 2), 16);
            int b = Convert.ToInt32(hex.Substring(4, 2), 16);
            return Color.FromArgb(255, r, g, b);
        }

        public static Color Alpha(Color c, int a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(255,
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static Font Font(float pt, FontStyle style = FontStyle.Regular, string family = UiFamily)
        {
            string key = family + "|" + pt.ToString("0.##") + "|" + (int)style;
            Font f;
            if (!Fonts.TryGetValue(key, out f))
            {
                f = new Font(family, pt, style, GraphicsUnit.Point);
                Fonts[key] = f;
            }
            return f;
        }

        public static Font Ui(float pt, bool bold = false)
        {
            return Font(pt, bold ? FontStyle.Bold : FontStyle.Regular, UiFamily);
        }

        public static Font Num(float pt, bool bold = false)
        {
            return Font(pt, bold ? FontStyle.Bold : FontStyle.Regular, LatinFamily);
        }

        public static Font Icon(float pt)
        {
            return Font(pt, FontStyle.Regular, IconFamily);
        }

        public class CatColor
        {
            public Color Main;
            public Color Soft;
            public Color Dark;
        }

        public static CatColor Cat(string key)
        {
            switch (key)
            {
                case "work": return new CatColor { Main = Hex("#2B9C8B"), Soft = Hex("#E3F3EF"), Dark = Hex("#1B7669") };
                case "personal": return new CatColor { Main = Hex("#E9896B"), Soft = Hex("#FCECE5"), Dark = Hex("#BC5B41") };
                case "study": return new CatColor { Main = Hex("#6E82D8"), Soft = Hex("#EBEEFA"), Dark = Hex("#4E61B5") };
                case "health": return new CatColor { Main = Hex("#74AC5E"), Soft = Hex("#EAF5E3"), Dark = Hex("#4E833C") };
                default: return new CatColor { Main = Hex("#D9A441"), Soft = Hex("#FBF1DB"), Dark = Hex("#9B701E") };
            }
        }
    }

    public static class Ui
    {
        public static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0)
            {
                p.AddRectangle(r);
                return p;
            }
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static GraphicsPath TopRounded(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Y + d, r.Right, r.Bottom);
            p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            p.AddLine(r.X, r.Bottom, r.X, r.Y + d);
            p.CloseFigure();
            return p;
        }

        public static void FillRounded(Graphics g, RectangleF r, float radius, Color color)
        {
            using (GraphicsPath p = Rounded(r, radius))
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillPath(b, p);
            }
        }

        public static void FillRounded(Graphics g, Rectangle r, int radius, Color color)
        {
            FillRounded(g, new RectangleF(r.X, r.Y, r.Width, r.Height), radius, color);
        }

        public static void DrawRounded(Graphics g, RectangleF r, float radius, Color color, float width = 1f)
        {
            using (GraphicsPath p = Rounded(r, radius))
            using (Pen pen = new Pen(color, width))
            {
                pen.Alignment = PenAlignment.Inset;
                g.DrawPath(pen, p);
            }
        }

        public static void FillGradient(Graphics g, RectangleF r, float radius, Color c1, Color c2, float angle)
        {
            using (GraphicsPath p = Rounded(r, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(r, c1, c2, angle))
            {
                g.FillPath(b, p);
            }
        }

        public static void Shadow(Graphics g, RectangleF r, float radius, int alpha, float spread, float offsetY)
        {
            int layers = 5;
            for (int i = layers; i >= 1; i--)
            {
                float grow = spread * i / layers;
                RectangleF rr = RectangleF.Inflate(r, grow * 0.55f, grow);
                rr.Offset(0, offsetY * i / layers);
                int a = (int)(alpha * (0.18f + 0.16f * (layers - i + 1)));
                FillRounded(g, rr, radius + grow * 0.5f, Color.FromArgb(Math.Min(alpha, a), Theme.ShadowColor));
            }
        }

        public static void Circle(Graphics g, float cx, float cy, float radius, Color fill)
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, cx - radius, cy - radius, radius * 2f, radius * 2f);
        }

        public static void CircleOutline(Graphics g, float cx, float cy, float radius, Color color, float width)
        {
            using (Pen p = new Pen(color, width)) g.DrawEllipse(p, cx - radius, cy - radius, radius * 2f, radius * 2f);
        }

        private static StringFormat MakeFormat(StringAlignment h, StringAlignment v, StringTrimming trim, bool wrap)
        {
            StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
            sf.Alignment = h;
            sf.LineAlignment = v;
            sf.Trimming = trim;
            if (!wrap)
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap;
            }
            else
            {
                sf.FormatFlags &= ~StringFormatFlags.NoWrap;
            }
            return sf;
        }

        public static void Text(Graphics g, string text, Font font, Color color, RectangleF rect,
            StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center,
            bool ellipsis = true, bool wrap = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            StringFormat sf = MakeFormat(h, v, ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None, wrap);
            using (sf)
            using (SolidBrush b = new SolidBrush(color))
            {
                g.DrawString(text, font, b, rect, sf);
            }
        }

        public static void Text(Graphics g, string text, Font font, Color color, float x, float y, float w, float height,
            StringAlignment align = StringAlignment.Near, bool ellipsis = true)
        {
            Text(g, text, font, color, new RectangleF(x, y, w, height), align, StringAlignment.Center, ellipsis, false);
        }

        public static float Measure(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            using (StringFormat sf = MakeFormat(StringAlignment.Near, StringAlignment.Near, StringTrimming.None, false))
            {
                return g.MeasureString(text, font, new SizeF(100000f, 100000f), sf).Width;
            }
        }

        public static SizeF MeasureBox(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return SizeF.Empty;
            using (StringFormat sf = MakeFormat(StringAlignment.Near, StringAlignment.Near, StringTrimming.None, false))
            {
                return g.MeasureString(text, font, new SizeF(100000f, 100000f), sf);
            }
        }

        public static void Icon(Graphics g, int code, float pt, Color color, RectangleF rect)
        {
            string s = ((char)code).ToString();
            Font f = Theme.Icon(pt);
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
                using (SolidBrush b = new SolidBrush(color))
                {
                    g.DrawString(s, f, b, rect, sf);
                }
            }
        }

        public static void Icon(Graphics g, int code, float pt, Color color, float x, float y, float w, float h)
        {
            Icon(g, code, pt, color, new RectangleF(x, y, w, h));
        }

        /// <summary>The coral gradient rounded-square bell badge used throughout the app.</summary>
        public static void DrawAppBadge(Graphics g, RectangleF r)
        {
            float radius = r.Width * 0.3f;
            using (GraphicsPath path = Rounded(r, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Theme.Hex("#FFAD73"), Theme.Hex("#EC634B"), 55f))
            {
                g.FillPath(b, path);
            }
            // soft highlight
            using (SolidBrush highlight = new SolidBrush(Color.FromArgb(36, 255, 255, 255)))
            {
                g.FillEllipse(highlight, r.X - r.Width * 0.30f, r.Y - r.Height * 0.55f, r.Width * 1.4f, r.Height * 1.05f);
            }
            Ui.Icon(g, Theme.IcoBell, r.Width * 0.47f, Color.White, new RectangleF(r.X, r.Y - r.Height * 0.015f, r.Width, r.Height));
        }

        /// <summary>Filled vector bell silhouette used by the floating orb (crisp at any animated scale).</summary>
        public static void DrawBellGlyph(Graphics g, float cx, float cy, float height, Color color)
        {
            float u = height / 336f;
            float ox = cx - 256f * u;
            float oy = cy - 270f * u;
            Func<float, float, PointF> P = delegate(float x, float y) { return new PointF(ox + x * u, oy + y * u); };
            using (GraphicsPath p = new GraphicsPath())
            {
                p.StartFigure();
                p.AddBezier(P(256, 124), P(221, 124), P(191, 148), P(186, 197));
                p.AddBezier(P(186, 197), P(184, 243), P(180, 280), P(152, 318));
                p.AddBezier(P(152, 318), P(136, 337), P(126, 352), P(129, 363));
                p.AddBezier(P(129, 363), P(132, 378), P(148, 386), P(170, 386));
                p.AddLine(P(170, 386), P(342, 386));
                p.AddBezier(P(342, 386), P(364, 386), P(380, 378), P(383, 363));
                p.AddBezier(P(383, 363), P(386, 352), P(376, 337), P(360, 318));
                p.AddBezier(P(360, 318), P(332, 280), P(328, 243), P(326, 197));
                p.AddBezier(P(326, 197), P(321, 148), P(291, 124), P(256, 124));
                p.CloseFigure();
                p.AddEllipse(ox + 237f * u, oy + 102f * u, 38f * u, 38f * u);
                p.AddEllipse(ox + 232f * u, oy + 390f * u, 48f * u, 48f * u);
                using (SolidBrush b = new SolidBrush(color)) g.FillPath(b, p);
            }
        }

        public static void DrawCheckbox(Graphics g, float cx, float cy, float radius, bool isChecked, Color accent, bool hover)
        {
            if (isChecked)
            {
                Circle(g, cx, cy, radius, accent);
                Icon(g, Theme.IcoCheck, radius * 0.95f, Color.White, cx - radius, cy - radius - 0.5f, radius * 2f, radius * 2f);
            }
            else
            {
                if (hover) Circle(g, cx, cy, radius, Theme.Alpha(accent, 28));
                CircleOutline(g, cx, cy, radius - 0.75f, hover ? accent : Theme.Hex("#C5D0C9"), hover ? 1.8f : 1.35f);
            }
        }

        public static void DrawPill(Graphics g, RectangleF r, Color fill, string text, Font font, Color textColor)
        {
            FillRounded(g, r, r.Height / 2f, fill);
            Text(g, text, font, textColor, r, StringAlignment.Center, StringAlignment.Center, false);
        }

        public static string Two(int n) { return n.ToString("00"); }
    }
}
