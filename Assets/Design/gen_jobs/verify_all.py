# -*- coding: utf-8 -*-
"""Verify all 74 expected asset files: existence, size, alpha, whiteness for tintables."""
import os
from PIL import Image

BASE = r"D:\UnityGames\WarOfTheArmsDealers\Assets\Resources\Art"

EXPECT = {
 "Battle": {"castle":(512,512,1),"outpost":(256,256,1),"soldier":(96,96,1),"soldier_heavy":(96,96,1),
  "flag_red":(128,128,1),"flag_blue":(128,128,1),"ground_strip":(512,256,0),"sky_bg":(1920,1080,0),
  "hp_bar_frame":(256,32,1),"hp_bar_fill":(256,32,1),"fx_backfire":(256,256,1),"fx_hit":(128,128,1),
  "fx_muzzle":(96,96,1),"proj_cannonball":(64,64,1),"proj_laser":(256,64,1)},
 "Icons": {"res_iron":(64,64,1),"res_gunpowder":(64,64,1),"res_mana":(64,64,1),
  "wpn_sword":(128,128,1),"wpn_shield":(128,128,1),"wpn_rifle":(128,128,1),"wpn_cannon":(128,128,1),
  "wpn_potion":(128,128,1),"wpn_laser":(128,128,1),"icon_gold":(64,64,1),"icon_bond":(128,128,1),
  "icon_shield":(64,64,1),"icon_blacklist":(64,64,1),"icon_suspicion":(64,64,1),"icon_clock":(64,64,1),
  "icon_hammer":(64,64,1),"icon_tab_market":(64,64,1),"icon_tab_shop":(64,64,1),"icon_tab_bond":(64,64,1),
  "icon_judge":(64,64,1),"icon_spy":(64,64,1),"icon_rumor":(64,64,1)},
 "Ui": {"ui_panel":(96,96,1),"ui_panel_soft":(96,96,1),"ui_btn":(96,96,1),"ui_btn_hover":(96,96,1),
  "ui_btn_disabled":(96,96,1),"ui_btn_danger":(96,96,1),"ui_tab_on":(128,64,1),"ui_tab_off":(128,64,1),
  "ui_slot":(128,128,1),"ui_bar_bg":(96,32,1),"ui_bar_fill":(96,32,1),"ui_check_on":(64,64,1),
  "ui_check_off":(64,64,1),"ui_badge_red":(48,48,1),"ui_banner_sealed":(1024,192,1),"ui_help":(64,64,1),
  "title_logo":(1024,512,1),"leaderboard_bg":(1080,1440,0)},
 "Portraits": {"portrait_p1":(256,256,0),"portrait_p2":(256,256,0),"portrait_p3":(256,256,0),
  "portrait_p4":(256,256,0),"portrait_unknown":(256,256,0)},
}
AUDIO = ["sfx_craft","sfx_sell","sfx_backfire","sfx_click","sfx_error","sfx_bid_open","sfx_bid_win",
         "sfx_blacklist","sfx_phase","sfx_cannon","sfx_win","sfx_lose","bgm_main"]
WHITE = ["castle","outpost","soldier","soldier_heavy","flag_red","flag_blue","hp_bar_fill","ui_bar_fill"]

total, ok, bad = 0, 0, []
for folder, files in EXPECT.items():
    for name,(w,h,alpha) in files.items():
        total += 1
        p = os.path.join(BASE, folder, name + ".png")
        if not os.path.exists(p):
            bad.append(f"{folder}/{name} MISSING"); continue
        img = Image.open(p)
        if img.size != (w,h):
            bad.append(f"{folder}/{name} SIZE {img.size} != {(w,h)}"); continue
        if alpha and img.mode != "RGBA":
            bad.append(f"{folder}/{name} no alpha ({img.mode})"); continue
        if name in WHITE:
            g = img.convert("RGBA")
            px = [q for q in g.getdata() if q[3] > 200]
            if px:
                avg = sum((q[0]+q[1]+q[2])/3 for q in px) / len(px)
                if avg < 150:
                    bad.append(f"{folder}/{name} NOT WHITE avg={avg:.0f}"); continue
        ok += 1

total += 1  # font
if os.path.exists(os.path.join(BASE,"Fonts","font_ui.otf")) and os.path.getsize(os.path.join(BASE,"Fonts","font_ui.otf")) > 1_000_000:
    ok += 1
else:
    bad.append("Fonts/font_ui.otf MISSING/too small")

for a in AUDIO:
    total += 1
    p = os.path.join(BASE,"Audio",a+".wav")
    if os.path.exists(p) and os.path.getsize(p) > 1000:
        ok += 1
    else:
        bad.append(f"Audio/{a}.wav MISSING/too small")

print(f"VERIFY {ok}/{total}")
for b in bad: print("BAD:", b)
