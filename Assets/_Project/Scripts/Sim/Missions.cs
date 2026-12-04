// ============================================================================
//  Missions.cs — v2.7「隱藏個人任務」
//
//  【一句話】每人開局私底下抽 3 張任務卡（1 易 + 1 中 + 1 難），
//            達成就在結算時換成現金，名次照舊只看總額（交易 + 任務）。
//
//  【三條硬規則（使用者拍板）】
//    1. 只給錢：任務不改任何規則、不加計分板，就是結算時多一筆現金。
//    2. 不限制玩法：全部 33 張都是「你做過的事累積到某個數字」，
//       沒有一張是「不准做 X」（所以「只吃一種料」「整局不偷工減料」全部被砍掉）。
//    3. 全部結算時才計入 → 局中經濟一格都不動（543 秒基準線不受影響）。
//
//  【兩種判定】
//    ✅ Locked  ：達成即鎖定，之後不會失去（例：鍛造 15 件）。
//    🎲 Finish  ：只看最後結果，中途可能翻盤（例：持有「勝方」債券）。
//
//  【隱私】
//    卡片內容與進度只走「定向私密快照」（PrivDto.missions），
//    公開快照在對局中完全不含任務欄位；結算時才由主機一次性揭露。
//    這一條和假貨旗標同等嚴格（v2.1 §5「假貨資訊不外洩」的同一原則）。
//
//  ⚠️ 純 C#，不依賴 UnityEngine（_harness / _aiTune 要直接編譯量測）。
// ============================================================================
using System;
using System.Collections.Generic;

namespace Profiteer.Sim
{
    /// <summary>任務卡編號。⚠️ 這是存檔／封包用的穩定編號，只能往後加，不准改號。</summary>
    public enum MissionId
    {
        // ---- 🟢 易（600G）— 有在玩就會碰到 ----
        OpenForBusiness = 0,   // 賣出總額 ≥ 8,000G
        UrgentEye = 1,         // 命中急需 ≥ 5 次
        OpeningRush = 2,       // 開局 90 秒內成交 ≥ 3 件
        BigOne = 3,            // 單筆成交 ≥ 350G
        FinalRush = 4,         // 最後 60 秒成交 ≥ 3 件
        TryBoth = 5,           // 買過債券 或 用過戰局指令
        HardWorker = 6,        // 鍛造 ≥ 15 件
        Stockpile = 7,         // 同時 ≥ 4 張掛單在架上
        OneOfEach = 8,         // 六種武器各賣出 ≥ 1 件
        NoDiscount = 9,        // 平均成交價 ≥ 建議售價 105%（且成交 ≥ 8 件）
        MidGame = 10,          // 第 II 階段成交 ≥ 6 件

        // ---- 🟡 中（1,200G）— 要刻意調方向 ----
        TargetFaction = 11,    // 賣給指定國 ≥ 10,000G
        Prophet = 12,          // 命中急需 ≥ 12 次
        SealedAce = 13,        // 贏得 2 次暗標
        BlackHeart = 14,       // 賣出假貨 ≥ 10 件且沒被曝光
        BetRight = 15,         // 持有勝方債券 ≥ 5 張
        TopSupplier = 16,      // 成為某一國交易額第一
        PreSprint = 17,        // 總攻前 60 秒內成交 ≥ 6 件
        VolumeCheap = 18,      // 低於建議售價 15% 賣出 ≥ 12 件
        BondBottom = 19,       // 債券價 ≤ 350G 時買入 ≥ 4 張
        Intervention = 20,     // 注資 + 破壞合計 ≥ 6 次
        Balanced = 21,         // 紅藍交易額差 ≤ 1,500G（且總額 ≥ 6,000G）
        RawHoarder = 22,       // 買原料花費 ≥ 3,500G

        // ---- 🔴 難（2,400G）— 要打出一條非常規路線 ----
        DoubleDealer = 23,     // 勝方是「你賣得比較少」的那一國（差 ≥ 5,000G）
        FakeKing = 24,         // 賣出假貨 ≥ 20 件且沒被曝光
        HeavyBet = 25,         // 持有勝方債券 ≥ 10 張
        SealedKing = 26,       // 贏得 4 次暗標
        Kingmaker = 27,        // 賣給指定國 ≥ 15,000G 且該國獲勝
        Mogul = 28,            // 賣出總額 ≥ 25,000G
        PanicPrice = 29,       // 單筆成交 ≥ 600G
        BondBanker = 30,       // 債券淨獲利 ≥ 8,000G
        ExclusiveKing = 31,    // 搶到獨家供應權 ≥ 2 次，且包場期間該國買走 ≥ 12 件
        TargetLast = 32,       // 指定對手最後一名
    }

    /// <summary>一張任務卡的靜態定義。</summary>
    public class MissionDef
    {
        public int Id;
        public int Tier;        // 1 = 🟢 600G / 2 = 🟡 1,200G / 3 = 🔴 2,400G
        public int Reward;
        /// <summary>
        /// 這張卡的「數字門檻」。少數卡片有兩個門檻（例：包場 2 次 ＋ 成交 12 件），
        /// 第二個寫在 Need2。
        /// </summary>
        public int Need;
        public int Need2;
        /// <summary>-1 = 無對象；0/1 = 指定陣營；-2 = 指定玩家（抽卡時才決定是誰）。</summary>
        public int TargetKind;
        /// <summary>true = 達成即鎖定（✅）；false = 只看最後結果（🎲）。</summary>
        public bool Locked;
        /// <summary>名稱的 Loc key。</summary>
        public string NameKey;
        /// <summary>條件的 Loc key（%1 = Need，%2 = Need2／陣營／玩家名）。</summary>
        public string CondKey;

        public int RewardOf()
        {
            return Reward > 0 ? Reward : Balance.MissionReward(Tier);
        }
    }

    /// <summary>抽到的卡（每個人 3 張，主機決定、決定性）。</summary>
    public struct MissionCard
    {
        public int Id;
        public int Tier;
        /// <summary>-1 = 無對象；0/1 = 指定陣營；-2 已解析成具體玩家 id（>= 0）。</summary>
        public int Target;
        public int Need;
        public int Need2;
        public bool Locked;
        public bool Done;      // ✅ 卡一旦成立就永久 true；🎲 卡只在結算時寫入
    }

    /// <summary>一位玩家的任務計數器與三張卡（伺服器私有）。</summary>
    public class MissionState
    {
        public MissionCard[] Cards = new MissionCard[0];
        public bool Assigned;
        public bool Evaluated;

        // ---- 成交類 ----
        public int SalesCount;
        public long Revenue;            // 成交總額（＝ Volume[0]+Volume[1]，這裡另存一份方便判定）
        public long PriceSum;           // 成交單價總和（算「不打折」的平均價）
        public long BasePriceSum;       // 對應的建議售價總和
        public int MaxSingleSale;
        public int FakeSold;
        public int CheapSales;          // 低於建議售價 15% 賣出
        public int SoldMask;            // 6 種武器的成交遮罩

        // ---- 時間窗 ----
        public int SalesEarly;          // t < 90
        public int SalesMid;            // 150 ≤ t < 300
        public int SalesPreSprint;      // 450 ≤ t < 510
        public int SalesFinal;          // t ≥ 540

        // ---- 其他系統 ----
        public int UrgentHits;
        public int CraftCount;
        public int PeakOrders;
        public int SealedWins;
        public int BondBuys;
        public int CheapBondBuys;       // 買入價 ≤ 350
        public long BondBuyCost;
        public long BondSellRevenue;
        public int FundCount;
        public int WSabCount;
        public int ExclWins;
        public int ExclSales;           // 我包場期間該國買走的件數
        public long MatSpend;
        public int ExposureCount;       // 被曝光次數
        public int Bonus;               // 結算時算出來的任務獎金
        public int DoneCount;
    }

    /// <summary>任務卡池：唯一的真源。要加卡就加在這裡 ＋ Loc 兩個字串。</summary>
    public static class MissionBook
    {
        public static readonly MissionDef[] All =
        {
            // ================= 🟢 易（有在玩就會碰到）=================
            new MissionDef { Id=(int)MissionId.OpenForBusiness, Tier=1, Need=12000,  TargetKind=-1, Locked=true,  NameKey="ms_open",     CondKey="msc_total" },
            new MissionDef { Id=(int)MissionId.UrgentEye,       Tier=1, Need=5,     TargetKind=-1, Locked=true,  NameKey="ms_urgent",   CondKey="msc_urgent" },
            new MissionDef { Id=(int)MissionId.OpeningRush,     Tier=1, Need=3,     TargetKind=-1, Locked=true,  NameKey="ms_openrush", CondKey="msc_earlywin" },
            new MissionDef { Id=(int)MissionId.BigOne,          Tier=1, Need=450,   TargetKind=-1, Locked=true,  NameKey="ms_bigone",   CondKey="msc_single" },
            new MissionDef { Id=(int)MissionId.FinalRush,       Tier=1, Need=3,     TargetKind=-1, Locked=true,  NameKey="ms_final",    CondKey="msc_finalwin" },
            new MissionDef { Id=(int)MissionId.TryBoth,         Tier=1, Need=1,     TargetKind=-1, Locked=true,  NameKey="ms_tryboth",  CondKey="msc_tryboth" },
            new MissionDef { Id=(int)MissionId.HardWorker,      Tier=1, Need=25,    TargetKind=-1, Locked=true,  NameKey="ms_craft",    CondKey="msc_craft" },
            new MissionDef { Id=(int)MissionId.Stockpile,       Tier=1, Need=5,     TargetKind=-1, Locked=true,  NameKey="ms_stock",    CondKey="msc_orders" },
            new MissionDef { Id=(int)MissionId.OneOfEach,       Tier=1, Need=4,     TargetKind=-1, Locked=true,  NameKey="ms_alleach",  CondKey="msc_kinds" },
            new MissionDef { Id=(int)MissionId.NoDiscount,      Tier=1, Need=108,   Need2=10, TargetKind=-1, Locked=true, NameKey="ms_nodisc", CondKey="msc_avg" },
            new MissionDef { Id=(int)MissionId.MidGame,         Tier=1, Need=8,     TargetKind=-1, Locked=true,  NameKey="ms_midgame",  CondKey="msc_midwin" },

            // ================= 🟡 中（要刻意調方向）=================
            new MissionDef { Id=(int)MissionId.TargetFaction,   Tier=2, Need=12000, TargetKind=0,  Locked=true,  NameKey="ms_target",   CondKey="msc_faction_total" },
            new MissionDef { Id=(int)MissionId.Prophet,         Tier=2, Need=12,    TargetKind=-1, Locked=true,  NameKey="ms_prophet",  CondKey="msc_urgent" },
            new MissionDef { Id=(int)MissionId.SealedAce,       Tier=2, Need=2,     TargetKind=-1, Locked=true,  NameKey="ms_sealed2",  CondKey="msc_sealed" },
            new MissionDef { Id=(int)MissionId.BlackHeart,      Tier=2, Need=10,    TargetKind=-1, Locked=false, NameKey="ms_blackheart", CondKey="msc_fake" },
            new MissionDef { Id=(int)MissionId.BetRight,        Tier=2, Need=5,     TargetKind=-1, Locked=false, NameKey="ms_betright", CondKey="msc_bonds" },
            new MissionDef { Id=(int)MissionId.TopSupplier,     Tier=2, Need=1,     TargetKind=-1, Locked=false, NameKey="ms_topsupply", CondKey="msc_flag" },
            new MissionDef { Id=(int)MissionId.PreSprint,       Tier=2, Need=8,     TargetKind=-1, Locked=true,  NameKey="ms_presprint", CondKey="msc_prewin" },
            new MissionDef { Id=(int)MissionId.VolumeCheap,     Tier=2, Need=12,    TargetKind=-1, Locked=true,  NameKey="ms_cheap",    CondKey="msc_cheap" },
            new MissionDef { Id=(int)MissionId.BondBottom,      Tier=2, Need=4,     TargetKind=-1, Locked=true,  NameKey="ms_bottom",   CondKey="msc_bottom" },
            new MissionDef { Id=(int)MissionId.Intervention,    Tier=2, Need=6,     TargetKind=-1, Locked=true,  NameKey="ms_intervene", CondKey="msc_intervene" },
            new MissionDef { Id=(int)MissionId.Balanced,        Tier=2, Need=1500,  Need2=6000, TargetKind=-1, Locked=false, NameKey="ms_balanced", CondKey="msc_balanced" },
            new MissionDef { Id=(int)MissionId.RawHoarder,      Tier=2, Need=4500,  TargetKind=-1, Locked=true,  NameKey="ms_raw",      CondKey="msc_raw" },

            // ================= 🔴 難（要打非常規路線）=================
            new MissionDef { Id=(int)MissionId.DoubleDealer,    Tier=3, Need=12000,  TargetKind=-1, Locked=false, NameKey="ms_double",   CondKey="msc_double" },
            new MissionDef { Id=(int)MissionId.FakeKing,        Tier=3, Need=20,    TargetKind=-1, Locked=false, NameKey="ms_fakeking", CondKey="msc_fake" },
            new MissionDef { Id=(int)MissionId.HeavyBet,        Tier=3, Need=10,    TargetKind=-1, Locked=false, NameKey="ms_heavybet", CondKey="msc_bonds" },
            new MissionDef { Id=(int)MissionId.SealedKing,      Tier=3, Need=4,     TargetKind=-1, Locked=true,  NameKey="ms_sealed4",  CondKey="msc_sealed" },
            new MissionDef { Id=(int)MissionId.Kingmaker,       Tier=3, Need=15000, TargetKind=0,  Locked=false, NameKey="ms_kingmaker", CondKey="msc_faction_win" },
            new MissionDef { Id=(int)MissionId.Mogul,           Tier=3, Need=25000, TargetKind=-1, Locked=true,  NameKey="ms_mogul",    CondKey="msc_total" },
            new MissionDef { Id=(int)MissionId.PanicPrice,      Tier=3, Need=700,   TargetKind=-1, Locked=true,  NameKey="ms_panic",    CondKey="msc_single" },
            new MissionDef { Id=(int)MissionId.BondBanker,      Tier=3, Need=8000,  TargetKind=-1, Locked=false, NameKey="ms_bondbank", CondKey="msc_bondprofit" },
            new MissionDef { Id=(int)MissionId.ExclusiveKing,   Tier=3, Need=2,     Need2=12, TargetKind=-1, Locked=false, NameKey="ms_exclking", CondKey="msc_excl" },
            new MissionDef { Id=(int)MissionId.TargetLast,      Tier=3, Need=1,     TargetKind=-2, Locked=false, NameKey="ms_targetlast", CondKey="msc_last" },
        };

        public static MissionDef Get(int id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Id == id) return All[i];
            return All[0];
        }

        public static int CountOfTier(int tier)
        {
            int n = 0;
            for (int i = 0; i < All.Length; i++) if (All[i].Tier == tier) n++;
            return n;
        }

        // ================================================================
        //  抽卡（決定性：由伺服器的 Rng 決定，重跑同一顆種子結果相同）
        // ================================================================
        /// <summary>
        /// 每人 1 張 🟢 ＋ 1 張 🟡 ＋ 1 張 🔴，上限人人相同（600+1,200+2,400 = 4,200G）。
        /// 全域限制：指定陣營的卡（🟡 指定一國 / 🔴 欽定勝方）指向同一國最多 2 張
        /// —— 否則 4 個人一起餵同一邊，戰爭會在 198 秒結束（_harness 情境 B 的紅線）。
        /// </summary>
        public static void Assign(MatchSim sim, Rng rng)
        {
            int n = sim.Players.Count;
            if (n <= 0) return;

            int[] targetCount = { 0, 0 };       // 紅、藍各被幾張「指定陣營」卡點名
            var usedByPlayer = new List<int>[n];
            for (int i = 0; i < n; i++) usedByPlayer[i] = new List<int>();

            for (int p = 0; p < n; p++)
            {
                var cards = new MissionCard[3];
                for (int tier = 1; tier <= 3; tier++)
                {
                    var pool = new List<MissionDef>();
                    for (int i = 0; i < All.Length; i++)
                    {
                        var d = All[i];
                        if (d.Tier != tier) continue;
                        if (usedByPlayer[p].Contains(d.Id)) continue;
                        // 指定陣營：同一國最多 2 張
                        if (d.TargetKind == 0)
                        {
                            int a = CountFacing(d, 0, targetCount);
                            if (a >= 2) continue;
                        }
                        // 指定玩家：場上沒有別人就發不出來
                        if (d.TargetKind == -2 && n < 3) continue;
                        pool.Add(d);
                    }
                    if (pool.Count == 0) { cards[tier - 1] = DefaultCard(tier); continue; }

                    var pick = pool[rng.Next(pool.Count)];
                    var mc = new MissionCard
                    {
                        Id = pick.Id,
                        Tier = pick.Tier,
                        Need = pick.Need,
                        Need2 = pick.Need2,
                        Locked = pick.Locked,
                        Target = -1,
                        Done = false
                    };
                    if (pick.TargetKind == 0)
                    {
                        // 挑「目前被點名比較少」的那一國；兩邊一樣多才丟硬幣
                        int f;
                        if (targetCount[0] < targetCount[1]) f = 0;
                        else if (targetCount[1] < targetCount[0]) f = 1;
                        else f = rng.Next(2);
                        mc.Target = f;
                        targetCount[f]++;
                    }
                    else if (pick.TargetKind == -2)
                    {
                        mc.Target = PickOtherPlayer(sim, p, rng);
                        if (mc.Target < 0) { mc = DefaultCard(tier); }
                    }
                    cards[tier - 1] = mc;
                    usedByPlayer[p].Add(mc.Id);
                }

                var st = sim.Players[p].Missions;
                st.Cards = cards;
                st.Assigned = true;
            }
        }

        private static int CountFacing(MissionDef d, int faction, int[] targetCount)
        {
            // 這一國已經被幾張「指定陣營」卡點名（全域）
            return targetCount[faction];
        }

        /// <summary>挑一個「其他玩家」當針對對象；優先挑真人（電腦商人優先權較低）。</summary>
        private static int PickOtherPlayer(MatchSim sim, int self, Rng rng)
        {
            var humans = new List<int>();
            var bots = new List<int>();
            for (int i = 0; i < sim.Players.Count; i++)
            {
                if (i == self) continue;
                if (sim.Players[i].IsBot) bots.Add(i); else humans.Add(i);
            }
            if (humans.Count > 0) return humans[rng.Next(humans.Count)];
            if (bots.Count > 0) return bots[rng.Next(bots.Count)];
            return -1;
        }

        /// <summary>保底卡：卡池被限制光時至少給一張「開張」。</summary>
        private static MissionCard DefaultCard(int tier)
        {
            var d = Get((int)MissionId.OpenForBusiness);
            return new MissionCard { Id = d.Id, Tier = d.Tier, Need = d.Need, Need2 = d.Need2, Locked = d.Locked, Target = -1 };
        }

        // ================================================================
        //  進度判定
        // ================================================================
        /// <summary>
        /// 回傳這張卡目前的進度值（和 card.Need 比）。
        /// finalRanking = 以「交易財富」排的名次（不含任務獎金），只有 TargetLast 會用到。
        /// </summary>
        public static int Progress(MatchSim sim, PlayerState p, MissionCard c, int[] finalRanking, bool atFinish)
        {
            var m = p.Missions;
            switch ((MissionId)c.Id)
            {
                // ---- 成交類 ----
                case MissionId.OpenForBusiness:
                case MissionId.Mogul:
                case MissionId.RawHoarder:
                    return c.Id == (int)MissionId.RawHoarder ? (int)m.MatSpend : (int)m.Revenue;
                case MissionId.UrgentEye:
                case MissionId.Prophet:
                    return m.UrgentHits;
                case MissionId.OpeningRush: return m.SalesEarly;
                case MissionId.MidGame: return m.SalesMid;
                case MissionId.PreSprint: return m.SalesPreSprint;
                case MissionId.FinalRush: return m.SalesFinal;
                case MissionId.BigOne:
                case MissionId.PanicPrice: return m.MaxSingleSale;
                case MissionId.VolumeCheap: return m.CheapSales;
                case MissionId.OneOfEach: return CountBits(m.SoldMask);
                case MissionId.HardWorker: return m.CraftCount;
                case MissionId.Stockpile: return m.PeakOrders;
                case MissionId.NoDiscount:
                    // 進度顯示「平均成交價 ÷ 建議售價 × 100」；要同時滿足成交件數
                    if (m.BasePriceSum <= 0) return 0;
                    if (m.SalesCount < c.Need2) return m.SalesCount;
                    return (int)Math.Round(100.0 * m.PriceSum / m.BasePriceSum);

                // ---- 系統類 ----
                case MissionId.TryBoth:
                    return (m.BondBuys > 0 || (m.FundCount + m.WSabCount) > 0) ? 1 : 0;
                case MissionId.SealedAce:
                case MissionId.SealedKing: return m.SealedWins;
                case MissionId.BondBottom: return m.CheapBondBuys;
                case MissionId.Intervention: return m.FundCount + m.WSabCount;
                case MissionId.ExclusiveKing:
                    if (!atFinish) return m.ExclWins;
                    return m.ExclWins >= c.Need && m.ExclSales >= c.Need2 ? c.Need : m.ExclWins;
                case MissionId.TargetFaction: return c.Target >= 0 && c.Target < 2 ? p.Volume[c.Target] : 0;
                case MissionId.Kingmaker:
                    if (!atFinish) return c.Target >= 0 && c.Target < 2 ? p.Volume[c.Target] : 0;
                    return (sim.WinnerFaction == c.Target && c.Target >= 0 && p.Volume[c.Target] >= c.Need) ? c.Need : 0;
                case MissionId.Balanced:
                    {
                        int d = Math.Abs(p.Volume[0] - p.Volume[1]);
                        if (p.Volume[0] + p.Volume[1] < c.Need2) return 0;
                        return Math.Max(0, c.Need - d);   // 差愈小進度愈高（滿 = Need）
                    }

                // ---- 假貨 ----
                case MissionId.BlackHeart:
                case MissionId.FakeKing:
                    if (!atFinish) return m.FakeSold;
                    return (m.FakeSold >= c.Need && m.ExposureCount == 0) ? c.Need : 0;

                // ---- 債券 ----
                case MissionId.BetRight:
                case MissionId.HeavyBet:
                    if (!atFinish) return 0;
                    return sim.WinnerFaction >= 0 ? p.Bonds[sim.WinnerFaction] : 0;
                case MissionId.BondBanker:
                    {
                        if (!atFinish) return 0;
                        long payout = sim.WinnerFaction >= 0 ? (long)p.Bonds[sim.WinnerFaction] * Balance.BondPayout : 0;
                        long profit = m.BondSellRevenue + payout - m.BondBuyCost;
                        return (int)Math.Max(0, profit);
                    }

                // ---- 對手 ----
                case MissionId.TopSupplier:
                    if (!atFinish) return 0;
                    return IsTopSupplier(sim, p) ? 1 : 0;
                case MissionId.TargetLast:
                    if (!atFinish || finalRanking == null || finalRanking.Length == 0) return 0;
                    return finalRanking[finalRanking.Length - 1] == c.Target ? 1 : 0;

                // ---- 兩面派 ----
                case MissionId.DoubleDealer:
                    {
                        if (!atFinish || sim.WinnerFaction < 0) return 0;
                        int w = sim.WinnerFaction, o = 1 - w;
                        int gap = p.Volume[o] - p.Volume[w];
                        return Math.Max(0, gap);
                    }
            }
            return 0;
        }

        private static bool IsTopSupplier(MatchSim sim, PlayerState p)
        {
            for (int f = 0; f < 2; f++)
            {
                bool top = true;
                for (int i = 0; i < sim.Players.Count; i++)
                {
                    if (sim.Players[i].Id == p.Id) continue;
                    if (sim.Players[i].Volume[f] >= p.Volume[f]) { top = false; break; }
                }
                if (top && p.Volume[f] > 0) return true;
            }
            return false;
        }

        public static int CountBits(int mask)
        {
            int n = 0;
            for (int i = 0; i < 8; i++) if ((mask & (1 << i)) != 0) n++;
            return n;
        }

        /// <summary>進度是否已達成（給 UI 與 ✅ 卡鎖定用）。</summary>
        public static bool IsMet(MatchSim sim, PlayerState p, MissionCard c, int[] finalRanking, bool atFinish)
        {
            // Balanced 與「不打折」的進度不是單調累積，要各自判定
            if ((MissionId)c.Id == MissionId.Balanced)
            {
                if (!atFinish) return false;
                return Math.Abs(p.Volume[0] - p.Volume[1]) <= c.Need && (p.Volume[0] + p.Volume[1]) >= c.Need2;
            }
            if ((MissionId)c.Id == MissionId.NoDiscount)
            {
                var m = p.Missions;
                if (m.SalesCount < c.Need2 || m.BasePriceSum <= 0) return false;
                return m.PriceSum * 100 >= (long)c.Need * m.BasePriceSum;
            }
            if ((MissionId)c.Id == MissionId.ExclusiveKing && atFinish)
                return p.Missions.ExclWins >= c.Need && p.Missions.ExclSales >= c.Need2;
            return Progress(sim, p, c, finalRanking, atFinish) >= c.Need;
        }
    }
}
