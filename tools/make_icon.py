# Делает иконки Veylune из исходной картинки логотипа (тёмный фон + фиолетовая нота).
#   python tools/make_icon.py <logo.jpg>
# Результат: src/Veylune/Assets/app.ico (иконка с тёмной подложкой), logo.png (логотип на прозрачном фоне)
import sys, os
from PIL import Image, ImageDraw, ImageFilter

src = Image.open(sys.argv[1]).convert("RGB")
w, h = src.size
bg = src.getpixel((5, 5))
px = src.load()
# Маска логотипа: пиксели, заметно отличающиеся от фона
mask = Image.new("L", (w, h), 0)
mp = mask.load()
for y in range(h):
    for x in range(w):
        r, g, b = px[x, y]
        d = abs(r - bg[0]) + abs(g - bg[1]) + abs(b - bg[2])
        mp[x, y] = max(0, min(255, int((d - 30) * 3)))
bbox = mask.point(lambda v: 255 if v > 128 else 0).getbbox()
print("bg", bg, "bbox", bbox)
x0, y0, x1, y1 = bbox
logo_rgb = src.crop(bbox)
logo_a = mask.crop(bbox)
# Цвет логотипа восстанавливаем «без фона», чтобы края не были тёмными
logo = Image.new("RGBA", logo_rgb.size)
lp = logo.load(); rp = logo_rgb.load(); ap = logo_a.load()
for y in range(logo.size[1]):
    for x in range(logo.size[0]):
        a = ap[x, y]
        r, g, b = rp[x, y]
        if a > 0:
            f = a / 255.0
            r = int(max(0, min(255, (r - bg[0] * (1 - f)) / f)))
            g = int(max(0, min(255, (g - bg[1] * (1 - f)) / f)))
            b = int(max(0, min(255, (b - bg[2] * (1 - f)) / f)))
        lp[x, y] = (r, g, b, a)

out = os.path.join(os.path.dirname(__file__), "..", "src", "Veylune", "Assets")
os.makedirs(out, exist_ok=True)

def square(img, size, pad):
    s = size - 2 * pad
    lw, lh = img.size
    k = s / max(lw, lh)
    im = img.resize((max(1, int(lw * k)), max(1, int(lh * k))), Image.LANCZOS)
    c = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    c.paste(im, ((size - im.size[0]) // 2, (size - im.size[1]) // 2), im)
    return c

square(logo, 512, 24).save(os.path.join(out, "logo.png"))

def app_icon(size):
    big = size * 4
    base = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    m = Image.new("L", (big, big), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, big - 1, big - 1], radius=int(big * 0.23), fill=255)
    fill = Image.new("RGBA", (big, big), (bg[0], bg[1], bg[2], 255))
    # лёгкое фиолетовое свечение в центре
    glow = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse([big * 0.2, big * 0.2, big * 0.8, big * 0.8], fill=(124, 77, 255, 70))
    glow = glow.filter(ImageFilter.GaussianBlur(big * 0.12))
    fill = Image.alpha_composite(fill, glow)
    base.paste(fill, (0, 0), m)
    lg = square(logo, big, int(big * 0.17))
    base = Image.alpha_composite(base, lg)
    return base.resize((size, size), Image.LANCZOS)

icon256 = app_icon(256)
icon256.save(os.path.join(out, "app.png"))
icon256.save(os.path.join(out, "app.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("ok")
