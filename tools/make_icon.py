# Generates the ELARA logo (png + multi-size ico).
# usage: python tools/make_icon.py
from pathlib import Path
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parent.parent / "src" / "Elara" / "Assets"
OUT.mkdir(parents=True, exist_ok=True)


def draw(size: int) -> Image.Image:
    s = size * 4  # supersample
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    r = s * 0.22
    d.rounded_rectangle([0, 0, s - 1, s - 1], radius=r, fill=(12, 12, 14, 255))
    # outer ring
    pad = s * 0.2
    w = max(2, int(s * 0.07))
    d.ellipse([pad, pad, s - pad, s - pad], outline=(244, 244, 245, 255), width=w)
    # orbiting dot
    dot = s * 0.085
    cx, cy = s * 0.69, s * 0.31
    d.ellipse([cx - dot, cy - dot, cx + dot, cy + dot], fill=(244, 244, 245, 255))
    # core
    core = s * 0.075
    d.ellipse([s / 2 - core, s / 2 - core, s / 2 + core, s / 2 + core], fill=(244, 244, 245, 255))
    return img.resize((size, size), Image.LANCZOS)


big = draw(512)
big.save(OUT / "logo.png")
big.save(OUT / "elara.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("ok", OUT)
