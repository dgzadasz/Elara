# Draws the fallback device illustrations used by Device Hub.
# Matte black hardware on a transparent background, lit from above like a product shot.
# usage: python tools/make_devices.py
import math
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageChops

OUT = Path(__file__).resolve().parent.parent / "src" / "Elara" / "Assets" / "devices"
OUT.mkdir(parents=True, exist_ok=True)

W, H = 640, 480
S = 4
CW, CH = W * S, H * S


def px(v):
    return int(v * S)


def box(x0, y0, x1, y1):
    return [px(x0), px(y0), px(x1), px(y1)]


def new_mask():
    m = Image.new("L", (CW, CH), 0)
    return m, ImageDraw.Draw(m)


def shift(m, dx, dy):
    out = Image.new("L", m.size, 0)
    out.paste(m, (px(dx), px(dy)))
    return out


def vgrad(top, bottom, y0=0, y1=H):
    g = Image.new("RGB", (1, CH))
    a, b = px(y0), px(y1)
    for y in range(CH):
        t = min(1, max(0, (y - a) / max(1, b - a)))
        t = t * t * (3 - 2 * t)
        g.putpixel((0, y), tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)))
    return g.resize((CW, CH))


def put(img, m, color, alpha=1.0):
    layer = Image.new("RGBA", (CW, CH), (0, 0, 0, 0))
    src = color if isinstance(color, Image.Image) else Image.new("RGB", (CW, CH), color)
    layer.paste(src, (0, 0), m if alpha >= 1 else m.point(lambda v: int(v * alpha)))
    img.alpha_composite(layer)


def solid(img, m, y0, y1, top=(58, 58, 63), bottom=(14, 14, 16), rim=0.55, depth=10, soft=6):
    """A matte part: body gradient, light catching the top edge, falloff toward the bottom."""
    put(img, m, vgrad(top, bottom, y0, y1))
    # top rim light
    edge = ImageChops.subtract(m, shift(m, 0, 2.2).filter(ImageFilter.GaussianBlur(px(1))))
    put(img, edge, (235, 235, 240), rim)
    # broad soft highlight under the rim
    glow = ImageChops.subtract(m, shift(m, 0, depth).filter(ImageFilter.GaussianBlur(px(soft))))
    put(img, glow, (255, 255, 255), rim * 0.16)
    # bottom occlusion
    occ = ImageChops.subtract(m, shift(m, 0, -depth * 0.8).filter(ImageFilter.GaussianBlur(px(soft))))
    put(img, occ, (0, 0, 0), 0.55)


def floor_shadow(img, cx, cy, rx, ry, strength=0.9):
    m, d = new_mask()
    d.ellipse(box(cx - rx, cy - ry, cx + rx, cy + ry), fill=255)
    m = m.filter(ImageFilter.GaussianBlur(px(16)))
    put(img, m, (0, 0, 0), strength)


def line(img, pts, width, color, alpha=1.0, blur=0):
    m, d = new_mask()
    d.line([(px(x), px(y)) for x, y in pts], fill=255, width=px(width), joint="curve")
    if blur:
        m = m.filter(ImageFilter.GaussianBlur(px(blur)))
    put(img, m, color, alpha)


def rounded(d, b, r, fill=255):
    d.rounded_rectangle(box(*b), radius=px(r), fill=fill)


def arc_band(cx, cy, r_out, r_in, a0, a1):
    m, d = new_mask()
    d.pieslice(box(cx - r_out, cy - r_out, cx + r_out, cy + r_out), a0, a1, fill=255)
    d.pieslice(box(cx - r_in, cy - r_in, cx + r_in, cy + r_in), a0 - 1, a1 + 1, fill=0)
    return m


def finish(img, name):
    img = img.resize((W, H), Image.LANCZOS)
    img.save(OUT / f"{name}.png", optimize=True)
    print("wrote", name)


def canvas():
    return Image.new("RGBA", (CW, CH), (0, 0, 0, 0))


# ---------------------------------------------------------------- headset
def headset():
    img = canvas()
    floor_shadow(img, 320, 418, 150, 16)
    cx = 320
    # steel slider band behind the padding
    band = arc_band(cx, 228, 162, 150, 180, 360)
    solid(img, band, 60, 230, (120, 120, 128), (40, 40, 44), rim=0.7, depth=3, soft=2)
    # padded headband with stitching
    pad = arc_band(cx, 232, 150, 128, 196, 344)
    solid(img, pad, 80, 200, (54, 54, 58), (18, 18, 20), rim=0.45, depth=8)
    for i in range(34):
        a = math.radians(198 + i * 4.3)
        r = 139
        x, y = cx + r * math.cos(a), 232 + r * math.sin(a)
        line(img, [(x - 1.2 * math.sin(a), y + 1.2 * math.cos(a)), (x + 1.2 * math.sin(a), y - 1.2 * math.cos(a))], 1.1, (120, 120, 126), 0.55)
    # yokes
    for side in (-1, 1):
        x = cx + side * 150
        m, d = new_mask()
        rounded(d, (x - 9, 214, x + 9, 268), 6)
        solid(img, m, 214, 268, (96, 96, 102), (30, 30, 34), rim=0.6, depth=3, soft=2)
        # hinge pin
        m, d = new_mask()
        d.ellipse(box(x - 5, 258, x + 5, 268), fill=255)
        put(img, m, (150, 150, 156))
    # ear cups
    for side in (-1, 1):
        x = cx + side * 146
        # cushion (velour) — slightly inside the cup, toward the center
        m, d = new_mask()
        d.rounded_rectangle(box(x - side * 4 - 40, 250, x - side * 4 + 40, 398), radius=px(40), fill=255)
        solid(img, m, 250, 398, (40, 40, 44), (10, 10, 11), rim=0.25, depth=12, soft=8)
        # shell
        m, d = new_mask()
        d.rounded_rectangle(box(x + side * 6 - 36, 256, x + side * 6 + 36, 392), radius=px(36), fill=255)
        solid(img, m, 256, 392, (70, 70, 76), (12, 12, 14), rim=0.6, depth=12)
        # machined ring
        ring, rd = new_mask()
        rd.rounded_rectangle(box(x + side * 6 - 24, 278, x + side * 6 + 24, 370), radius=px(24), outline=255, width=px(2.2))
        put(img, ring, (170, 170, 178), 0.55)
        # perforated grille
        g, gd = new_mask()
        for row in range(10):
            for col in range(4):
                gx = x + side * 6 - 12 + col * 8 + (4 if row % 2 else 0)
                gy = 290 + row * 7.6
                if abs(gx - (x + side * 6)) < 17:
                    gd.ellipse(box(gx - 1.6, gy - 1.6, gx + 1.6, gy + 1.6), fill=255)
        put(img, g, (4, 4, 5), 0.9)
    # boom microphone from the left cup
    line(img, [(184, 360), (196, 392), (226, 410), (262, 414)], 5, (22, 22, 25))
    line(img, [(184, 358), (196, 390), (226, 408), (262, 412)], 1.2, (140, 140, 148), 0.5)
    m, d = new_mask()
    rounded(d, (256, 406, 284, 420), 7)
    solid(img, m, 406, 420, (80, 80, 86), (20, 20, 22), rim=0.6, depth=2, soft=2)
    finish(img, "headset")


# ---------------------------------------------------------------- mouse
def mouse():
    img = canvas()
    floor_shadow(img, 320, 420, 92, 14)
    m, d = new_mask()
    # ergonomic symmetric shell drawn as a smooth polygon
    pts = []
    for i in range(181):
        t = i / 180 * 2 * math.pi
        x = math.sin(t)
        y = -math.cos(t)
        width = 70 + 8 * (1 - abs(y)) - (10 if y < -0.3 else 0) * (-y)
        pts.append((px(320 + x * width), px(250 + y * 162 + (8 * y * y if y > 0 else 0))))
    d.polygon(pts, fill=255)
    shell = m.filter(ImageFilter.GaussianBlur(px(0.6)))
    solid(img, shell, 88, 420, (64, 64, 70), (10, 10, 12), rim=0.6, depth=18, soft=10)
    # gloss streak along the left of the shell
    streak, sd = new_mask()
    sd.ellipse(box(266, 150, 292, 330), fill=255)
    streak = ImageChops.multiply(streak.filter(ImageFilter.GaussianBlur(px(12))), shell)
    put(img, streak, (255, 255, 255), 0.08)
    # button split and center channel
    line(img, [(320, 92), (320, 214)], 2.2, (0, 0, 0), 0.9)
    line(img, [(321.5, 94), (321.5, 212)], 0.8, (150, 150, 156), 0.35)
    line(img, [(254, 214), (288, 221), (320, 223), (352, 221), (386, 214)], 2, (0, 0, 0), 0.75)
    # scroll wheel with grooves
    m, d = new_mask()
    rounded(d, (312, 124, 328, 178), 7)
    put(img, m, (6, 6, 7))
    m, d = new_mask()
    rounded(d, (314.5, 128, 325.5, 174), 5.5)
    solid(img, m, 128, 174, (92, 92, 98), (26, 26, 28), rim=0.5, depth=3, soft=2)
    for i in range(12):
        y = 131 + i * 3.6
        line(img, [(315.5, y), (324.5, y)], 0.9, (0, 0, 0), 0.6)
    # DPI button
    m, d = new_mask()
    rounded(d, (315, 190, 325, 202), 3)
    solid(img, m, 190, 202, (80, 80, 86), (22, 22, 24), rim=0.4, depth=2, soft=1)
    # side buttons (left)
    for y0 in (196, 236):
        m, d = new_mask()
        rounded(d, (248, y0, 258, y0 + 34), 5)
        solid(img, m, y0, y0 + 34, (78, 78, 84), (20, 20, 22), rim=0.55, depth=3, soft=2)
    # faint embossed mark
    m, d = new_mask()
    d.ellipse(box(312, 330, 328, 346), outline=255, width=px(1.4))
    put(img, m, (110, 110, 116), 0.35)
    finish(img, "mouse")


# ---------------------------------------------------------------- keyboard
def keyboard():
    img = canvas()
    floor_shadow(img, 320, 368, 270, 18)
    # 75% layout case, slight perspective via a trapezoid
    case, d = new_mask()
    d.rounded_rectangle(box(52, 150, 588, 362), radius=px(16), fill=255)
    solid(img, case, 150, 362, (60, 60, 66), (16, 16, 18), rim=0.6, depth=8)
    plate, pd = new_mask()
    pd.rounded_rectangle(box(66, 162, 574, 348), radius=px(9), fill=255)
    put(img, plate, (8, 8, 9))
    rows = [
        [1] + [1] * 12 + [1, 1],
        [1] * 13 + [2],
        [1.5] + [1] * 12 + [1.5],
        [1.75] + [1] * 11 + [2.25],
        [2.25] + [1] * 10 + [1.75, 1],
        [1.25, 1.25, 1.25, 6.25, 1, 1, 1, 1],
    ]
    unit = 33.4
    x0, y0 = 72, 168
    accent = {(0, 0), (3, 12), (5, 3)}
    for r, row in enumerate(rows):
        x = x0
        h = 26 if r == 0 else 28.5
        y = y0 + (0 if r == 0 else 30 + (r - 1) * 30.5)
        for c, wu in enumerate(row):
            w = wu * unit - 3
            k, kd = new_mask()
            kd.rounded_rectangle(box(x, y, x + w, y + h), radius=px(4.5), fill=255)
            light = (r, c) in accent
            top = (190, 190, 196) if light else (52, 52, 57)
            bottom = (120, 120, 128) if light else (22, 22, 24)
            solid(img, k, y, y + h, top, bottom, rim=0.5 if not light else 0.8, depth=3, soft=2)
            # dished keycap top
            dish, dd = new_mask()
            dd.rounded_rectangle(box(x + 3.5, y + 2.5, x + w - 3.5, y + h - 6), radius=px(3.5), fill=255)
            put(img, dish.filter(ImageFilter.GaussianBlur(px(1.2))), (255, 255, 255) if light else (80, 80, 86), 0.14)
            x += wu * unit
    # knob in the top right corner
    m, d = new_mask()
    d.ellipse(box(546, 166, 568, 190), fill=255)
    solid(img, m, 166, 190, (150, 150, 158), (50, 50, 54), rim=0.8, depth=3, soft=2)
    for i in range(14):
        a = i / 14 * math.pi * 2
        line(img, [(557 + 9 * math.cos(a), 178 + 9 * math.sin(a)), (557 + 11 * math.cos(a), 178 + 11 * math.sin(a))], 0.8, (0, 0, 0), 0.5)
    finish(img, "keyboard")


# ---------------------------------------------------------------- controller
def controller():
    img = canvas()
    floor_shadow(img, 320, 400, 190, 16)
    body, d = new_mask()
    d.rounded_rectangle(box(150, 170, 490, 300), radius=px(64), fill=255)
    d.ellipse(box(132, 214, 262, 396), fill=255)
    d.ellipse(box(378, 214, 508, 396), fill=255)
    d.polygon([(px(200), px(290)), (px(440), px(290)), (px(400), px(320)), (px(240), px(320))], fill=255)
    body = body.filter(ImageFilter.GaussianBlur(px(3))).point(lambda v: 255 if v > 128 else 0).filter(ImageFilter.GaussianBlur(px(0.6)))
    # shoulder bumpers behind
    for side in (-1, 1):
        m, dd = new_mask()
        dd.rounded_rectangle(box(320 + side * 112 - 62, 156, 320 + side * 112 + 62, 186), radius=px(14), fill=255)
        solid(img, m, 156, 186, (70, 70, 76), (24, 24, 27), rim=0.6, depth=3, soft=2)
    solid(img, body, 170, 396, (62, 62, 68), (10, 10, 12), rim=0.6, depth=16, soft=10)

    def stick(cx, cy):
        m, dd = new_mask()
        dd.ellipse(box(cx - 26, cy - 26, cx + 26, cy + 26), fill=255)
        put(img, m, (4, 4, 5))
        m, dd = new_mask()
        dd.ellipse(box(cx - 20, cy - 22, cx + 20, cy + 18), fill=255)
        solid(img, m, cy - 22, cy + 18, (70, 70, 76), (18, 18, 20), rim=0.6, depth=4, soft=3)
        ring, rd = new_mask()
        rd.ellipse(box(cx - 13, cy - 15, cx + 13, cy + 11), outline=255, width=px(1.4))
        put(img, ring, (0, 0, 0), 0.7)

    stick(222, 236)
    stick(380, 300)
    # d-pad
    dp, dd = new_mask()
    rounded(dd, (248, 284, 266, 334), 3)
    rounded(dd, (232, 300, 282, 318), 3)
    m, md = new_mask()
    md.ellipse(box(226, 278, 288, 340), fill=255)
    put(img, m, (6, 6, 7), 0.9)
    solid(img, dp, 284, 334, (66, 66, 72), (20, 20, 22), rim=0.55, depth=3, soft=2)
    # face buttons
    for dx, dy in ((0, -22), (22, 0), (0, 22), (-22, 0)):
        bx, by = 418 + dx, 236 + dy
        m, md = new_mask()
        md.ellipse(box(bx - 11, by - 11, bx + 11, by + 11), fill=255)
        put(img, m, (4, 4, 5))
        m, md = new_mask()
        md.ellipse(box(bx - 9, by - 10, bx + 9, by + 8), fill=255)
        solid(img, m, by - 10, by + 8, (86, 86, 92), (24, 24, 26), rim=0.6, depth=2, soft=2)
    # center buttons and home
    for bx in (296, 344):
        m, md = new_mask()
        rounded(md, (bx - 7, 230, bx + 7, 240), 5)
        solid(img, m, 230, 240, (80, 80, 86), (24, 24, 26), rim=0.4, depth=2, soft=1)
    m, md = new_mask()
    md.ellipse(box(308, 196, 332, 220), fill=255)
    solid(img, m, 196, 220, (120, 120, 128), (40, 40, 44), rim=0.8, depth=3, soft=2)
    finish(img, "controller")


# ---------------------------------------------------------------- microphone
def microphone():
    img = canvas()
    floor_shadow(img, 320, 420, 100, 14)
    # base
    m, d = new_mask()
    d.ellipse(box(232, 392, 408, 424), fill=255)
    solid(img, m, 392, 424, (70, 70, 76), (16, 16, 18), rim=0.6, depth=4, soft=3)
    m, d = new_mask()
    rounded(d, (312, 300, 328, 404), 6)
    solid(img, m, 300, 404, (90, 90, 96), (26, 26, 28), rim=0.6, depth=3, soft=2)
    # yoke
    yoke = arc_band(320, 226, 72, 62, 0, 180)
    solid(img, yoke, 226, 300, (96, 96, 102), (30, 30, 34), rim=0.6, depth=3, soft=2)
    # capsule body
    m, d = new_mask()
    rounded(d, (268, 70, 372, 290), 52)
    solid(img, m, 70, 290, (60, 60, 66), (12, 12, 14), rim=0.6, depth=14, soft=8)
    # mesh head
    mesh, md = new_mask()
    rounded(md, (274, 76, 366, 196), 46)
    put(img, mesh, (20, 20, 22))
    grid, gd = new_mask()
    for i in range(-20, 40):
        gd.line([(px(260 + i * 5), px(70)), (px(260 + i * 5 + 130), px(200))], fill=255, width=px(0.9))
        gd.line([(px(380 - i * 5), px(70)), (px(380 - i * 5 - 130), px(200))], fill=255, width=px(0.9))
    put(img, ImageChops.multiply(grid, mesh), (110, 110, 118), 0.45)
    hl = ImageChops.subtract(mesh, shift(mesh, 0, 12).filter(ImageFilter.GaussianBlur(px(8))))
    put(img, hl, (255, 255, 255), 0.12)
    # trim ring and gain knob
    line(img, [(270, 200), (370, 200)], 2.4, (150, 150, 158), 0.55)
    m, d = new_mask()
    d.ellipse(box(308, 232, 332, 256), fill=255)
    solid(img, m, 232, 256, (130, 130, 138), (44, 44, 48), rim=0.8, depth=3, soft=2)
    finish(img, "microphone")


# ---------------------------------------------------------------- small devices
def dongle(name, wireless):
    img = canvas()
    floor_shadow(img, 320, 300, 130, 12)
    # metal connector
    m, d = new_mask()
    rounded(d, (178, 252, 252, 290), 3)
    solid(img, m, 252, 290, (190, 190, 198), (90, 90, 96), rim=0.9, depth=3, soft=2)
    for x in (196, 222):
        m, d = new_mask()
        d.rectangle(box(x, 262, x + 12, 270), fill=255)
        put(img, m, (30, 30, 34))
    # body
    m, d = new_mask()
    rounded(d, (246, 244, 460, 298), 18)
    solid(img, m, 244, 298, (66, 66, 72), (12, 12, 14), rim=0.6, depth=8, soft=5)
    # status led and grip ridges
    led, ld = new_mask()
    ld.ellipse(box(430, 266, 438, 274), fill=255)
    put(img, led.filter(ImageFilter.GaussianBlur(px(4))), (255, 255, 255), 0.35)
    put(img, led, (230, 230, 236), 0.9)
    for i in range(5):
        x = 360 + i * 9
        line(img, [(x, 254), (x, 288)], 1.4, (0, 0, 0), 0.5)
        line(img, [(x + 1.4, 254), (x + 1.4, 288)], 0.6, (140, 140, 148), 0.25)
    if wireless:
        for r in (16, 26):
            band = arc_band(300, 271, r + 1.4, r - 1.4, 300, 420)
            put(img, band, (190, 190, 198), 0.55)
    finish(img, name)


def speaker():
    img = canvas()
    floor_shadow(img, 320, 422, 120, 14)
    m, d = new_mask()
    rounded(d, (232, 62, 408, 412), 26)
    solid(img, m, 62, 412, (62, 62, 68), (12, 12, 14), rim=0.6, depth=12, soft=8)

    def driver(cx, cy, r):
        for rr, col in ((r, (6, 6, 7)), (r - 6, (40, 40, 44)), (r * 0.42, (70, 70, 76))):
            mm, dd = new_mask()
            dd.ellipse(box(cx - rr, cy - rr, cx + rr, cy + rr), fill=255)
            solid(img, mm, cy - rr, cy + rr, tuple(min(255, c + 16) for c in col), col, rim=0.4, depth=3, soft=3)

    driver(320, 148, 46)
    driver(320, 308, 72)
    finish(img, "speaker")


def camera():
    img = canvas()
    floor_shadow(img, 320, 400, 120, 14)
    # clip stand
    m, d = new_mask()
    d.polygon([(px(286), px(270)), (px(354), px(270)), (px(372), px(392)), (px(268), px(392))], fill=255)
    solid(img, m, 270, 392, (54, 54, 58), (14, 14, 16), rim=0.5, depth=6, soft=4)
    m, d = new_mask()
    rounded(d, (168, 168, 472, 280), 56)
    solid(img, m, 168, 280, (64, 64, 70), (12, 12, 14), rim=0.6, depth=12, soft=8)
    for rr, col, a in ((44, (4, 4, 5), 1), (34, (26, 26, 30), 1), (20, (10, 14, 22), 1)):
        mm, dd = new_mask()
        dd.ellipse(box(320 - rr, 224 - rr, 320 + rr, 224 + rr), fill=255)
        put(img, mm, col, a)
    ring, rd = new_mask()
    rd.ellipse(box(280, 184, 360, 264), outline=255, width=px(2))
    put(img, ring, (170, 170, 178), 0.5)
    glint, gd = new_mask()
    gd.ellipse(box(304, 206, 318, 216), fill=255)
    put(img, glint.filter(ImageFilter.GaussianBlur(px(2))), (255, 255, 255), 0.55)
    led, ld = new_mask()
    ld.ellipse(box(404, 220, 410, 226), fill=255)
    put(img, led, (200, 200, 206), 0.8)
    finish(img, "camera")


def bluetooth():
    img = canvas()
    floor_shadow(img, 320, 300, 90, 12)
    m, d = new_mask()
    rounded(d, (218, 252, 258, 288), 3)
    solid(img, m, 252, 288, (190, 190, 198), (90, 90, 96), rim=0.9, depth=3, soft=2)
    m, d = new_mask()
    rounded(d, (254, 240, 396, 300), 20)
    solid(img, m, 240, 300, (66, 66, 72), (12, 12, 14), rim=0.6, depth=8, soft=5)
    # rune
    line(img, [(318, 254), (346, 276), (330, 290), (330, 250), (346, 264), (318, 286)], 2.4, (200, 200, 208), 0.75)
    finish(img, "bluetooth")


headset()
mouse()
keyboard()
controller()
microphone()
dongle("receiver", True)
dongle("usb", False)
speaker()
camera()
bluetooth()
