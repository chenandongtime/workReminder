"""Generate the WorkReminder application icon (no third-party assets required)."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "assets"
ASSETS.mkdir(exist_ok=True)
S = 1024  # draw at 2x, then downsample


def cubic(p0, p1, p2, p3, n=36):
    pts = []
    for i in range(n + 1):
        t = i / n
        mt = 1 - t
        x = mt**3 * p0[0] + 3 * mt**2 * t * p1[0] + 3 * mt * t**2 * p2[0] + t**3 * p3[0]
        y = mt**3 * p0[1] + 3 * mt**2 * t * p1[1] + 3 * mt * t**2 * p2[1] + t**3 * p3[1]
        pts.append((x, y))
    return pts


# ---------- gradient rounded tile ----------
r = int(S * 0.255)
top = Image.new("RGBA", (S, S), (0, 0, 0, 0))
# vertical-ish diagonal gradient
c1 = (255, 187, 112)
c2 = (232, 89, 70)
px = top.load()
for y in range(S):
    for x in range(S):
        t = (x * 0.42 + y * 0.58) / S
        px[x, y] = (
            int(c1[0] + (c2[0] - c1[0]) * t),
            int(c1[1] + (c2[1] - c1[1]) * t),
            int(c1[2] + (c2[2] - c1[2]) * t),
            255,
        )
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=r, fill=255)
tile = Image.new("RGBA", (S, S), (0, 0, 0, 0))
tile.paste(top, (0, 0), mask)

# soft light bloom in the upper-left corner
glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(glow).ellipse((-S * 0.22, -S * 0.36, S * 0.72, S * 0.55), fill=(255, 255, 255, 44))
glow = glow.filter(ImageFilter.GaussianBlur(28))
tile = Image.alpha_composite(tile, Image.composite(glow, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))

# ---------- bell silhouette (coordinates in 512 space, scaled) ----------
u = S / 512.0


def sc(pts):
    return [(x * u, y * u) for x, y in pts]


def stroke_poly(draw, pts, fill):
    draw.polygon(sc(pts), fill=fill)


bell_pts = []
# dome / bell body
bell_pts += cubic((256, 124), (221, 124), (191, 148), (186, 197))
bell_pts += cubic((186, 197), (184, 243), (180, 280), (152, 318))
bell_pts += cubic((152, 318), (136, 337), (126, 352), (129, 363))
bell_pts += cubic((129, 363), (132, 378), (148, 386), (170, 386))
bell_pts += [(170, 386), (342, 386)]
bell_pts += cubic((342, 386), (364, 386), (380, 378), (383, 363))
bell_pts += cubic((383, 363), (386, 352), (376, 337), (360, 318))
bell_pts += cubic((360, 318), (332, 280), (328, 243), (326, 197))
bell_pts += cubic((326, 197), (321, 148), (291, 124), (256, 124))

# shadow below the bell for a little depth
shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
sd = ImageDraw.Draw(shadow)
sd.ellipse((int(218 * u), int(383 * u), int(294 * u), int(455 * u)), fill=(120, 38, 24, 70))
shadow = shadow.filter(ImageFilter.GaussianBlur(7 * u))
# clip shadow inside mask
shadow_clip = Image.composite(shadow, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask)
tile = Image.alpha_composite(tile, shadow_clip)

bell_layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
bd = ImageDraw.Draw(bell_layer)
white = (255, 253, 247, 255)
# knob
bd.ellipse((int(237 * u), int(102 * u), int(275 * u), int(140 * u)), fill=white)
stroke_poly(bd, bell_pts, white)
# clapper
bd.ellipse((int(232 * u), int(390 * u), int(280 * u), int(438 * u)), fill=white)
# soft edge anti-alias via supersampling already; add subtle warm face highlight
tile = Image.alpha_composite(tile, bell_layer)

# output
icon512 = tile.resize((512, 512), Image.LANCZOS)
icon512.save(ASSETS / "app.png")
icon256 = tile.resize((256, 256), Image.LANCZOS)
icon256.save(
    ASSETS / "app.ico",
    format="ICO",
    sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (40, 40), (32, 32), (24, 24), (20, 20), (16, 16)],
)
print("generated", ASSETS / "app.ico", (ASSETS / "app.ico").stat().st_size)
