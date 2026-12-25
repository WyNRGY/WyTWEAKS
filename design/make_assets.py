"""Turns the Figma exports (icon.svg, wordmark.svg) into source/icon.ico, source/Logo.xaml and docs/logo.png."""
import re, sys
from pathlib import Path
from PIL import Image, ImageDraw

here = Path(__file__).parent
src = here.parent / "source"

def paths(svg):
    t = (here / svg).read_text(encoding="utf-8")
    return [(m[1], m[2], m[3]) for m in re.finditer(r'<path id="([^"]+)" d="([^"]+)" fill="([^"]+)"', t)]

def flatten(d, k):
    """SVG path (absolute M L H V C Z) to a list of points scaled by k."""
    out, cur = [], (0.0, 0.0)
    for cmd, args in re.findall(r"([MLHVCZ])([^MLHVCZ]*)", d):
        n = [float(x) for x in re.findall(r"-?\d*\.?\d+(?:e-?\d+)?", args)]
        if cmd in "ML":
            for i in range(0, len(n), 2): cur = (n[i], n[i + 1]); out.append(cur)
        elif cmd == "H": cur = (n[-1], cur[1]); out.append(cur)
        elif cmd == "V": cur = (cur[0], n[-1]); out.append(cur)
        elif cmd == "C":
            for i in range(0, len(n), 6):
                a, b, c, e = cur, (n[i], n[i+1]), (n[i+2], n[i+3]), (n[i+4], n[i+5])
                for s in range(1, 17):
                    u = s / 16; v = 1 - u
                    out.append(tuple(v**3*a[j] + 3*v*v*u*b[j] + 3*v*u*u*c[j] + u**3*e[j] for j in (0, 1)))
                cur = e
    return [(x * k, y * k) for x, y in out]

def icon(size):
    shapes = {n: d for n, d, _ in paths("icon.svg")}
    S = size * 8; k = S / 512
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    mask = Image.new("L", (S, S), 0); ImageDraw.Draw(mask).polygon(flatten(shapes["Plate"], k), fill=255)
    top, bottom = (0x2F, 0xA8, 0xFF), (0x1B, 0x4F, 0xE0)
    grad = Image.new("RGBA", (1, S))
    for y in range(S): grad.putpixel((0, y), tuple(round(a + (b - a) * y / S) for a, b in zip(top, bottom)) + (255,))
    img.paste(grad.resize((S, S)), (0, 0), mask)
    d = ImageDraw.Draw(img)
    if size > 24: d.polygon(flatten(shapes["Shadow"], k), fill=(0x0E, 0x2A, 0x73, 255))   # only mud at small sizes
    d.polygon(flatten(shapes["W"], k), fill=(0xFF, 0xE1, 0x1F, 255))
    return img.resize((size, size), Image.LANCZOS)

sizes = [256, 128, 64, 48, 40, 32, 24, 20, 16]
imgs = [icon(s) for s in sizes]
imgs[0].save(src / "icon.ico", sizes=[(s, s) for s in sizes], append_images=imgs[1:])

letters = [p for p in paths("wordmark.svg") if len(p[0].replace(" shadow", "").split("_")[0]) == 1]
assert len(letters) == 16, len(letters)
body = "".join(f'      <GeometryDrawing Brush="{f}" Geometry="{d}"/>\n' for _, d, f in letters)
(src / "Logo.xaml").write_text(
    '<DrawingImage xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">\n  <DrawingImage.Drawing>\n    <DrawingGroup>\n'
    + body + "    </DrawingGroup>\n  </DrawingImage.Drawing>\n</DrawingImage>\n", encoding="utf-8")

K = 4                      # the wordmark on its own blue panel, so it shows on light and dark pages
logo = Image.new("RGBA", (1100 * K // 2, 330 * K // 2), (0, 0, 0, 0))
draw = ImageDraw.Draw(logo)
draw.rounded_rectangle((0, 0, logo.width - 1, logo.height - 1), 36 * K // 2, fill=(0x16, 0x30, 0x7A, 255))
pts = [(flatten(d, K / 2), f) for _, d, f in letters]
xs = [x for p, _ in pts for x, _ in p]; ys = [y for p, _ in pts for _, y in p]
dx = (logo.width - max(xs) - min(xs)) / 2; dy = (logo.height - max(ys) - min(ys)) / 2
for p, f in pts:
    f = {"white": "#FFFFFF"}.get(f, f)
    draw.polygon([(x + dx, y + dy) for x, y in p], fill=f)
logo.resize((1100, 330), Image.LANCZOS).save(here.parent / "docs" / "logo.png")

if len(sys.argv) > 1:      # a contact sheet to look at
    sheet = Image.new("RGB", (760, 300), (200, 200, 205)); x = 12
    for i in imgs[:1] + imgs[2:]: sheet.paste(i, (x, 20), i); x += i.width + 14
    sheet.save(sys.argv[1])
print("ok", len(letters), "letter shapes")
