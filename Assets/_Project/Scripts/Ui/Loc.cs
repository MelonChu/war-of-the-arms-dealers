// 極簡雙語（繁中 / English）。家人中有一位只懂英文，一鍵切換是硬需求。
using System.Collections.Generic;

namespace Profiteer
{
    public static class Loc
    {
        public static int Lang; // 0 = 繁中, 1 = English

        public static bool En { get { return Lang == 1; } }
        public static void Toggle() { Lang = 1 - Lang; }

        private static readonly Dictionary<string, string[]> T = new Dictionary<string, string[]>
        {
            // ---- 通用 ----
            { "game_title",       new[]{"黑心軍火商：兩頭賺", "Profiteer: Double-Dealing"} },
            { "ok",               new[]{"確定", "OK"} },
            { "cancel",           new[]{"取消", "Cancel"} },
            { "close",            new[]{"關閉", "Close"} },
            { "back",             new[]{"返回", "Back"} },
            { "lang",             new[]{"English", "中文"} },
            { "menu",             new[]{"選單", "Menu"} },
            { "quit",             new[]{"離開遊戲", "Quit"} },

            // ---- 大廳 ----
            { "lobby",            new[]{"大廳", "Lobby"} },
            { "your_name",        new[]{"你的名字", "Your name"} },
            { "host",             new[]{"開房間（當主機）", "Host a room"} },
            { "join",             new[]{"加入房間", "Join a room"} },
            { "ip_hint",          new[]{"主機 IP（同一個 WiFi 才可以）", "Host IP (same Wi-Fi only)"} },
            { "connecting",       new[]{"連線中…", "Connecting…"} },
            { "connect_failed",   new[]{"連不上，請確認 IP 與同一個 WiFi", "Cannot connect. Check IP and Wi-Fi."} },
            { "players_in_room",  new[]{"房間內玩家", "Players in room"} },
            { "start_match",      new[]{"開始戰爭", "Start the war"} },
            { "waiting_host",     new[]{"等房主開始…", "Waiting for host…"} },
            { "you_are_host",     new[]{"你是房主（其他人連你的 IP）", "You are the host (others join your IP)"} },
            { "your_ip",          new[]{"你的 IP：", "Your IP: "} },
            { "solo_hint",        new[]{"一個人也可以先按開始練習", "You can start alone to practise"} },
            { "practice",         new[]{"單人練習", "Solo practice"} },
            { "player",           new[]{"玩家", "Player"} },
            { "disconnected",     new[]{"已離線", "Offline"} },
            { "tap_to_type",      new[]{"點這裡打名字", "Tap to type a name"} },
            { "name_hint",        new[]{"不想打字？點下面其中一個就好（手機打不出字時也用這個）", "Don't want to type? Just tap one below (also works when the keyboard won't open)"} },
            { "name_shuffle",     new[]{"換一批名字", "Shuffle names"} },
            { "editing",          new[]{"編輯中", "Editing"} },
            { "done",             new[]{"完成", "Done"} },
            { "no_keyboard",      new[]{"這台裝置叫不出鍵盤，請點下面的名字", "No keyboard on this device — tap a name below"} },

            // ---- 頁籤 ----
            { "tab_mat",          new[]{"原料", "Materials"} },
            { "tab_craft",        new[]{"工坊", "Workshop"} },
            { "tab_sell",         new[]{"賣單", "Sales"} },
            { "tab_bond",         new[]{"債券", "Bonds"} },

            // ---- 原料 ----
            { "mat_iron",         new[]{"鐵礦", "Iron"} },
            { "mat_powder",       new[]{"火藥", "Gunpowder"} },
            { "mat_mana",         new[]{"魔力水晶", "Mana Crystal"} },
            { "stock",            new[]{"庫存", "Stock"} },
            { "price",            new[]{"價格", "Price"} },
            { "buy",              new[]{"買", "Buy"} },
            { "buy_max",          new[]{"買到沒錢", "Buy max"} },
            { "your_stock",       new[]{"你有", "You have"} },

            // ---- 工坊 ----
            { "craft",            new[]{"鍛造", "Craft"} },
            { "crafting",         new[]{"鍛造中", "Crafting"} },
            { "slots",            new[]{"鍛造槽", "Slots"} },
            { "need",             new[]{"需要", "Needs"} },
            { "counterfeit",      new[]{"偷工減料（假貨）", "Cut corners (fake)"} },
            { "counterfeit_hint", new[]{"原料減半、速度快 40%，但上陣有 65% 炸膛", "Half materials, 40% faster, but 65% backfire in battle"} },
            { "locked_phase",     new[]{"第 %1 階段解鎖", "Unlocks in phase %1"} },
            { "unlock_slots",     new[]{"累計交易 %1G 解鎖第 3 槽、%2G 解鎖第 4 槽", "Trade %1G to unlock slot 3, %2G for slot 4"} },

            // ---- 賣單 ----
            { "warehouse",        new[]{"倉庫", "Warehouse"} },
            { "list_order",       new[]{"掛單賣出", "List for sale"} },
            { "my_orders",        new[]{"我的掛單", "My listings"} },
            { "cancel_order",     new[]{"撤單", "Cancel"} },
            { "sell_to_red",      new[]{"賣給紅國", "Sell to Red"} },
            { "sell_to_blue",     new[]{"賣給藍國", "Sell to Blue"} },
            { "ceiling",          new[]{"他們願付到 %1G", "They pay up to %1G"} },
            { "buy_power",        new[]{"購買力", "Buying power"} },
            { "power_high",       new[]{"很有錢", "Rich"} },
            { "power_mid",        new[]{"普通", "Normal"} },
            { "power_low",        new[]{"快沒錢", "Broke"} },
            { "blacklisted",      new[]{"黑名單 %1 秒", "Blacklisted %1s"} },
            { "no_items",         new[]{"倉庫空的，先去工坊做點東西", "Warehouse empty — craft something"} },
            { "market_board",     new[]{"公開採購板（大家都在賣什麼）", "Public board (what others are selling)"} },
            { "market_board_empty", new[]{"目前沒有別人的掛單", "No listings from others yet"} },
            { "too_many_orders",  new[]{"掛單已滿（最多 6 張）", "Listing cap reached (6)"} },
            { "sealed_title",     new[]{"限時暗標急單！", "Sealed-bid rush order!"} },
            { "sealed_desc",      new[]{"%1 急需 %2 件%3，最高底價 %4G，剩 %5 秒", "%1 needs %2× %3, cap %4G, %5s left"} },
            { "sealed_bid",       new[]{"出價", "Bid"} },
            { "sealed_submitted", new[]{"已投標（等開標）", "Bid submitted"} },
            { "sealed_none",      new[]{"流標", "No valid bid"} },

            // ---- 債券 ----
            { "bond_red",         new[]{"紅國債券", "Red bonds"} },
            { "bond_blue",        new[]{"藍國債券", "Blue bonds"} },
            { "bond_payout",      new[]{"勝方每張兌現 %1G；停戰則全部歸零", "Winners pay %1G each; all void on ceasefire"} },
            { "hold",             new[]{"持有", "Holding"} },
            { "cap",              new[]{"上限", "Cap"} },
            { "cap_hint",         new[]{"賣給該國越多軍火，上限越高", "Sell more to that side to raise the cap"} },
            { "bond_locked",      new[]{"要賣過軍火才能買", "Sell weapons first"} },

            // ---- 黑市技能 ----
            { "skills",           new[]{"黑市暗算", "Black market"} },
            { "skill_inspector",  new[]{"收買檢驗官 %1G", "Bribe inspector %1G"} },
            { "skill_spy",        new[]{"商業間諜 %1G", "Corporate spy %1G"} },
            { "skill_rumor",      new[]{"散播謠言 %1G", "Spread rumor %1G"} },
            { "skill_cd",         new[]{"冷卻 %1 秒", "Cooldown %1s"} },
            { "pick_target",      new[]{"選一個目標", "Pick a target"} },
            { "spy_result",       new[]{"間諜回報：%1 持有 紅 %2 張 / 藍 %3 張", "Spy report: %1 holds Red %2 / Blue %3"} },
            { "shielded",         new[]{"他有警覺護盾", "Target has a shield"} },
            { "inspector_hit",    new[]{"抓到假貨！沒收訂單並列黑名單", "Fake found! Order seized, seller blacklisted"} },
            { "inspector_miss",   new[]{"是正品，你被罰 %1G", "Genuine goods — you are fined %1G"} },
            { "rumor_active",     new[]{"謠言中：%1 的債券顯示價下跌", "Rumor active: %1 bond price is fake-low"} },

            // ---- 戰場 ----
            { "phase1",           new[]{"I 冷兵器期", "I Cold weapons"} },
            { "phase2",           new[]{"II 火藥攻城期", "II Gunpowder siege"} },
            { "phase3",           new[]{"III 禁忌武器期", "III Forbidden weapons"} },
            { "red",              new[]{"紅國", "Red"} },
            { "blue",             new[]{"藍國", "Blue"} },
            { "red_castle",       new[]{"紅國主城", "Red castle"} },
            { "blue_castle",      new[]{"藍國主城", "Blue castle"} },
            { "ceasefire",        new[]{"和平條約倒數", "Ceasefire in"} },
            { "sprint",           new[]{"全面總攻！", "TOTAL WAR!"} },
            { "backfire_fx",      new[]{"炸膛！", "BACKFIRE!"} },
            { "arsenal",          new[]{"軍備", "Arsenal"} },

            // ---- v2.4 當期急需 ----
            { "urgent_prefix",    new[]{"急需", "Need"} },
            { "urgent_tag_0",     new[]{"推線", "Push"} },
            { "urgent_tag_1",     new[]{"守城", "Defend"} },
            { "urgent_tag_2",     new[]{"破城", "Siege"} },
            { "urgent_tag_3",     new[]{"破盾", "Anti-Shield"} },
            { "urgent_tag_4",     new[]{"反重火", "Anti-Heavy"} },
            { "urgent_tag_5",     new[]{"克突擊", "Anti-Rush"} },
            { "badge_red_urgent", new[]{"紅急", "RED!"} },
            { "badge_blue_urgent",new[]{"藍急", "BLU!"} },
            { "badge_both_urgent",new[]{"雙急", "BOTH!"} },
            { "urgent_toast",     new[]{"%1 急需：%2（%3）", "%1 needs %2 (%3)"} },
            { "urgent_hint",      new[]{"點急需徽章可以直接跳到工坊", "Tap an urgent badge to jump to the workshop"} },

            // ---- 提示 / 錯誤 ----
            { "not_enough_cash",  new[]{"現金不足", "Not enough cash"} },
            { "not_enough_mat",   new[]{"原料不足", "Not enough materials"} },
            { "no_free_slot",     new[]{"鍛造槽滿了", "All slots busy"} },
            { "sold_out",         new[]{"賣光了", "Sold out"} },
            { "match_over",       new[]{"這一局結束了", "Match over"} },
            { "relief",           new[]{"窮途救濟 +%1G", "Relief +%1G"} },
            { "craft_done",       new[]{"做好了一件%1", "Finished a %1"} },
            { "sold_one",         new[]{"賣出 %1 → +%2G", "Sold %1 → +%2G"} },
            { "exposed",          new[]{"你被 %1 國列入黑名單 45 秒（另一國也起疑了）", "Blacklisted by %1 for 45s (the other side heard too)"} },
            { "final_sprint",     new[]{"最後 120 秒：庫存不計分，快出清！", "Final 120s: inventory is worthless — dump it!"} },
            { "inventory_no_score", new[]{"庫存不計分", "Inventory not scored"} },
            { "help",             new[]{"說明", "Help"} },
            { "help_body",
              new[]{"① 買原料 ② 鍛造成軍火 ③ 掛單賣給紅國或藍國。\n賣得多，戰線就往那邊推；押對勝方的債券會大賺。\n勾「偷工減料」可以半價做出假貨，但上陣 65% 炸膛、被抓到會被黑名單。\n開局每人私下有 3 張任務卡（點自己的頭像看進度），達成就在結算時換成現金——別人看不到你的卡。",
                    "① Buy materials ② Craft weapons ③ List them to Red or Blue.\nSelling pushes the frontline. Winning-side bonds pay big.\n\"Cut corners\" halves cost but 65% backfire, and getting caught gets you blacklisted.\nYou also get 3 secret mission cards each match (tap your own portrait). Finish them for bonus cash at the end — nobody else can see them."} },

            // ---- 結算 ----
            { "result",           new[]{"結算", "Results"} },
            { "rank",             new[]{"名次", "Rank"} },
            { "wealth",           new[]{"總資產", "Wealth"} },
            { "winner_castle",    new[]{"%1 攻破了對方主城！", "%1 broke through!"} },
            { "winner_timeout",   new[]{"停戰：所有債券作廢，只看現金", "Ceasefire: all bonds void, cash only"} },
            { "play_again",       new[]{"再來一局", "Play again"} },
            { "you_win",          new[]{"你是第一！", "You win!"} },
            { "surrender",        new[]{"投降", "Surrender"} },
            { "wealth_formula",   new[]{"現金 + 勝方債券 × %1 ＋ 任務獎金", "Cash + winning bonds × %1 + mission bonus"} },
            { "res_cash",         new[]{"%1（現金）", "%1 (cash)"} },
            { "res_bonds",        new[]{"%1（債券×%2）", "%1 (bonds×%2)"} },
            { "res_bonds_none",   new[]{"0（債券）", "0 (bonds)"} },
            { "res_bonds_void",   new[]{"0（債券作廢）", "0 (bonds void)"} },
            { "res_total",        new[]{"合計 %1", "Total %1"} },

            // ---- v2.5 戰爭市場（規格 v2.5_WarMarket.md §8.5）----
            { "tab_war",          new[]{"戰局", "War"} },
            { "war_pick",         new[]{"對哪一國出手", "Pick a nation"} },
            { "war_no_status",    new[]{"（目前沒有狀態）", "(no active status)"} },
            { "fund_title",       new[]{"注資（匿名）", "Fund (anonymous)"} },
            { "wsab_title",       new[]{"破壞", "Sabotage"} },
            { "fund_morale",      new[]{"軍餉", "Morale"} },
            { "fund_morale_eff",  new[]{"全兵戰力 +10%，60 秒", "all troops +10% for 60s"} },
            { "fund_fortify",     new[]{"城防", "Fortify"} },
            { "fund_fortify_eff", new[]{"主城 +8% 血、每波再回 1.5%", "castle +8% HP, +1.5% per wave"} },
            { "fund_levy",        new[]{"徵兵令", "Levy"} },
            { "fund_levy_eff",    new[]{"每波多 1 兵（吃該國庫存）", "+1 soldier/wave (eats their stock)"} },
            { "wsab_cut",         new[]{"斷糧道", "Cut supply"} },
            { "wsab_cut_eff",     new[]{"該國預算 −40%，45 秒", "their budget -40% for 45s"} },
            { "wsab_raid",        new[]{"炸軍械庫", "Raid arsenal"} },
            { "wsab_raid_eff",    new[]{"燒掉該國 3 件庫存", "destroy 3 items of their stock"} },
            { "wsab_guard",       new[]{"賄賂守將", "Bribe guard"} },
            { "wsab_guard_eff",   new[]{"該國據點加成失效，30 秒", "their outposts useless for 30s"} },
            { "war_active",       new[]{"生效中 %1s", "active %1s"} },
            { "war_target",       new[]{"→ %1", "on %1"} },
            { "skill_cd_sec",     new[]{"冷卻 %1s", "cooldown %1s"} },
            { "excl_auction",     new[]{"拍賣中：剩 %1s", "Auction: %1s left"} },
            { "excl_floor",       new[]{"底價 %1G", "floor %1G"} },
            { "excl_title",       new[]{"獨家供應權拍賣", "Exclusive supply auction"} },
            { "excl_bid_btn",     new[]{"出價 %1G", "Bid %1G"} },
            { "excl_mine",        new[]{"你已出價 %1G", "you bid %1G"} },
            { "excl_own",         new[]{"你包下了", "you own it"} },
            { "excl_by",          new[]{"%1 包下 %2s", "%1 owns it %2s"} },
            { "excl_locked",      new[]{"該國已被別人包下", "That nation is locked by someone else"} },
            { "war_excl_locked_btn", new[]{"%1 包下 %2 秒", "%1 owns it %2s"} },
            { "excl_no_auction",  new[]{"現在沒有拍賣", "No auction running"} },
            { "excl_too_low",     new[]{"出價低於底價", "Bid below the floor price"} },
            { "excl_already",     new[]{"你已經出過價", "You already bid"} },
            { "excl_open_toast",  new[]{"獨家供應權開拍！底價 %1G", "Exclusive rights up for bid! Floor %1G"} },
            { "excl_win_toast",   new[]{"%1 被 玩家%2 以 %3G 包下", "%1 locked by player %2 for %3G"} },
            { "excl_void_toast",  new[]{"%1 的獨家權流標", "No bids for %1"} },
            { "excl_expired",     new[]{"%1 的獨家權結束了", "%1 exclusive ended"} },
            { "fund_toast",       new[]{"%1 收到軍費：%2", "%1 got funding: %2"} },
            { "wsab_toast",       new[]{"%1 遭到破壞：%2", "%1 was hit: %2"} },
            { "war_too_late",     new[]{"太晚了（最後 30 秒不能再干預）", "Too late (no meddling in the last 30s)"} },
            { "war_off",          new[]{"這個功能沒開", "This feature is off"} },
            { "wsab_no_arsenal",  new[]{"該國軍備庫是空的", "Their arsenal is empty"} },

            // ---- 電腦商人（AI 補位）----
            { "ai_tag",           new[]{"電腦", "AI "} },
            { "ai_row",           new[]{"電腦商人 %1 位", "%1 computer dealers"} },
            { "ai_row_none",      new[]{"沒有電腦商人（一個人也可以先按開始練習）", "No computer dealers (you can still practise alone)"} },
            { "ai_level",         new[]{"難度：%1", "Level: %1"} },
            { "ai_easy",          new[]{"新手", "Easy"} },
            { "ai_normal",        new[]{"一般", "Normal"} },
            { "ai_hard",          new[]{"困難", "Hard"} },
            { "ai_champion",      new[]{"冠軍", "Champion"} },
            { "ai_full",          new[]{"房間滿了", "Room is full"} },
            { "ai_added",         new[]{"加入電腦商人", "Computer dealer joined"} },
            { "ai_removed",       new[]{"移除電腦商人", "Computer dealer removed"} },

            // ================= v2.7 隱藏個人任務 =================
            { "ms_panel",         new[]{"我的任務", "My Missions"} },
            { "ms_hint",          new[]{"別人看不到你的任務", "Nobody else can see these"} },
            { "ms_progress",      new[]{"進度", "Progress"} },
            { "ms_locked_tag",    new[]{"已達成", "Locked in"} },
            { "ms_gamble_tag",    new[]{"看最後結果", "Decided at the end"} },
            { "ms_bonus",         new[]{"任務獎金", "Mission bonus"} },
            { "ms_none",          new[]{"這一局沒有任務", "No missions this match"} },
            { "ms_reveal",        new[]{"任務揭露", "Missions revealed"} },
            { "ms_got",           new[]{"達成", "Done"} },
            { "ms_miss",          new[]{"沒達成", "Missed"} },
            { "ms_card_pips",     new[]{"任務", "Missions"} },
            { "res_trade",        new[]{"交易", "Trade"} },
            { "res_mission",      new[]{"任務", "Mission"} },
            { "res_grand",        new[]{"總額", "Total"} },

            // ---- 33 張卡的名稱 ----
            { "ms_open",          new[]{"開張", "Opening Sale"} },
            { "ms_urgent",        new[]{"眼明手快", "Quick Eye"} },
            { "ms_openrush",      new[]{"開局衝刺", "Opening Rush"} },
            { "ms_bigone",        new[]{"一筆大的", "One Big Sale"} },
            { "ms_final",         new[]{"終局衝刺", "Final Rush"} },
            { "ms_tryboth",       new[]{"兩邊都試過", "Try Both"} },
            { "ms_craft",         new[]{"勤勞工", "Hard Worker"} },
            { "ms_stock",         new[]{"壓貨", "Stockpile"} },
            { "ms_alleach",       new[]{"各來一件", "One of Each"} },
            { "ms_nodisc",        new[]{"不打折", "No Discount"} },
            { "ms_midgame",       new[]{"中場", "Mid Game"} },
            { "ms_target",        new[]{"指定一國", "Chosen Faction"} },
            { "ms_prophet",       new[]{"預言家", "Prophet"} },
            { "ms_sealed2",       new[]{"暗標高手", "Sealed Ace"} },
            { "ms_blackheart",    new[]{"黑心商人", "Black Heart"} },
            { "ms_betright",      new[]{"押對邊", "Right Bet"} },
            { "ms_topsupply",     new[]{"最大供應商", "Top Supplier"} },
            { "ms_presprint",     new[]{"總攻前爆量", "Pre-Sprint Surge"} },
            { "ms_cheap",         new[]{"薄利多銷", "Volume Play"} },
            { "ms_bottom",        new[]{"抄底", "Buy the Dip"} },
            { "ms_intervene",     new[]{"干預者", "Interventionist"} },
            { "ms_balanced",      new[]{"兩邊一樣多", "Balanced Books"} },
            { "ms_raw",           new[]{"上游大戶", "Raw Materials"} },
            { "ms_double",        new[]{"兩面派", "Double Dealer"} },
            { "ms_fakeking",      new[]{"假貨大王", "Fake King"} },
            { "ms_heavybet",      new[]{"重注", "Heavy Bet"} },
            { "ms_sealed4",       new[]{"暗標之王", "Sealed King"} },
            { "ms_kingmaker",     new[]{"欽定勝方", "Kingmaker"} },
            { "ms_mogul",         new[]{"大亨", "Mogul"} },
            { "ms_panic",         new[]{"恐慌價", "Panic Price"} },
            { "ms_bondbank",      new[]{"債券大戶", "Bond Banker"} },
            { "ms_exclking",      new[]{"包場王", "Exclusive King"} },
            { "ms_targetlast",    new[]{"讓人眼紅", "Green with Envy"} },

            // ---- 條件文字（%1 = 門檻，%2 = 第二門檻／陣營／玩家）----
            { "msc_total",        new[]{"賣出總額 ≥ %1G", "Sell %1G total"} },
            { "msc_times",        new[]{"達成 %1 次", "Reach %1"} },
            { "msc_single",       new[]{"單筆成交 ≥ %1G", "One sale ≥ %1G"} },
            { "msc_orders",       new[]{"同時 %1 張掛單在架上", "%1 listings at once"} },
            { "msc_kinds",        new[]{"%1 種不同的武器各賣 1 件", "%1 different weapons, 1 each"} },
            { "msc_avg",          new[]{"平均賣到建議價 %1%（且成交 %2 件）", "Avg price ≥ %1% over %2 sales"} },
            { "msc_urgent",       new[]{"命中「急需」%1 次", "Hit %1 urgent needs"} },
            { "msc_earlywin",     new[]{"開局 90 秒內成交 %1 件", "%1 sales in the first 90s"} },
            { "msc_finalwin",     new[]{"最後 60 秒內成交 %1 件", "%1 sales in the last 60s"} },
            { "msc_midwin",       new[]{"第 II 階段成交 %1 件", "%1 sales in phase II"} },
            { "msc_prewin",       new[]{"總攻前 60 秒內成交 %1 件", "%1 sales just before the final push"} },
            { "msc_craft",        new[]{"鍛造出 %1 件成品", "Craft %1 items"} },
            { "msc_tryboth",      new[]{"買 1 張債券 或 用 1 次戰局指令", "Buy a bond or use one war order"} },
            { "msc_sealed",       new[]{"贏得 %1 次暗標", "Win %1 sealed bids"} },
            { "msc_cheap",        new[]{"低於建議價 15% 賣出 %1 件", "%1 sales below 85% of list price"} },
            { "msc_intervene",    new[]{"注資 ＋ 破壞合計 %1 次", "%1 fund/sabotage orders"} },
            { "msc_bottom",       new[]{"債券價 ≤ 350G 時買入 %1 張", "Buy %1 bonds at 350G or less"} },
            { "msc_raw",          new[]{"買原料花費 ≥ %1G", "Spend %1G on materials"} },
            { "msc_bondprofit",   new[]{"債券淨獲利 ≥ %1G", "Net bond profit ≥ %1G"} },
            { "msc_faction_total",new[]{"賣給%2 ≥ %1G", "Sell %1G to %2"} },
            { "msc_fake",         new[]{"賣出假貨 %1 件且沒被抓", "%1 fakes, never caught"} },
            { "msc_bonds",        new[]{"持有勝方債券 %1 張", "%1 winning bonds"} },
            { "msc_flag",         new[]{"成為某一國的最大供應商", "Be one faction's top supplier"} },
            { "msc_balanced",     new[]{"紅藍交易額差 ≤ %1G（總額 %2G 以上）", "Red–Blue gap ≤ %1G"} },
            { "msc_double",       new[]{"最終勝方是你賣得較少的那國（差 %1G）", "Winner is your smaller customer by %1G"} },
            { "msc_faction_win",  new[]{"賣給%2 ≥ %1G，而且%2獲勝", "Sell %1G to %2 and %2 wins"} },
            { "msc_excl",         new[]{"搶到包場 %1 次，且包場期間賣出 %2 件", "%1 exclusives, %2 sales during"} },
            { "msc_last",         new[]{"讓 %1 最後一名", "%1 finishes last"} },
        };

        public static string Get(string key)
        {
            string[] v;
            if (T.TryGetValue(key, out v)) return v[Lang];
            return key;
        }

        public static string F(string key, params object[] args)
        {
            string s = Get(key);
            for (int i = 0; i < args.Length; i++) s = s.Replace("%" + (i + 1), args[i] == null ? "" : args[i].ToString());
            return s;
        }

        public static string Faction(int f) { return f == 0 ? Get("red") : Get("blue"); }

        /// <summary>v2.4 急需原因標籤（0..5）。</summary>
        public static string UrgentTag(int tag)
        {
            if (tag < 0 || tag > 5) return Get("urgent_prefix");
            return Get("urgent_tag_" + tag);
        }

        public static string Blueprint(int id)
        {
            var bp = Sim.Blueprints.Get(id);
            return En ? bp.NameEn : bp.NameZh;
        }

        /// <summary>v2.5 注資項目名稱（0 軍餉 / 1 城防 / 2 徵兵令）。</summary>
        public static string FundItem(int item)
        {
            if (item == Sim.Balance.FundItemFortify) return Get("fund_fortify");
            if (item == Sim.Balance.FundItemLevy) return Get("fund_levy");
            return Get("fund_morale");
        }

        /// <summary>v2.5 破壞項目名稱（0 斷糧 / 1 炸庫 / 2 賄將）。</summary>
        public static string WSabItem(int item)
        {
            if (item == Sim.Balance.WSabItemRaidArsenal) return Get("wsab_raid");
            if (item == Sim.Balance.WSabItemBribeGuard) return Get("wsab_guard");
            return Get("wsab_cut");
        }

        /// <summary>v2.7 任務卡名稱。</summary>
        public static string MissionName(int id)
        {
            var d = Sim.MissionBook.Get(id);
            return Get(d.NameKey);
        }

        /// <summary>
        /// v2.7 任務卡條件文字。%1 = 數字門檻，%2 = 第二門檻／陣營名／玩家名（依卡片類型）。
        /// </summary>
        public static string MissionCond(int id, int need, int need2, int target, string targetName)
        {
            var d = Sim.MissionBook.Get(id);
            string s = Get(d.CondKey);
            s = s.Replace("%1", need.ToString());
            string second;
            if (d.TargetKind == 0) second = Faction(target);
            else if (d.TargetKind == -2) second = string.IsNullOrEmpty(targetName) ? "?" : targetName;
            else second = need2.ToString();
            s = s.Replace("%2", second);
            return s;
        }

        /// <summary>電腦商人難度名稱（0 新手 / 1 一般 / 2 困難 / 3 冠軍）。</summary>
        public static string AiLevel(int skill)
        {
            switch (skill)
            {
                case 3: return Get("ai_champion");
                case 2: return Get("ai_hard");
                case 1: return Get("ai_normal");
                default: return Get("ai_easy");
            }
        }
    }
}
