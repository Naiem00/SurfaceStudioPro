"""Generates the Surface Studio Pro icon (app.ico + app.png). Requires Pillow."""
import math, sys
from PIL import Image, ImageDraw

def render(size):
    S = size * 4
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    # vertical navy gradient
    grad = Image.new("RGBA", (S, S))
    gp = grad.load()
    top, bot = (28, 46, 92), (9, 14, 30)
    for y in range(S):
        t = y / (S - 1)
        c = tuple(int(top[i] + (bot[i] - top[i]) * t) for i in range(3)) + (255,)
        for x in range(S):
            gp[x, y] = c
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=int(S * 0.22), fill=255)
    img.paste(grad, (0, 0), mask)
    d = ImageDraw.Draw(img)
    cx, cy, r = S / 2, S * 0.52, S * 0.33
    w = int(S * 0.075)
    # gauge arc (270 degrees)
    box = (cx - r, cy - r, cx + r, cy + r)
    d.arc(box, 135, 405, fill=(52, 70, 112, 255), width=w)
    d.arc(box, 135, 340, fill=(76, 141, 255, 255), width=w)
    # lightning bolt
    pts = [(0.54, 0.26), (0.38, 0.53), (0.49, 0.53), (0.44, 0.76), (0.63, 0.46), (0.52, 0.46), (0.58, 0.26)]
    d.polygon([(x * S, y * S) for x, y in pts], fill=(255, 255, 255, 255))
    return img.resize((size, size), Image.LANCZOS)

out = sys.argv[1] if len(sys.argv) > 1 else "."
sizes = [16, 24, 32, 48, 64, 128, 256]
imgs = [render(s) for s in sizes]
imgs[-1].save(f"{out}/app.png")
imgs[-1].save(f"{out}/app.ico", format="ICO", sizes=[(s, s) for s in sizes], append_images=imgs[:-1])
print("icon written")
