# -*- coding: utf-8 -*-
"""Generate programmatic UI/battle art assets for WarOfTheArmsDealers."""
import math, os
from PIL import Image, ImageDraw, ImageFilter, ImageFont

BASE = r"D:\UnityGames\WarOfTheArmsDealers\Assets\Resources\Art"
FONT_PATH = os.path.join(BASE, "Fonts", "font_ui.otf")

def save(img, folder, name):
    p = os.path.join(BASE, folder, name + ".png")
    img.save(p)
    print("saved", p, img.size)

def rounded(size, radius, fill, outline=None, ow=3):
    img = Image.new("RGBA", size, (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([ow//2, ow//2, size[0]-1-ow//2, size[1]-1-ow//2],
                        radius=radius, fill=fill, outline=outline, width=ow if outline else 1)
    return img

# ---------- generic panels (9-slice, border 16, radius 16) ----------
def panel(name, body, edge, body_alpha=255):
    img = Image.new("RGBA", (96, 96), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([1, 1, 94, 94], radius=16, fill=body + (body_alpha,), outline=edge, width=2)
    # subtle top highlight line inside
    d.rounded_rectangle([4, 4, 91, 40], radius=13, fill=(255, 255, 255, 10))
    save(img, "Ui", name)

panel("ui_panel", (26, 28, 38), (212, 175, 95, 220), 235)          # dark panel, thin gold edge
panel("ui_panel_soft", (40, 44, 58), (160, 150, 130, 140), 160)    # softer, fainter

def button(name, top, bottom, edge, radius=16, size=(96, 96)):
    img = Image.new("RGBA", size, (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    h = size[1] - 4
    for y in range(h):
        t = y / max(1, h - 1)
        col = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3))
        d.line([(3, 2 + y), (size[0] - 4, 2 + y)], fill=col + (255,))
    mask = Image.new("L", size, 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle([2, 2, size[0]-3, size[1]-3], radius=radius, fill=255)
    img.putalpha(mask)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([2, 2, size[0]-3, size[1]-3], radius=radius, outline=edge, width=3)
    d.line([(10, 7), (size[0]-11, 7)], fill=(255, 255, 255, 90), width=2)  # top sheen
    save(img, "Ui", name)

button("ui_btn", (96, 102, 122), (58, 62, 78), (24, 26, 34))
button("ui_btn_hover", (128, 136, 160), (78, 84, 104), (240, 210, 120))
button("ui_btn_disabled", (88, 88, 92), (66, 66, 70), (50, 50, 54))
button("ui_btn_danger", (150, 52, 48), (96, 30, 30), (60, 14, 14))

def tab(name, on):
    size = (128, 64)
    img = Image.new("RGBA", size, (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    if on:
        body_top, body_bot, edge = (104, 110, 132), (70, 75, 94), (212, 175, 95)
    else:
        body_top, body_bot, edge = (48, 51, 64), (36, 38, 48), (20, 22, 28)
    for y in range(size[1] - 4):
        t = y / (size[1] - 5)
        col = tuple(int(body_top[i] + (body_bot[i] - body_top[i]) * t) for i in range(3))
        d.line([(2, 2 + y), (size[0] - 3, 2 + y)], fill=col + (255,))
    mask = Image.new("L", size, 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle([2, 2, size[0]-3, size[1]-3], radius=12, fill=255)
    img.putalpha(mask)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([2, 2, size[0]-3, size[1]-3], radius=12, outline=edge, width=3)
    if on:
        d.line([(12, 8), (size[0]-13, 8)], fill=(255, 240, 200, 110), width=2)
    save(img, "Ui", name)

tab("ui_tab_on", True)
tab("ui_tab_off", False)

# ---------- forge slot: recessed look ----------
img = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([2, 2, 125, 125], radius=14, fill=(30, 32, 42, 255), outline=(16, 17, 22, 255), width=3)
d.rounded_rectangle([10, 10, 117, 117], radius=10, fill=(22, 23, 30, 255))
d.line([(14, 12), (113, 12)], fill=(0, 0, 0, 160), width=3)          # inner top shadow
d.line([(12, 14), (12, 113)], fill=(0, 0, 0, 160), width=3)          # inner left shadow
d.line([(14, 115), (113, 115)], fill=(255, 255, 255, 36), width=2)   # inner bottom light
save(img, "Ui", "ui_slot")

# ---------- progress bars ----------
img = Image.new("RGBA", (96, 32), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([1, 1, 94, 30], radius=10, fill=(18, 19, 26, 255), outline=(8, 9, 12, 255), width=2)
d.rounded_rectangle([6, 6, 89, 25], radius=6, fill=(10, 11, 15, 255))
save(img, "Ui", "ui_bar_bg")

img = Image.new("RGBA", (96, 32), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([2, 4, 93, 27], radius=8, fill=(255, 255, 255, 255))
d.line([(8, 8), (87, 8)], fill=(0, 0, 0, 40), width=2)
save(img, "Ui", "ui_bar_fill")

# ---------- battle hp bar (256x32) ----------
img = Image.new("RGBA", (256, 32), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([1, 1, 254, 30], radius=10, fill=(24, 25, 33, 255), outline=(190, 160, 90, 255), width=3)
d.rounded_rectangle([8, 8, 247, 23], radius=5, fill=(12, 13, 18, 255))
save(img, "Battle", "hp_bar_frame")

img = Image.new("RGBA", (256, 32), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([6, 8, 249, 23], radius=5, fill=(255, 255, 255, 255))
d.line([(12, 11), (243, 11)], fill=(0, 0, 0, 30), width=2)
save(img, "Battle", "hp_bar_fill")

# ---------- checkboxes ----------
def checkbox(name, checked):
    img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    if checked:
        d.rounded_rectangle([4, 4, 59, 59], radius=10, fill=(120, 26, 26, 255), outline=(235, 80, 70, 255), width=3)
        # skull-ish mark: circle head + two eyes
        d.ellipse([20, 16, 44, 40], fill=(245, 240, 230, 255))
        d.rectangle([24, 36, 40, 44], fill=(245, 240, 230, 255))
        d.ellipse([25, 25, 30, 31], fill=(120, 26, 26, 255))
        d.ellipse([34, 25, 39, 31], fill=(120, 26, 26, 255))
    else:
        d.rounded_rectangle([4, 4, 59, 59], radius=10, fill=(40, 43, 55, 255), outline=(140, 145, 160, 255), width=3)
    save(img, "Ui", name)

checkbox("ui_check_on", True)
checkbox("ui_check_off", False)

# ---------- red badge dot ----------
img = Image.new("RGBA", (48, 48), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.ellipse([6, 6, 41, 41], fill=(228, 69, 59, 255), outline=(120, 20, 16, 255), width=3)
d.ellipse([14, 12, 26, 22], fill=(255, 150, 140, 200))
save(img, "Ui", "ui_badge_red")

# ---------- sealed-bid banner (1024x192, no text) ----------
w, h = 1024, 192
img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
for y in range(h - 16):
    t = y / (h - 17)
    col = tuple(int(a + (b - a) * t) for a, b in zip((64, 38, 34), (34, 22, 28)))
    d.line([(8, 8 + y), (w - 9, 8 + y)], fill=col + (242,))
mask = Image.new("L", (w, h), 0)
md = ImageDraw.Draw(mask)
md.rounded_rectangle([8, 8, w - 9, h - 9], radius=24, fill=255)
img.putalpha(mask)
d = ImageDraw.Draw(img)
d.rounded_rectangle([8, 8, w - 9, h - 9], radius=24, outline=(212, 175, 95, 255), width=5)
d.rounded_rectangle([20, 20, w - 21, h - 21], radius=16, outline=(212, 175, 95, 120), width=2)
# corner diamonds
for cx, cy in [(44, 44), (w - 44, 44), (44, h - 44), (w - 44, h - 44)]:
    d.polygon([(cx, cy - 10), (cx + 10, cy), (cx, cy + 10), (cx - 10, cy)], fill=(212, 175, 95, 220))
save(img, "Ui", "ui_banner_sealed")

# ---------- help button ----------
img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.ellipse([4, 4, 59, 59], fill=(64, 72, 96, 255), outline=(212, 175, 95, 255), width=3)
try:
    f = ImageFont.truetype("arialbd.ttf", 34)
except Exception:
    f = ImageFont.load_default()
d.text((32, 30), "?", font=f, fill=(240, 230, 200, 255), anchor="mm")
save(img, "Ui", "ui_help")

# ---------- leaderboard background (1080x1440, opaque, no text) ----------
w, h = 1080, 1440
img = Image.new("RGB", (w, h))
d = ImageDraw.Draw(img)
for y in range(h):
    t = y / (h - 1)
    col = tuple(int(a + (b - a) * t) for a, b in zip((40, 28, 22), (18, 14, 18)))
    d.line([(0, y), (w, y)], fill=col)
# ledger paper panel
d.rounded_rectangle([70, 90, w - 70, h - 90], radius=28, fill=(56, 42, 32), outline=(150, 120, 70), width=6)
d.rounded_rectangle([95, 115, w - 95, h - 115], radius=18, outline=(150, 120, 70), width=2)
# faint ledger lines
for y in range(200, h - 160, 90):
    d.line([(120, y), (w - 120, y)], fill=(90, 72, 52), width=2)
# gold coins pile at bottom
import random
random.seed(7)
for i in range(60):
    cx = random.randint(140, w - 140)
    cy = random.randint(h - 260, h - 140)
    r = random.randint(16, 30)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(196, 158, 66), outline=(120, 92, 30), width=3)
    d.ellipse([cx - r + 6, cy - r + 5, cx - r + 14, cy - r + 12], fill=(236, 204, 120))
# vault-ish arch glow at top
d.ellipse([w//2 - 190, 40, w//2 + 190, 330], fill=(74, 56, 36))
d.ellipse([w//2 - 160, 60, w//2 + 160, 310], fill=(46, 34, 24))
save(img, "Ui", "leaderboard_bg")

# ---------- title logo (with Chinese text) ----------
w, h = 1024, 512
img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
if os.path.exists(FONT_PATH):
    f_big = ImageFont.truetype(FONT_PATH, 120)
    f_sub = ImageFont.truetype(FONT_PATH, 92)
    title, sub = "黑心軍火商", "兩頭賺"
    for dx, dy, col in [(6, 8, (40, 8, 8, 255))]:
        d.text((w//2 + dx, 150 + dy), title, font=f_big, fill=col, anchor="mm", stroke_width=6, stroke_fill=(40, 8, 8, 255))
        d.text((w//2 + dx, 330 + dy), sub, font=f_sub, fill=col, anchor="mm", stroke_width=5, stroke_fill=(40, 8, 8, 255))
    d.text((w//2, 150), title, font=f_big, fill=(226, 69, 59, 255), anchor="mm", stroke_width=6, stroke_fill=(90, 16, 12, 255))
    d.text((w//2, 330), sub, font=f_sub, fill=(232, 190, 90, 255), anchor="mm", stroke_width=5, stroke_fill=(110, 70, 20, 255))
    # little bomb decoration
    d.ellipse([80, 60, 170, 150], fill=(40, 42, 52, 255), outline=(16, 16, 20, 255), width=4)
    d.line([(150, 70), (185, 40)], fill=(120, 90, 50, 255), width=6)
    d.ellipse([180, 26, 206, 52], fill=(255, 180, 60, 255))
    # coin decoration
    d.ellipse([w - 180, h - 170, w - 90, h - 80], fill=(216, 176, 70, 255), outline=(120, 92, 30, 255), width=5)
else:
    print("FONT MISSING - title_logo skipped")
save(img, "Ui", "title_logo")

print("PIL_ASSETS_DONE")
