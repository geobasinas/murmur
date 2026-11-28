"""Regenerate Assets/murmur.ico and Assets/murmur-light.ico.

Run:  python app/Assets/make_icon.py
Writes multi-size ICOs (16-256). Pillow's own ICO writer collapses to a
single size, so the ICO container is assembled manually here.
"""
import io, struct
from PIL import Image, ImageDraw

SIZES = [16, 20, 24, 32, 48, 64, 128, 256]
DARK = ((10, 10, 10, 255), (255, 255, 255, 255))      # light theme: #0A0A0A tile
LIGHT = ((237, 237, 239, 255), (15, 15, 17, 255))    # dark theme: #EDEDEF tile

def draw(size, BG, FG, scale=8):
    s = size * scale
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, s - 1, s - 1], radius=s * 0.225, fill=BG)
    # waveform proportions match the in-app vector logo (4,8,11,7,4 of 11)
    heights = [h / 11 * 0.72 for h in (4, 8, 11, 7, 4)]
    # small tiles need thin bars with wide gaps or the bars blur together
    bw_f, gap_f = (0.075, 0.085) if size <= 24 else (0.082, 0.058)
    bw = s * bw_f
    gap = s * gap_f
    x = (s - (5 * bw + 4 * gap)) / 2
    cy = s / 2
    for h in heights:
        bh = s * h
        d.rounded_rectangle([x, cy - bh / 2, x + bw, cy + bh / 2],
                            radius=bw / 2, fill=FG)
        x += bw + gap
    return img.resize((size, size), Image.LANCZOS)

def write_ico(path, frames):
    blobs = []
    for im in frames:
        buf = io.BytesIO()
        im.save(buf, format="PNG")
        blobs.append((im.size[0], buf.getvalue()))
    out = io.BytesIO()
    out.write(struct.pack("<HHH", 0, 1, len(blobs)))
    offset = 6 + 16 * len(blobs)
    for size, data in blobs:
        b = 0 if size >= 256 else size  # 256 is stored as 0
        out.write(struct.pack("<BBBBHHII", b, b, 0, 0, 1, 32, len(data), offset))
        offset += len(data)
    for _, data in blobs:
        out.write(data)
    with open(path, "wb") as f:
        f.write(out.getvalue())

import os
out_dir = os.path.dirname(os.path.abspath(__file__))
for name, (bg, fg) in (("murmur", DARK), ("murmur-light", LIGHT)):
    write_ico(os.path.join(out_dir, f"{name}.ico"), [draw(s, bg, fg) for s in SIZES])
    print(f"wrote {name}.ico")
