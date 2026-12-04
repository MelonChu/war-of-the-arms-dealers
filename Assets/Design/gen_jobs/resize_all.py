# -*- coding: utf-8 -*-
"""Resize generated PNGs to spec sizes and copy into Resources/Art."""
import os
from PIL import Image

GEN = r"D:\UnityGames\WarOfTheArmsDealers\Assets\Design\gen_jobs\gen"
BASE = r"D:\UnityGames\WarOfTheArmsDealers\Assets\Resources\Art"

# name -> (folder, w, h)
SPEC = {
    "castle": ("Battle", 512, 512), "outpost": ("Battle", 256, 256),
    "soldier": ("Battle", 96, 96), "soldier_heavy": ("Battle", 96, 96),
    "flag_red": ("Battle", 128, 128), "flag_blue": ("Battle", 128, 128),
    "ground_strip": ("Battle", 512, 256), "sky_bg": ("Battle", 1920, 1080),
    "fx_backfire": ("Battle", 256, 256), "fx_hit": ("Battle", 128, 128),
    "fx_muzzle": ("Battle", 96, 96), "proj_cannonball": ("Battle", 64, 64),
    "proj_laser": ("Battle", 256, 64),
    "res_iron": ("Icons", 64, 64), "res_gunpowder": ("Icons", 64, 64), "res_mana": ("Icons", 64, 64),
    "wpn_sword": ("Icons", 128, 128), "wpn_shield": ("Icons", 128, 128),
    "wpn_rifle": ("Icons", 128, 128), "wpn_cannon": ("Icons", 128, 128),
    "wpn_potion": ("Icons", 128, 128), "wpn_laser": ("Icons", 128, 128),
    "icon_gold": ("Icons", 64, 64), "icon_bond": ("Icons", 128, 128),
    "icon_shield": ("Icons", 64, 64), "icon_blacklist": ("Icons", 64, 64),
    "icon_suspicion": ("Icons", 64, 64), "icon_clock": ("Icons", 64, 64),
    "icon_hammer": ("Icons", 64, 64), "icon_tab_market": ("Icons", 64, 64),
    "icon_tab_shop": ("Icons", 64, 64), "icon_tab_bond": ("Icons", 64, 64),
    "icon_judge": ("Icons", 64, 64), "icon_spy": ("Icons", 64, 64), "icon_rumor": ("Icons", 64, 64),
    "portrait_p1": ("Portraits", 256, 256), "portrait_p2": ("Portraits", 256, 256),
    "portrait_p3": ("Portraits", 256, 256), "portrait_p4": ("Portraits", 256, 256),
    "portrait_unknown": ("Portraits", 256, 256),
}

missing, done = [], 0
for name, (folder, w, h) in SPEC.items():
    src = os.path.join(GEN, name + ".png")
    if not os.path.exists(src):
        # extension may have been corrected by downloader
        alt = None
        for ext in (".jpg", ".jpeg", ".webp"):
            if os.path.exists(os.path.join(GEN, name + ext)):
                alt = os.path.join(GEN, name + ext); break
        if alt: src = alt
        else:
            missing.append(name); continue
    img = Image.open(src)
    if folder == "Portraits" or name in ("sky_bg", "ground_strip"):
        img = img.convert("RGB")
    else:
        img = img.convert("RGBA")
    img = img.resize((w, h), Image.LANCZOS)
    out = os.path.join(BASE, folder, name + ".png")
    img.save(out)
    done += 1
    print("ok", folder + "/" + name, img.size)

print("DONE", done, "MISSING", missing)
