from PIL import Image, ImageDraw

SIZES = [16, 20, 24, 32, 48, 64, 256]
SCALE = 4
DARK = ((10, 10, 10, 255), (255, 255, 255, 255))      # light theme: #0A0A0A tile
LIGHT = ((237, 237, 239, 255), (15, 15, 17, 255))    # dark theme: #EDEDEF tile

def draw(size, BG, FG):
    s = size * SCALE
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    r = s * 0.22
    d.rounded_rectangle([0, 0, s - 1, s - 1], radius=r, fill=BG)
    # 5 vertical rounded bars, varying height (sound wave)
    heights = [0.30, 0.55, 0.80, 0.50, 0.34]
    bw = s * 0.075                 # bar width
    gap = s * 0.06
    total = 5 * bw + 4 * gap
    x = (s - total) / 2
    cy = s / 2
    for h in heights:
        bh = s * h
        d.rounded_rectangle([x, cy - bh / 2, x + bw, cy + bh / 2],
                            radius=bw / 2, fill=FG)
        x += bw + gap
    return img.resize((size, size), Image.LANCZOS)

for name, (bg, fg) in (("murmur", DARK), ("murmur-light", LIGHT)):
    frames = [draw(s, bg, fg) for s in SIZES]
    frames[0].save(f"Assets/{name}.ico", sizes=[(s, s) for s in SIZES],
                   append_images=frames[1:])
    print(f"wrote Assets/{name}.ico")
