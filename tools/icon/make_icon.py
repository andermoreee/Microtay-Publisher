"""Draws the application icon (src/Microtay.App/Assets/microtay.ico, plus a 256 px PNG for docs).

A page with a folded corner, and the Hebrew letter Mem (the initial of מיקרוטיי) on it.
Font: Noto Sans Hebrew Bold (SIL Open Font License). Run: python3 tools/icon/make_icon.py
"""
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FONT = "/usr/share/fonts/truetype/noto/NotoSansHebrew-Bold.ttf"
BLUE, DARK, FOLD = (31, 94, 168, 255), (20, 62, 115, 255), (180, 205, 235, 255)


def draw(size):
    s = 4 * size  # draw large, then reduce: smooth edges
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    m = s * 0.06
    fold = s * 0.28
    # The page: a rounded square with the top-left corner folded (RTL: the fold is on the leading side).
    page = [(m + fold, m), (s - m, m), (s - m, s - m), (m, s - m), (m, m + fold)]
    d.polygon(page, fill=BLUE)
    d.polygon([(m, m + fold), (m + fold, m), (m + fold, m + fold)], fill=FOLD)
    d.line([(m, m + fold), (m + fold, m + fold), (m + fold, m)], fill=DARK, width=max(1, int(s * 0.015)))
    font = ImageFont.truetype(FONT, int(s * 0.62))
    box = d.textbbox((0, 0), "מ", font=font)
    w, h = box[2] - box[0], box[3] - box[1]
    d.text(((s - w) / 2 - box[0] + s * 0.06, (s - h) / 2 - box[1] + s * 0.06), "מ", font=font, fill=(255, 255, 255, 255))
    return img.resize((size, size), Image.LANCZOS)


big = draw(256)
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
big.save(os.path.join(ROOT, "src", "Microtay.App", "Assets", "microtay.ico"), sizes=[(n, n) for n in sizes],
         append_images=[draw(n) for n in sizes if n != 256])
big.save(os.path.join(ROOT, "src", "Microtay.App", "Assets", "microtay-256.png"))
print("written")
