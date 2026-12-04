# 把美術放進這裡（換皮不用改程式）

程式用 `Resources.Load("Art/<資料夾>/<檔名>")` 找圖。找不到就用程式畫的幾何佔位圖，
Console 每個 key 只提醒一次（`[Art] 使用替代美術：...`），所以**沒有美術也能玩**。

## 資料夾與檔名（照抄就對了）

```
Assets/Resources/Art/
├── Battle/      castle, outpost, soldier, soldier_heavy, flag_red, flag_blue,
│                ground_strip, sky_bg, fx_backfire, fx_hit, fx_muzzle,
│                proj_cannonball, proj_laser, hp_bar_frame, hp_bar_fill
├── Icons/       res_iron, res_gunpowder, res_mana,
│                wpn_sword, wpn_shield, wpn_rifle, wpn_cannon, wpn_potion, wpn_laser,
│                icon_gold, icon_bond, icon_shield, icon_blacklist, icon_suspicion,
│                icon_clock, icon_hammer, icon_tab_market, icon_tab_shop, icon_tab_bond,
│                icon_judge, icon_spy, icon_rumor
├── Ui/          ui_panel, ui_panel_soft, ui_btn, ui_btn_hover, ui_btn_disabled,
│                ui_btn_danger, ui_tab_on, ui_tab_off, ui_slot, ui_bar_bg, ui_bar_fill,
│                ui_check_on, ui_check_off, ui_badge_red, ui_banner_sealed, ui_help,
│                title_logo, leaderboard_bg
├── Portraits/   portrait_p1 ~ portrait_p4, portrait_unknown
├── Fonts/       font_ui.ttf        ← 打包前必須（Unity 內建字型沒有中文）
└── Audio/       sfx_craft, sfx_sell, sfx_backfire, sfx_click, sfx_error,
                 sfx_bid_open, sfx_bid_win, sfx_blacklist, sfx_phase, sfx_cannon,
                 sfx_win, sfx_lose, bgm_main
```

完整尺寸、畫風規則、AI 產圖提示詞 → 看 `Assets/Design/素材清單.md`。

## 三條規則

1. **陣營物件（城堡／士兵／據點／旗）畫成白色**，程式會染成紅／藍。
2. **同一個畫風**（粗描邊、平塗、光源左上 45°），不要混照片或 3D 渲染圖。
3. **檔名就是程式 key**（全小寫＋底線），大小寫要一致。

## 已經有真音檔了？音效是程式即時合成的，沒有檔案也能有聲音。
把 `sfx_*.ogg` 丟進 `Audio/` 就會優先使用你的檔案（同名覆蓋）。
