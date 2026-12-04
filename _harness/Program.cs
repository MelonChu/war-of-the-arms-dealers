// 離線平衡驗證台：用 dotnet run 直接跑完整對局，不需要 Unity。
// 用法：dotnet run -c Release --project _harness/SimHarness.csproj
using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Harness
{
    /// <summary>會玩的最小 AI 玩家：買料 → 鍛造 → 掛單 → 押債券。</summary>
    public class Bot
    {
        public int Id;
        public string Mode;      // weaker / red / blue / hunter / idle
        public bool Fake;
        public double NextThink;

        /// <summary>追單型的「觀察 → 反應」延遲（秒）。人不會在徽章一跳的瞬間就整廠改產線。</summary>
        public static double HunterLag = 6.0;
        /// <summary>v2.5：這一隻會不會用戰爭市場（注資／破壞／搶獨家）。</summary>
        public bool WarMarket;
        /// <summary>v2.5：第一次動用戰爭市場的時間偏移（秒）。用來讓不同種子取樣「下手時機」，
        /// 否則模擬器是決定性的，5 個種子會跑出一模一樣的數字（v2.4 §15.3 教訓 2）。</summary>
        public double WarOffset;
        private double _nextWar = 5.0;
        /// <summary>第一次看徽章的時刻（秒）。模擬器是決定性的，所以用「看徽章的時機」當作種子變異源。</summary>
        public double LookPhase;
        private double _nextLook = -1;
        private readonly int[] _seenUrgent = { -1, -1 };   // 上一次實際看到的兩國急需藍圖（-1 = 還沒看）

        public Bot(int id, string mode) { Id = id; Mode = mode; }

        private static int Half(int v) { if (v <= 0) return 0; int h = (int)Math.Ceiling(v * 0.5); return h < 1 ? 1 : h; }

        /// <summary>v2.4：該國願付這個藍圖的單價（該國急需這個藍圖時 +20%，§3.3）。</summary>
        private static int PriceFor(MatchSim sim, int bp, Faction f, int seenUrgentBp)
        {
            var b = Blueprints.Get(bp);
            double d = sim.Distress(f);
            if (seenUrgentBp == bp) return Balance.UrgentCeilingPrice(b, d);
            return Balance.CeilingPrice(b, d);
        }

        /// <summary>追單型看的是「上一次看到的徽章」，每隔 HunterLag 秒才重新看一眼（兩國都看）。</summary>
        private void Look(MatchSim sim)
        {
            if (Mode != "hunter") return;
            if (_nextLook < 0) { _nextLook = LookPhase; return; }
            if (sim.T < _nextLook) return;
            _nextLook = sim.T + HunterLag;
            _seenUrgent[0] = sim.UrgentBp[0];
            _seenUrgent[1] = sim.UrgentBp[1];
        }

        private int UrgentSeen(MatchSim sim, Faction f) { return Mode == "hunter" ? _seenUrgent[(int)f] : -1; }

        /// <summary>
        /// v2.5 戰爭市場 Bot：挺「自己賣得比較多的那一國」、打另一國、有拍賣就搶。
        /// 刻意寫得很笨（每 8 秒想一次、只用現金門檻判斷）——驗收要看的是「機制有沒有被玩壞」，
        /// 不是「AI 有多會玩」。
        /// </summary>
        private void WarActions(MatchSim sim)
        {
            if (sim.T < _nextWar + WarOffset) return;
            _nextWar = sim.T + 8.0;
            var p = sim.P(Id);
            if (p == null || !p.Online) return;
            int f = p.Volume[1] > p.Volume[0] ? 1 : 0;
            var mine = (Faction)f;
            var theirs = (Faction)(1 - f);
            if (p.Cash > 700) sim.DoFundWar(Id, mine, Balance.FundItemMorale);
            if (p.Cash > 900) sim.DoFundWar(Id, mine, Balance.FundItemFortify);
            if (p.Cash > 500) sim.DoWarSabotage(Id, Balance.WSabItemCutSupply, theirs);
            if (p.Cash > 700) sim.DoWarSabotage(Id, Balance.WSabItemRaidArsenal, theirs);
            var auc = sim.AuctionOf(mine);
            if (auc != null && p.Cash > 1000 && sim.MyExclBid(Id, mine) == 0)
                sim.DoBidExclusive(Id, mine, Balance.ExclBasePrice + 50);
            var auc2 = sim.AuctionOf(theirs);
            if (auc2 != null && p.Cash > 1400 && sim.MyExclBid(Id, theirs) == 0)
                sim.DoBidExclusive(Id, theirs, Balance.ExclBasePrice + 50);
        }

        public void Tick(MatchSim sim)
        {
            if (Mode == "idle" && !WarMarket) return;
            if (sim.T < NextThink) return;
            NextThink = sim.T + 0.2;
            Look(sim);
            if (WarMarket) WarActions(sim);
            if (Mode == "idle") return;

            var p = sim.P(Id);
            if (p == null) return;
            int unlock = Balance.PhaseIndex(sim.CurPhase) + 1;

            // 0) 重新喊價：掛超過 12 秒還沒成交就撤單，改掛到目前最吃緊的一國並對齊上限
            for (int i = sim.Orders.Count - 1; i >= 0; i--)
            {
                var o = sim.Orders[i];
                if (o.Seller != Id) continue;
                if (sim.T - o.ListedAt < 12) continue;
                Faction t2 = ChooseFaction(sim, o.BlueprintId);
                int c2 = PriceFor(sim, o.BlueprintId, t2, UrgentSeen(sim, t2));
                if (t2 == o.Target && o.Price == c2) continue;
                sim.DoCancelOrder(Id, o.Id);
                sim.DoListOrder(Id, o.ItemId, t2, c2);
            }

            // 1) 掛單：把倉庫每一件掛出去（賣給付價上限較高的一國）
            for (int i = 0; i < p.Items.Count; i++)
            {
                var it = p.Items[i];
                if (it.Owner != Id || it.InArsenal) continue;
                if (sim.IsItemBusy(it.Id)) continue;
                Faction target = ChooseFaction(sim, it.BlueprintId);
                int ceiling = PriceFor(sim, it.BlueprintId, target, UrgentSeen(sim, target));
                sim.DoListOrder(Id, it.Id, target, ceiling);
            }

            // 2) 鍛造：追單型優先做「當期急需」，其餘做每槽每秒金幣最高的可行藍圖
            int want = Mode == "hunter" ? PickUrgent(sim, unlock) : -1;
            while (p.Crafts.Count < p.CraftSlots)
            {
                int bestBp = -1; double bestRate = -1;
                for (int b = 0; b < Blueprints.All.Length; b++)
                {
                    var bp = Blueprints.All[b];
                    if (bp.Phase > unlock) continue;
                    int iron = Fake ? Half(bp.Iron) : bp.Iron;
                    int powder = Fake ? Half(bp.Powder) : bp.Powder;
                    int mana = Fake ? Half(bp.Mana) : bp.Mana;
                    if (p.Materials[0] < iron || p.Materials[1] < powder || p.Materials[2] < mana) continue;
                    if (want >= 0 && b == want) { bestBp = b; break; }   // 急需優先，不看時薪
                    double rate = bp.Price / bp.CraftTime;
                    if (rate > bestRate) { bestRate = rate; bestBp = b; }
                }
                if (bestBp < 0) break;
                if (sim.DoStartCraft(Id, bestBp, Fake) != null) break;
            }

            // 3) 買料：只補「下一次鍛造還缺的那一種」，保留 300G 現金水位
            int needBp = Mode == "hunter" ? PickUrgent(sim, unlock) : -1;
            if (needBp < 0) needBp = PickBlueprint(sim, unlock);
            if (needBp >= 0)
            {
                var bp = Blueprints.Get(needBp);
                int[] cost = { Fake ? Half(bp.Iron) : bp.Iron, Fake ? Half(bp.Powder) : bp.Powder, Fake ? Half(bp.Mana) : bp.Mana };
                for (int m = 0; m < 3; m++)
                {
                    int lack = cost[m] - p.Materials[m];
                    if (lack <= 0) continue;
                    int price = sim.MaterialPrice((Mat)m);
                    if (p.Cash - 60 < price) continue;
                    int canBuy = Math.Min(lack, (p.Cash - 60) / Math.Max(1, price));
                    if (canBuy > 0) sim.DoBuyMaterial(Id, (Mat)m, canBuy, false);
                }
            }

            // 4) 有閒錢就押債券（押自己供貨較多的一邊）
            if (p.Cash > 2000)
            {
                int side = p.Volume[0] >= p.Volume[1] ? 0 : 1;
                if (p.Bonds[side] + 1 <= p.BondCap(side)) sim.DoBuyBond(Id, (Faction)side, 1);
            }
        }

        /// <summary>v2.4 追單型：目前看到的急需武器裡「時薪最高」的那一把（未解鎖就退回一般產線）。</summary>
        private int PickUrgent(MatchSim sim, int unlock)
        {
            int best = -1; double bestScore = -1;
            for (int f = 0; f < 2; f++)
            {
                int bp = _seenUrgent[f];
                if (bp < 0 || !Blueprints.Unlocked(bp, unlock)) continue;
                var b = Blueprints.Get(bp);
                double score = PriceFor(sim, bp, (Faction)f, bp) / b.CraftTime;
                if (score > bestScore) { bestScore = score; best = bp; }
            }
            return best;
        }

        private int PickBlueprint(MatchSim sim, int unlock)
        {
            var p = sim.P(Id);
            int best = -1; double bestRate = -1;
            for (int b = 0; b < Blueprints.All.Length; b++)
            {
                var bp = Blueprints.All[b];
                if (bp.Phase > unlock) continue;
                double rate = bp.Price / bp.CraftTime;
                if (rate > bestRate) { bestRate = rate; best = b; }
            }
            return best;
        }

        private Faction ChooseFaction(MatchSim sim, int bp)
        {
            if (Mode == "red") return Faction.Red;
            if (Mode == "blue") return Faction.Blue;
            if (Mode == "hunter")
            {
                // 追單型：賣給「對這把武器付得最多」的那一國（急需國通常多 20%）
                return PriceFor(sim, bp, Faction.Red, _seenUrgent[0]) >= PriceFor(sim, bp, Faction.Blue, _seenUrgent[1])
                    ? Faction.Red : Faction.Blue;
            }
            // weaker：賣給「吃緊程度」較高的那一國（願付單價上限更高 = 兩頭賺）
            return sim.Distress(Faction.Red) >= sim.Distress(Faction.Blue) ? Faction.Red : Faction.Blue;
        }
    }

    public class Metrics
    {
        public double EndTime;
        public int Winner;
        public int Sold;
        public long Revenue;
        public int Backfires;
        public int Exposures;
        public long TopWealth;
        public double AvgWealth;
        public long TotalBonds;
        public long[] PerBot;
    }

    public static class Program
    {
        public static void Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            foreach (var a in args)
                if (a.StartsWith("--lag=")) double.TryParse(a.Substring(6), out Bot.HunterLag);

            if (Array.IndexOf(args, "--selftest") >= 0) { Environment.ExitCode = SelfTest(); return; }

            if (Array.IndexOf(args, "--missions") >= 0) { RunMissionMeasure(); return; }

            if (Array.IndexOf(args, "--v25") >= 0) { RunV25All(); return; }

            // 量「正常局面下玩家手上有多少現金」→ 決定獨家供應權的起拍時間與底價
            if (Array.IndexOf(args, "--probe") >= 0) { ProbeCash(); return; }

            // 量「包下某國 90 秒」的實際價值（收入通道 vs 削弱通道）
            if (Array.IndexOf(args, "--excl") >= 0) { ProbeExclusive(); return; }

            // 只掃「追單型反應延遲」對回報的影響（驗收用的敏感度分析，不影響正常輸出）
            if (Array.IndexOf(args, "--sweep") >= 0)
            {
                double[] lags = { 0, 3, 6, 10, 15, 20 };
                Console.WriteLine("=== 追單型反應延遲敏感度（4 人：1 追單 vs 3 常規，10 個種子）===");
                foreach (var lag in lags)
                {
                    Bot.HunterLag = lag;
                    var r = MeasureUrgent(4, 10);
                    Console.WriteLine($"  延遲 {lag,4:F0}s → 平均差距 {r.ratio,6:F1}%　追單 {r.hunter,8:N0}G　常規平均 {r.reg,8:N0}G　結束 {r.seconds,5:F0}s");
                }
                Console.WriteLine();
                return;
            }

            RunScenario("A. 4 人：都賣給弱國（正常打法）", 4, new[] { "weaker", "weaker", "weaker", "weaker" }, 5);
            RunScenario("B. 4 人：全部只賣紅國", 4, new[] { "red", "red", "red", "red" }, 3);
            RunScenario("C. 4 人：沒人玩", 4, new[] { "idle", "idle", "idle", "idle" }, 1);
            RunScenario("D. 4 人：全員賣假貨", 4, new[] { "fake", "fake", "fake", "fake" }, 3);
            RunScenario("E. 2 人：正常打法", 2, new[] { "weaker", "weaker" }, 3);
            RunScenario("F. 3 人：正常打法", 3, new[] { "weaker", "weaker", "weaker" }, 3);
            RunScenario("H. 4 人：忠誠賣家（2 個賣紅、2 個賣藍）", 4, new[] { "red", "red", "blue", "blue" }, 3);
            RunScenario("I. 4 人：3 個賣紅、1 個賣藍", 4, new[] { "red", "red", "red", "blue" }, 3);
            RunUrgentScenario("J. 4 人：1 個追單型（看急需）對 3 個常規型（盲賣最高階）", 4, 10);
            Trace("G. 4 人正常打法的逐段軌跡", 4, new[] { "weaker", "weaker", "weaker", "weaker" }, 1);
        }

        private struct UrgentResult { public double ratio; public double hunter; public double reg; public double seconds; public int pass; }

        // ====================================================================
        //  規則自檢（--selftest）：把 §2.2 / §2.3 / §3.2 / §3.3 的數字一條一條驗掉
        // ====================================================================
        private static int _fail;

        private static void Ok(string what, bool passed, string detail)
        {
            Console.WriteLine($"  [{(passed ? "OK  " : "FAIL")}] {what}：{detail}");
            if (!passed) _fail++;
        }

        private static void Near(string what, double got, double want)
        {
            Ok(what, Math.Abs(got - want) < 1e-6, $"得到 {got:0.####}，預期 {want:0.####}");
        }

        private static void Eq(string what, int got, int want, string note = "")
        {
            Ok(what, got == want, $"得到 {got}，預期 {want} {note}");
        }

        /// <summary>把 count 件指定藍圖塞進某國軍備庫（不推進時間）。</summary>
        private static void Stock(MatchSim sim, Faction f, int bpId, int count)
        {
            for (int i = 0; i < count; i++)
                sim.Arsenal[(int)f].Add(new Item { Id = 500000 + bpId * 100 + i, BlueprintId = bpId, Owner = -1 });
        }

        /// <summary>推進 waves 個戰爭波次（每波 3.0 秒、每國 2 名士兵）。</summary>
        private static void Waves(MatchSim sim, int waves)
        {
            for (int w = 0; w < waves; w++)
                for (int k = 0; k < 6; k++) sim.Update(0.5);
        }

        private static void SetPhase(MatchSim sim, double t)
        {
            sim.T = t;
            sim.Update(0.05);
        }

        private static void ForceUrgent(MatchSim sim, Faction f)
        {
            sim.UrgentTimer[(int)f] = 0.001;
            sim.Update(0.05);
        }

        private static void ExpectUrgent(string what, MatchSim sim, Faction f, int bp, UrgentReasonTag tag)
        {
            int fi = (int)f;
            bool ok = sim.UrgentBp[fi] == bp && sim.UrgentTag[fi] == (int)tag;
            Ok(what, ok, $"bp {sim.UrgentBp[fi]} / tag {sim.UrgentTag[fi]}（預期 {bp} / {(int)tag} {tag}）");
        }

        public static int SelfTest()
        {
            Console.WriteLine("=== 規則自檢（v2.4 §2.2 / §2.3 / §3.2 / §3.3）===");

            Console.WriteLine("-- 剋制表 §2.2（獨立查表，非對稱）--");
            Near("步槍→圓盾", Balance.CounterMul(2, 1), 1.25);
            Near("圓盾→步槍", Balance.CounterMul(1, 2), 0.85);
            Near("步槍→火砲（雙方 1.0）", Balance.CounterMul(2, 3), 1.0);
            Near("火砲→步槍（雙方 1.0）", Balance.CounterMul(3, 2), 1.0);
            Near("鐵劍→火砲", Balance.CounterMul(0, 3), 1.25);
            Near("火砲→鐵劍", Balance.CounterMul(3, 0), 0.85);
            Near("鐵劍→空手", Balance.CounterMul(0, -1), 1.25);
            Near("鐵劍→圓盾", Balance.CounterMul(0, 1), 0.85);
            Near("圓盾→鐵劍", Balance.CounterMul(1, 0), 1.25);
            Near("圓盾→狂暴藥水", Balance.CounterMul(1, 4), 1.25);
            Near("狂暴藥水→魔導雷射", Balance.CounterMul(4, 5), 1.25);
            Near("魔導雷射→狂暴藥水", Balance.CounterMul(5, 4), 0.85);
            Near("魔導雷射→圓盾", Balance.CounterMul(5, 1), 1.25);
            Near("圓盾→魔導雷射", Balance.CounterMul(1, 5), 0.85);

            Console.WriteLine("-- 單兵戰力接線 §2.3（phase II ×1.5、Z=50 無據點）--");
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 160);
                Stock(sim, Faction.Red, 1, 1);    // 圓盾
                Stock(sim, Faction.Blue, 2, 1);   // 步槍
                sim.Z = 50;
                Waves(sim, 1);
                // 紅：10×1.5×1.77＝26.55，被步槍剋 ×0.85＝22.5675，＋空手 12.75
                Near("圓盾被步槍剋：紅軍總戰力", sim.LastWavePower[0], 26.55 * 0.85 + 12.75);
                // 藍：10×1.5×3.54＝53.10，剋圓盾 ×1.25＝66.375，＋空手 12.75
                Near("步槍剋圓盾：藍軍總戰力", sim.LastWavePower[1], 53.10 * 1.25 + 12.75);
            }

            Console.WriteLine("-- 場景特化 §2.3 步驟 3 --");
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 10);
                Stock(sim, Faction.Red, 1, 1);    // 圓盾守城
                sim.Z = 15;
                Waves(sim, 1);
                // 紅：10×1×1.77×1.15＝20.355 ＋ 空手 8.5（Z=15 時紅國 0 據點）
                Near("圓盾守城 ×1.15：紅軍總戰力", sim.LastWavePower[0], 10 * 1.77 * 1.15 + 8.5);
            }
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 160);
                Stock(sim, Faction.Red, 3, 1);    // 火砲壓境
                sim.Z = 60;                       // 紅軍 z>55 → 壓境特化
                Waves(sim, 1);
                // 紅：10×1.5×4.48×1.15＝77.28 ＋ 空手 12.75；攻城戰力再把火砲那段 ×1.4
                Near("火砲壓境 ×1.15：紅軍總戰力", sim.LastWavePower[0], 10 * 1.5 * 4.48 * 1.15 + 12.75);
                Near("火砲攻城 ×1.40：紅軍攻城戰力", sim.LastSiegePower[0], 10 * 1.5 * 4.48 * 1.15 * 1.4 + 12.75);
            }
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 310);               // 階段 III
                sim.Z = 30;
                Waves(sim, 1);                    // 先空跑一波，讓據點歸屬依 Z=30 結算（紅 1 個、藍 2 個）
                sim.Z = 30;                       // 再把戰線擺回去（據點不變），才是這一波要量的狀態
                Stock(sim, Faction.Red, 5, 1);    // 魔導雷射：無視據點
                Waves(sim, 1);
                // 紅：雷射 10×2.2×8.75＝192.5（不乘據點）＋ 空手 10×2.2×0.85×1.1＝20.57
                Near("魔導雷射無視據點：紅軍總戰力", sim.LastWavePower[0], 192.5 + 10 * 2.2 * 0.85 * 1.1);
                // 藍：敵方有效據點 2×0.5＝1 → 兩名空手各 18.7×1.1
                Near("魔導雷射讓敵方據點減半：藍軍總戰力", sim.LastWavePower[1], 2 * 10 * 2.2 * 0.85 * 1.1);
            }

            Console.WriteLine("-- 急需願付上限 §3.3 --");
            Eq("步槍（吃緊 0）：一般上限", Balance.CeilingPrice(Blueprints.Get(2), 0), 178);
            Eq("步槍（吃緊 0）：急需上限 +20%", Balance.UrgentCeilingPrice(Blueprints.Get(2), 0), 214);

            Console.WriteLine("-- 急需判定 §3.2 --");
            {
                var sim = new MatchSim(2, 1);
                ExpectUrgent("開局（無敵情）：紅國推線主力", sim, Faction.Red, 0, UrgentReasonTag.PushFront);
                ExpectUrgent("開局（無敵情）：藍國推線主力", sim, Faction.Blue, 0, UrgentReasonTag.PushFront);
            }
            {
                var sim = new MatchSim(2, 1);
                Stock(sim, Faction.Blue, 1, 4);    // 敵方近期 4 面圓盾
                Waves(sim, 2);
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("階段 I 敵方圓盾 ×4 → 急需破盾（鐵劍）", sim, Faction.Red, 0, UrgentReasonTag.AntiShield);
            }
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 160);
                Stock(sim, Faction.Blue, 1, 4);
                Waves(sim, 2);
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("階段 II 敵方圓盾 ×4 → 急需破盾（步槍）", sim, Faction.Red, 2, UrgentReasonTag.AntiShield);
            }
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 310);
                Stock(sim, Faction.Blue, 1, 4);
                Waves(sim, 2);
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("階段 III 敵方圓盾 ×4 → 急需破盾（魔導雷射）", sim, Faction.Red, 5, UrgentReasonTag.AntiShield);
            }
            {
                var sim = new MatchSim(2, 1);
                Stock(sim, Faction.Blue, 0, 4);    // 敵方近期 4 把鐵劍
                Waves(sim, 2);
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("階段 I 敵方全鐵劍 → 克制突擊（圓盾）", sim, Faction.Red, 1, UrgentReasonTag.AntiRush);
            }
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 160);
                Stock(sim, Faction.Blue, 3, 4);    // 敵方近期 4 門火砲
                Waves(sim, 2);
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("階段 II 敵方火砲 ×4 → 反制重火（鐵劍）", sim, Faction.Red, 0, UrgentReasonTag.AntiHeavyFire);
            }
            {
                var sim = new MatchSim(2, 1);
                sim.Z = 15;                         // 紅國被壓到家門口
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("紅國 z≤20 → 守城急需（圓盾）", sim, Faction.Red, 1, UrgentReasonTag.DefendCastle);
            }
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 310);
                Stock(sim, Faction.Blue, 3, 4);    // 敵方重火
                Waves(sim, 2);
                sim.Z = 15;
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("階段 III 紅國 z≤20 且敵方重火 ≥3 → 反制重火（狂暴藥水）", sim, Faction.Red, 4, UrgentReasonTag.AntiHeavyFire);
            }
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 160);
                sim.Z = 80;                         // 紅國壓到敵城門
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("階段 II 紅國 z≥75 → 破城急需（火砲）", sim, Faction.Red, 3, UrgentReasonTag.SiegePush);
                ExpectUrgent("同一時刻藍國 z≥80 → 守城急需（圓盾）", sim, Faction.Blue, 1, UrgentReasonTag.DefendCastle);
            }
            {
                var sim = new MatchSim(2, 1);
                SetPhase(sim, 310);
                Stock(sim, Faction.Blue, 1, 2);    // 敵方近期 2 面圓盾
                Waves(sim, 1);
                sim.Z = 80;
                ForceUrgent(sim, Faction.Red);
                ExpectUrgent("階段 III 破城且敵方圓盾 ≥2 → 破城急需（魔導雷射）", sim, Faction.Red, 5, UrgentReasonTag.SiegePush);
            }

            // ================================================================
            //  v2.5 戰爭市場（規格 v2.5_WarMarket.md §10.1：16 條）
            // ================================================================
            SelfTestWarMarket();

            // ================================================================
            //  v2.7 隱藏個人任務（規格 v2.7_Missions.md §8）
            // ================================================================
            SelfTestMissions();

            Console.WriteLine($"── 自檢結果：{(_fail == 0 ? "全部通過" : _fail + " 項失敗")}");
            return _fail == 0 ? 0 : 1;
        }

        // ================================================================
        //  v2.7 隱藏個人任務：規則自檢
        // ================================================================
        /// <summary>把某位玩家的三張卡換成一張指定卡（測試用），其餘兩位補空白卡。</summary>
        private static void SetCard(MatchSim sim, int playerId, MissionId id, int tier, int need, int need2, int target = -1)
        {
            for (int i = 0; i < sim.Players.Count; i++)
            {
                var st = sim.Players[i].Missions;
                st.Assigned = true;
                st.Cards = i == playerId
                    ? new[] { new MissionCard { Id = (int)id, Tier = tier, Need = need, Need2 = need2, Target = target, Locked = MissionBook.Get((int)id).Locked } }
                    : new MissionCard[0];
            }
        }

        private static int BonusAfterFinish(MatchSim sim, int playerId, int winner)
        {
            sim.Finish(winner);
            return sim.MissionBonusOf(playerId);
        }

        private static void SelfTestMissions()
        {
            Console.WriteLine("-- v2.7 §1 抽卡結構 --");

            // 1. 每人 3 張，而且是 1 易 + 1 中 + 1 難
            {
                var sim = new MatchSim(4, 7);
                sim.AssignMissions();
                bool ok = true;
                string detail = "";
                for (int i = 0; i < sim.Players.Count; i++)
                {
                    var cs = sim.Players[i].Missions.Cards;
                    if (cs == null || cs.Length != 3) { ok = false; detail += $"玩家{i} 張數={(cs == null ? 0 : cs.Length)} "; continue; }
                    for (int k = 0; k < 3; k++)
                        if (cs[k].Tier != k + 1) { ok = false; detail += $"玩家{i} 第{k}張難度={cs[k].Tier} "; }
                }
                Ok("(1) 每人 3 張且為 1易+1中+1難", ok, ok ? "4 人 × 3 張" : detail);
            }

            // 2. 決定性：同一顆種子抽出來的卡逐位相同
            {
                var a = new MatchSim(4, 99); a.AssignMissions();
                var b = new MatchSim(4, 99); b.AssignMissions();
                bool same = true;
                string da = "", db = "";
                for (int i = 0; i < 4; i++)
                    for (int k = 0; k < 3; k++)
                    {
                        var ca = a.Players[i].Missions.Cards[k];
                        var cb = b.Players[i].Missions.Cards[k];
                        da += ca.Id + ":" + ca.Target + " ";
                        db += cb.Id + ":" + cb.Target + " ";
                        if (ca.Id != cb.Id || ca.Target != cb.Target) same = false;
                    }
                Ok("(2) 抽卡決定性（同種子逐位相同）", same, same ? "12 張完全一致" : da + " ≠ " + db);
            }

            // 3. 指定陣營的卡：同一國全域最多 2 張（否則四人一起餵同一邊 → 198 秒速殺）
            {
                int worst = 0;
                bool bad = false;
                for (int seed = 1; seed <= 200; seed++)
                {
                    var sim = new MatchSim(4, seed);
                    sim.AssignMissions();
                    int[] cnt = { 0, 0 };
                    for (int i = 0; i < sim.Players.Count; i++)
                        for (int k = 0; k < sim.Players[i].Missions.Cards.Length; k++)
                        {
                            var c = sim.Players[i].Missions.Cards[k];
                            if (MissionBook.Get(c.Id).TargetKind == 0 && c.Target >= 0 && c.Target < 2) cnt[c.Target]++;
                        }
                    worst = Math.Max(worst, Math.Max(cnt[0], cnt[1]));
                    if (cnt[0] > 2 || cnt[1] > 2) bad = true;
                }
                Ok("(3) 指定陣營卡同國最多 2 張（200 顆種子）", !bad, $"單國最多出現過 {worst} 張");
            }

            // 4. 每個人至少一張「✅ 達成立即鎖定」的卡（不會整局心慌）
            {
                int worst = 99;
                for (int seed = 1; seed <= 100; seed++)
                {
                    var sim = new MatchSim(4, seed);
                    sim.AssignMissions();
                    for (int i = 0; i < sim.Players.Count; i++)
                    {
                        int n = 0;
                        for (int k = 0; k < sim.Players[i].Missions.Cards.Length; k++)
                            if (sim.Players[i].Missions.Cards[k].Locked) n++;
                        worst = Math.Min(worst, n);
                    }
                }
                Ok("(4) 每人至少 1 張 ✅ 鎖定型", worst >= 1, $"最少 {worst} 張");
            }

            Console.WriteLine("-- v2.7 §2 獎金只在結算時計入 --");

            // 5. 對局中獎金一律 0（這是使用者拍板的硬規則：局中經濟一格都不動）
            {
                var sim = new MatchSim(4, 3);
                sim.AssignMissions();
                int midBonus = -1;
                for (int i = 0; i < 400; i++) sim.Update(0.5);      // 跑 200 秒
                midBonus = 0;
                for (int i = 0; i < sim.Players.Count; i++) midBonus += sim.Players[i].Missions.Bonus;
                Ok("(5) 對局中任務獎金 = 0", midBonus == 0, $"t={sim.T:F0}s 時四人獎金合計 {midBonus}");
            }

            // 6. 三段獎金 400 / 800 / 1,600
            Eq("(6) 🟢 易段獎金", Balance.MissionReward(1), 400);
            Eq("(6) 🟡 中段獎金", Balance.MissionReward(2), 800);
            Eq("(6) 🔴 難段獎金", Balance.MissionReward(3), 1600);

            // 7. 門檻邊界：差 1 元不給、剛好達成才給（以「開張」為代表）
            {
                var sim = new MatchSim(2, 5);
                SetCard(sim, 0, MissionId.OpenForBusiness, 1, 8000, 0);
                sim.Players[0].Missions.Revenue = 7999;
                Eq("(7) 差 1G 不給", BonusAfterFinish(sim, 0, 0), 0);

                var sim2 = new MatchSim(2, 5);
                SetCard(sim2, 0, MissionId.OpenForBusiness, 1, 8000, 0);
                sim2.Players[0].Missions.Revenue = 8000;
                Eq("(7) 剛好 8,000G 給 400G", BonusAfterFinish(sim2, 0, 0), 400);
            }

            // 8. 曝光 → 「黑心商人／假貨大王」失敗（賣了 20 件假貨但被抓過）
            {
                var sim = new MatchSim(2, 5);
                SetCard(sim, 0, MissionId.FakeKing, 3, 20, 0);
                sim.Players[0].Missions.FakeSold = 25;
                sim.Players[0].Missions.ExposureCount = 1;
                Eq("(8) 假貨 25 件但被曝光過 → 0", BonusAfterFinish(sim, 0, 0), 0);

                var sim2 = new MatchSim(2, 5);
                SetCard(sim2, 0, MissionId.FakeKing, 3, 20, 0);
                sim2.Players[0].Missions.FakeSold = 25;
                Eq("(8) 假貨 25 件且沒被曝光 → 1,600", BonusAfterFinish(sim2, 0, 0), 1600);
            }

            // 9. 停戰（沒有勝方）→ 所有「勝方債券／欽定勝方／兩面派」一律失敗
            {
                var sim = new MatchSim(2, 5);
                SetCard(sim, 0, MissionId.HeavyBet, 3, 10, 0);
                sim.Players[0].Bonds[0] = 12;
                Eq("(9) 停戰 → 重注失敗", BonusAfterFinish(sim, 0, -1), 0);

                var sim2 = new MatchSim(2, 5);
                SetCard(sim2, 0, MissionId.HeavyBet, 3, 10, 0);
                sim2.Players[0].Bonds[0] = 12;
                Eq("(9) 紅國勝＋12 張紅債 → 1,600", BonusAfterFinish(sim2, 0, 0), 1600);
            }

            // 10. 指定陣營：賣錯國不算
            {
                var sim = new MatchSim(2, 5);
                SetCard(sim, 0, MissionId.TargetFaction, 2, 10000, 0, 1);   // 指定藍國
                sim.Players[0].Volume[0] = 12000;                            // 全賣給紅國
                Eq("(10) 指定藍國但全賣紅國 → 0", BonusAfterFinish(sim, 0, 0), 0);

                var sim2 = new MatchSim(2, 5);
                SetCard(sim2, 0, MissionId.TargetFaction, 2, 10000, 0, 1);
                sim2.Players[0].Volume[1] = 12000;
                Eq("(10) 指定藍國且賣 12,000G → 800", BonusAfterFinish(sim2, 0, 0), 800);
            }

            // 11. 兩面派：勝方必須是「賣得比較少」的那一國（差 ≥5,000G）
            {
                var sim = new MatchSim(2, 5);
                SetCard(sim, 0, MissionId.DoubleDealer, 3, 5000, 0);
                sim.Players[0].Volume[0] = 12000;   // 紅國賣得多
                sim.Players[0].Volume[1] = 4000;    // 藍國賣得少
                Eq("(11) 紅國勝（賣多的那國）→ 兩面派失敗", BonusAfterFinish(sim, 0, 0), 0);

                var sim2 = new MatchSim(2, 5);
                SetCard(sim2, 0, MissionId.DoubleDealer, 3, 5000, 0);
                sim2.Players[0].Volume[0] = 12000;
                sim2.Players[0].Volume[1] = 4000;
                Eq("(11) 藍國勝（賣少的那國）→ 1,600", BonusAfterFinish(sim2, 0, 1), 1600);
            }

            // 12. 包場王：兩個條件都要（次數 ＋ 包場期間成交件數）
            {
                var sim = new MatchSim(2, 5);
                SetCard(sim, 0, MissionId.ExclusiveKing, 3, 2, 12);
                sim.Players[0].Missions.ExclWins = 2;
                sim.Players[0].Missions.ExclSales = 11;
                Eq("(12) 包場 2 次但成交 11 件 → 0", BonusAfterFinish(sim, 0, 0), 0);

                var sim2 = new MatchSim(2, 5);
                SetCard(sim2, 0, MissionId.ExclusiveKing, 3, 2, 12);
                sim2.Players[0].Missions.ExclWins = 2;
                sim2.Players[0].Missions.ExclSales = 12;
                Eq("(12) 包場 2 次且成交 12 件 → 1,600", BonusAfterFinish(sim2, 0, 0), 1600);
            }

            // 13. 名次 = 交易財富 ＋ 任務獎金（獎金可以翻盤，但只管錢）
            {
                var sim = new MatchSim(2, 5);
                SetCard(sim, 1, MissionId.OpenForBusiness, 3, 0, 0);   // 門檻 0 → 必定達成 2,400G
                sim.Players[0].Cash = 5000;
                sim.Players[1].Cash = 3600;
                sim.Finish(0);
                bool ok = sim.FinalRanking.Length == 2 && sim.FinalRanking[0] == 1;
                Ok("(13) 3,600G+1,600G 任務 > 5,000G → 第 1 名換人", ok,
                   $"名次 {string.Join(",", sim.FinalRanking)}（交易 {sim.TradeWealthOf(1)} + 任務 {sim.MissionBonusOf(1)}）");
            }

            // 14. 「讓人眼紅」判的是交易排名（不含獎金），不會自己把自己推進最後一名
            {
                var sim = new MatchSim(3, 5);
                SetCard(sim, 0, MissionId.TargetLast, 3, 1, 0, 2);      // 針對玩家 2
                for (int i = 0; i < 3; i++) sim.Players[i].Missions.Assigned = true;
                sim.Players[0].Missions.Cards = new[] { new MissionCard { Id = (int)MissionId.TargetLast, Tier = 3, Need = 1, Target = 2, Locked = false } };
                sim.Players[1].Missions.Cards = new MissionCard[0];
                sim.Players[2].Missions.Cards = new MissionCard[0];
                sim.Players[0].Cash = 9000;
                sim.Players[1].Cash = 7000;
                sim.Players[2].Cash = 1000;
                sim.Finish(0);
                Eq("(14) 指定的人最後一名 → 1,600", sim.MissionBonusOf(0), 1600);
            }

            Console.WriteLine("-- v2.7 §3 關掉開關 = 與 v2.6 逐位一致 --");
            {
                bool old = Balance.EnableMissions;
                var on = RunOne(4, new[] { "weaker", "weaker", "weaker", "weaker" }, 1);
                Balance.EnableMissions = false;
                var off = RunOne(4, new[] { "weaker", "weaker", "weaker", "weaker" }, 1);
                Balance.EnableMissions = old;
                bool same = Math.Abs(on.EndTime - off.EndTime) < 1e-9 && on.Revenue == off.Revenue && on.Sold == off.Sold;
                Ok("(15) 任務開/關 → 對局逐位相同", same,
                   $"開 {on.EndTime:F0}s/{on.Sold}件/{on.Revenue:N0}G　關 {off.EndTime:F0}s/{off.Sold}件/{off.Revenue:N0}G");
            }
        }

        // ================================================================
        //  v2.7 量測（--missions）：任務獎金佔最終財富多少、各段達成率
        // ================================================================
        private static void RunMissionMeasure()
        {
            Console.WriteLine("=== v2.7 任務量測（4 人正常局 × 8 個種子）===");
            double sumShare = 0; int n = 0;
            int[] doneTier = new int[4]; int[] totalTier = new int[4];
            int flips = 0, matches = 0;
            for (int seed = 1; seed <= 8; seed++)
            {
                var sim = new MatchSim(4, seed);
                var bots = new List<Bot>();
                for (int i = 0; i < 4; i++) bots.Add(new Bot(i, "weaker"));
                while (sim.Running && sim.T < 700)
                {
                    for (int i = 0; i < bots.Count; i++) bots[i].Tick(sim);
                    sim.Update(0.05);
                    sim.DrainEvents();
                }
                // 交易排名 vs 含任務的名次
                long tradeBest = long.MinValue; int tradeTop = -1;
                long totalBest = long.MinValue; int totalTop = -1;
                for (int i = 0; i < 4; i++)
                {
                    long trade = sim.TradeWealthOf(i);
                    long total = sim.TotalScoreOf(i);
                    if (trade > tradeBest) { tradeBest = trade; tradeTop = i; }
                    if (total > totalBest) { totalBest = total; totalTop = i; }
                    sumShare += totalBest <= 0 ? 0 : (double)sim.MissionBonusOf(i) / Math.Max(1, total);
                    n++;
                    var st = sim.Players[i].Missions;
                    for (int k = 0; k < st.Cards.Length; k++)
                    {
                        totalTier[st.Cards[k].Tier]++;
                        cardTotal[st.Cards[k].Id]++;
                        if (st.Cards[k].Done) { doneTier[st.Cards[k].Tier]++; cardDone[st.Cards[k].Id]++; }
                    }
                }
                if (totalTop != tradeTop) flips++;
                matches++;
                Console.WriteLine($"  seed {seed}：結束 {sim.T,5:F0}s　交易冠軍 {tradeTop}（{tradeBest:N0}G）　含任務冠軍 {totalTop}（{totalBest:N0}G）"
                                  + $"　任務獎金合計 {BonusSum(sim):N0}G");
            }
            Console.WriteLine($"  ── 任務獎金佔最終財富：{(n > 0 ? sumShare / n * 100 : 0):F1}%");
            Console.WriteLine($"  ── 各段達成率：🟢 {Rate(doneTier[1], totalTier[1])}　🟡 {Rate(doneTier[2], totalTier[2])}　🔴 {Rate(doneTier[3], totalTier[3])}");
            Console.WriteLine($"  ── 名次被任務翻盤的場次：{flips}/{matches}");
            Console.WriteLine("  ── 逐卡達成（抽到次數 / 達成次數）：");
            for (int id = 0; id < MissionBook.All.Length; id++)
            {
                if (cardTotal[id] == 0) continue;
                Console.WriteLine($"     {MissionNamePlain(id),-14} 段{MissionBook.Get(id).Tier}  {cardDone[id],3}/{cardTotal[id],3}（{(double)cardDone[id] / cardTotal[id] * 100,3:F0}%）");
            }
            Console.WriteLine();
        }

        private static readonly int[] cardTotal = new int[MissionBook.All.Length];
        private static readonly int[] cardDone = new int[MissionBook.All.Length];

        private static string MissionNamePlain(int id)
        {
            var d = MissionBook.Get(id);
            return d.NameKey;
        }

        private static long BonusSum(MatchSim sim)
        {
            long s = 0;
            for (int i = 0; i < sim.Players.Count; i++) s += sim.MissionBonusOf(i);
            return s;
        }

        private static string Rate(int done, int total)
        {
            if (total <= 0) return "n/a";
            return $"{done}/{total}（{(double)done / total * 100:F0}%）";
        }

        // ---------------------------------------------------------------- v2.5
        private static MatchSim V25Sim(int players = 2, int seed = 1)
        {
            var sim = new MatchSim(players, seed);
            for (int i = 0; i < sim.Players.Count; i++) sim.Players[i].Cash = 99999;
            return sim;
        }

        private static void SelfTestWarMarket()
        {
            Console.WriteLine("-- v2.5 §3 軍費注資 --");

            // 1. 連注價格階梯：250 / 400 / 550 / 700 / 700（stack 封頂）
            {
                var sim = V25Sim();
                int[] want = { 250, 400, 550, 700, 700 };
                var got = new int[5];
                for (int i = 0; i < 5; i++)
                {
                    sim.T = i * 21;                       // 避開 20 秒個人冷卻
                    got[i] = sim.FundCostFor(Faction.Red, Balance.FundItemMorale);
                    sim.DoFundWar(0, Faction.Red, Balance.FundItemMorale);
                }
                Ok("(1) 連注價格階梯", string.Join("/", got) == string.Join("/", want),
                   $"得到 {string.Join("/", got)}，預期 {string.Join("/", want)}");
            }

            // 2. 增益結束後未滿 30 秒仍算連注；滿 30 秒回到基礎價
            {
                var sim = V25Sim();
                sim.DoFundWar(0, Faction.Red, Balance.FundItemMorale);   // 250，生效到 60，90 秒前算連注
                sim.T = 89;
                int mid = sim.FundCostFor(Faction.Red, Balance.FundItemMorale);
                sim.T = 91;
                int after = sim.FundCostFor(Faction.Red, Balance.FundItemMorale);
                Ok("(2) 連注降階窗口 30 秒", mid == 400 && after == 250,
                   $"增益結束後 29 秒 = {mid}（預期 400）、31 秒 = {after}（預期 250）");
            }

            // 3+4. 效果不疊加（連注兩次軍餉倍率仍是 ×1.10）＋ 逐兵硬算
            {
                var a = V25Sim();   // 有軍餉
                var b = V25Sim();   // 無軍餉
                Stock(a, Faction.Red, 0, 2); Stock(a, Faction.Blue, 0, 2);
                Stock(b, Faction.Red, 0, 2); Stock(b, Faction.Blue, 0, 2);
                a.DoFundWar(0, Faction.Red, Balance.FundItemMorale);
                a.T = 21;
                a.DoFundWar(0, Faction.Red, Balance.FundItemMorale);     // 第二次連注
                Ok("(3) 連注不疊加倍率", a.FundStack[0] == 2 && a.FundActive(Faction.Red, Balance.FundItemMorale),
                   $"stack={a.FundStack[0]}（預期 2）、生效中={a.FundActive(Faction.Red, Balance.FundItemMorale)}");
                Waves(a, 1);
                Waves(b, 1);
                Near("(4) 軍餉逐兵硬算（2 兵鐵劍、相位 I、無據點）", a.LastWavePower[0], 27.5);
                Near("(4b) 無軍餉對照", b.LastWavePower[0], 25.0);
            }

            // 5. 城防：瞬間 +8%、每波 +1.5%
            {
                var sim = V25Sim();
                sim.Hp[0] = sim.HpMax[0] * 0.5;
                sim.DoFundWar(0, Faction.Red, Balance.FundItemFortify);
                double afterInstant = sim.Hp[0] / sim.HpMax[0];
                Waves(sim, 1);      // 一波（Z=50，不會被攻城）
                double afterWave = sim.Hp[0] / sim.HpMax[0];
                Ok("(5) 城防瞬間 +8% 且每波 +1.5%",
                   Math.Abs(afterInstant - 0.58) < 1e-6 && Math.Abs(afterWave - 0.595) < 1e-6,
                   $"瞬間 {afterInstant:0.###}（預期 0.58）、一波後 {afterWave:0.###}（預期 0.595）");
            }

            // 6. 城防不能阻止該波城破（判定在補血之前）
            {
                var sim = V25Sim();
                sim.Z = 96;                       // 紅國壓到藍國城門
                Stock(sim, Faction.Red, 3, 4);    // 4 門火砲
                sim.DoFundWar(0, Faction.Blue, Balance.FundItemFortify);
                sim.Hp[1] = 1;                    // 注資的瞬間補血已經算完，這裡才是「剩 1 血」
                Waves(sim, 1);
                Ok("(6) 城防不能阻止城破", !sim.Running && sim.WinnerFaction == 0,
                   $"Running={sim.Running}、勝方={sim.WinnerFaction}（預期結束且紅國勝）");
            }

            // 7. 徵兵令：多 1 兵且多吃 1 件；空手時仍照樣多 1 名空手兵
            {
                var withLevy = V25Sim();
                Stock(withLevy, Faction.Red, 0, 3);
                withLevy.DoFundWar(0, Faction.Red, Balance.FundItemLevy);
                Waves(withLevy, 1);
                var noLevy = V25Sim();
                Stock(noLevy, Faction.Red, 0, 3);
                Waves(noLevy, 1);
                Ok("(7) 徵兵令多吃 1 件庫存",
                   withLevy.Arsenal[0].Count == 0 && noLevy.Arsenal[0].Count == 1,
                   $"有徵兵剩 {withLevy.Arsenal[0].Count} 件（預期 0）、無徵兵剩 {noLevy.Arsenal[0].Count} 件（預期 1）");

                var empty = V25Sim();
                empty.DoFundWar(0, Faction.Red, Balance.FundItemLevy);
                Waves(empty, 1);
                Near("(7b) 空手時多一名空手兵（3 × 10 × 0.85）", empty.LastWavePower[0], 25.5);
            }

            Console.WriteLine("-- v2.5 §4 破壞合約 --");

            // 8. 斷糧道：預算 ×0.60，且願付單價上限不變
            {
                var cut = V25Sim();
                cut.DoWarSabotage(0, Balance.WSabItemCutSupply, Faction.Blue);
                for (int i = 0; i < 24; i++) cut.Update(0.5);      // 12 秒 → 預算累積到上限
                var free = V25Sim();
                for (int i = 0; i < 24; i++) free.Update(0.5);
                double ratio = free.AiBudget[1] <= 0 ? 0 : cut.AiBudget[1] / free.AiBudget[1];
                Ok("(8) 斷糧道預算 ×0.60", Math.Abs(ratio - 0.60) < 0.02,
                   $"預算比 {ratio:0.###}（預期 0.60）；藍國上限 63G={Balance.CeilingPrice(Blueprints.Get(2), cut.Distress(Faction.Blue))}（與斷糧無關）");
            }

            // 9. 炸軍械庫：只炸該國軍備庫，不動玩家倉庫
            {
                var sim = V25Sim();
                Stock(sim, Faction.Blue, 2, 5);
                sim.Players[0].Materials[0] = 10;
                sim.DoStartCraft(0, 0, false);
                sim.T = 5; sim.Update(0.1);                        // 讓鍛造完成（鐵劍 3 秒）
                int wh = sim.Players[0].WarehouseTotal();
                sim.DoWarSabotage(0, Balance.WSabItemRaidArsenal, Faction.Blue);
                Ok("(9) 炸軍械庫燒 3 件且不動玩家倉庫",
                   wh == 1 && sim.Arsenal[1].Count == 2 && sim.Players[0].WarehouseTotal() == wh,
                   $"藍國庫存 {sim.Arsenal[1].Count}（預期 2）、玩家倉庫 {sim.Players[0].WarehouseTotal()}（預期 {wh}，鍛造 1 件）");
            }

            // 10. 賄賂守將：該國據點加成歸零；敵方雷射減半照算
            {
                var bribe = V25Sim();
                var plain = V25Sim();
                for (int s = 0; s < 2; s++)
                {
                    var sim = s == 0 ? bribe : plain;
                    sim.Outposts[0] = 2; sim.Outposts[1] = 2; sim.Outposts[2] = 2;   // 藍國佔 3 座
                    Stock(sim, Faction.Red, 5, 1);                                    // 紅國 1 把魔導雷射 → 藍國有效據點減半
                    Stock(sim, Faction.Blue, 0, 2);
                }
                bribe.DoWarSabotage(0, Balance.WSabItemBribeGuard, Faction.Blue);
                Waves(bribe, 1);
                Waves(plain, 1);
                // 無賄將：藍國 outpostMul = 1 + 0.1×(3×0.5) = 1.15；藍國第 2 兵對空手兵再 ×1.25
                //   → 12.5×1.15 + 12.5×1.25×1.15 = 14.375 + 17.96875 = 32.34375
                Near("(10) 賄賂守將消掉據點加成（敵方雷射減半仍照算）", plain.LastWavePower[1], 32.34375);
                Near("(10b) 被賄後藍國戰力（據點歸 0，仍是 28.125）", bribe.LastWavePower[1], 28.125);
            }

            Console.WriteLine("-- v2.5 §5 獨家供應權 --");

            // 11. 拍賣：最高價得標；非得標者的訂單不成交但留在市場；得標者上限 ×1.15
            {
                var sim = V25Sim(3, 7);
                sim.Players[0].Materials[0] = 10; sim.Players[1].Materials[0] = 10;
                sim.DoStartCraft(0, 0, false); sim.DoStartCraft(1, 0, false);   // 鐵劍 3 秒
                sim.T = 90; sim.Update(0.05);                       // 開拍（紅、藍兩個標的）
                bool opened = sim.AuctionOf(Faction.Red) != null && sim.AuctionOf(Faction.Blue) != null;
                string err = sim.DoBidExclusive(0, Faction.Red, 800);
                string err2 = sim.DoBidExclusive(1, Faction.Red, 600);
                sim.T = 95; sim.Update(0.1);                        // 鍛造完成（這時還沒結標）
                Ok("(11) 拍賣開標且最高價得標",
                   opened && err == null && err2 == null && sim.AuctionOf(Faction.Red) != null,
                   $"開標={opened}、出價錯誤={err ?? "-"}/{err2 ?? "-"}、拍賣仍在={sim.AuctionOf(Faction.Red) != null}");

                // 11b：在「拍賣還沒結標」時掛單（那時還沒有獨家權），結標後
                //   得標者的 65G 賣得掉（一般上限 63G、包場上限 72G），他人的單必須留在市場上。
                var it0 = sim.Players[0].Items.Find(i => i.Owner == 0 && !i.InArsenal);
                var it1 = sim.Players[1].Items.Find(i => i.Owner == 1 && !i.InArsenal);
                string l0 = it0 == null ? "no item" : sim.DoListOrder(0, it0.Id, Faction.Red, 65);
                string l1 = it1 == null ? "no item" : sim.DoListOrder(1, it1.Id, Faction.Red, 65);
                sim.T = 103; sim.Update(0.05);                      // 結標 → 玩家 0 拿到紅國獨家權
                bool won = sim.ExclOwner[0] == 0 && sim.ExclLeft[0] > sim.T;
                string l2 = it1 == null ? "no item" : sim.DoListOrder(1, it1.Id, Faction.Red, 60);   // 包場後再掛 → 應被擋
                for (int i = 0; i < 20; i++) sim.Update(0.5);        // 10 秒 = 3 次以上採購
                int sold0 = sim.Players[0].Volume[0];
                int sold1 = sim.Players[1].Volume[0];
                int left1 = 0;
                for (int i = 0; i < sim.Orders.Count; i++) if (sim.Orders[i].Seller == 1) left1++;
                Ok("(11b) 包場期間只有得標者成交、他人的單不成交但留在市場",
                   won && l0 == null && l1 == null && sold0 == 65 && sold1 == 0 && left1 == 1,
                   $"得標者=玩家 0（{won}）、結標前掛單={l0 ?? "OK"}/{l1 ?? "OK"}、得標者成交 {sold0}G（預期 65）、他人成交 {sold1}G（預期 0）、他人留存 {left1} 張（預期 1）");
                Ok("(11c) 包場期間他人掛該國新單直接被擋", l2 == "exclusive", $"得到 {l2 ?? "-"}（預期 exclusive）");

                // 12. 得標者被該國黑名單 → 獨家權立即失效
                sim.Players[0].BlacklistUntil[0] = sim.T + 30;
                sim.Update(0.05);
                Ok("(12) 得標者被黑名單 → 獨家權失效", !sim.ExclActive(Faction.Red) && sim.ExclOwner[0] < 0,
                   $"ExclActive={sim.ExclActive(Faction.Red)}、得標者={sim.ExclOwner[0]}（預期 -1）");
            }

            Console.WriteLine("-- v2.5 §10.1 其餘 --");

            // 13. 匿名：注資／破壞事件的 A 欄是陣營，不是玩家 id
            {
                var sim = V25Sim();
                sim.DrainEvents();
                sim.DoFundWar(0, Faction.Blue, Balance.FundItemMorale);   // 玩家 0 注資藍國（陣營 1）
                bool okFund = false, okWsab = false;
                foreach (var e in sim.DrainEvents())
                    if (e.Kind == "fund" && e.A == 1 && e.B == Balance.FundItemMorale) okFund = true;
                sim.DoWarSabotage(0, Balance.WSabItemCutSupply, Faction.Blue);
                foreach (var e in sim.DrainEvents())
                    if (e.Kind == "wsab" && e.A == 1 && e.B == Balance.WSabItemCutSupply) okWsab = true;
                Ok("(13) 注資／破壞事件不含玩家 id（A 欄是陣營）", okFund && okWsab,
                   $"fund 匿名={okFund}、wsab 匿名={okWsab}（玩家 id 0 ≠ 陣營 1，可區分）");
            }

            // 14. 最後 30 秒禁止干預
            {
                var sim = V25Sim();
                sim.T = 575;
                string f = sim.DoFundWar(0, Faction.Red, Balance.FundItemMorale);
                string w = sim.DoWarSabotage(0, Balance.WSabItemCutSupply, Faction.Blue);
                string x = sim.DoBidExclusive(0, Faction.Red, 400);
                Ok("(14) 最後 30 秒一律 too late", f == "too late" && w == "too late" && x == "too late",
                   $"注資={f}、破壞={w}、出價={x}");
            }

            // 15. 冷卻互相獨立：暗算冷卻中仍可注資、注資冷卻中仍可暗算
            {
                var sim = V25Sim();
                sim.DoFundWar(0, Faction.Red, Balance.FundItemMorale);
                string sabo = sim.DoSabotage(0, 2, 1, Faction.Red);       // 散播謠言（不需目標）
                string fund2 = sim.DoFundWar(0, Faction.Red, Balance.FundItemMorale);
                Ok("(15) 注資與暗算冷卻互不影響", sabo == null && fund2 == "cooldown",
                   $"冷卻中仍可暗算={sabo ?? "OK"}、注資再按={fund2}（預期 cooldown）");
            }

            // 16. 回歸：新系統沒人使用時，對局結果與 v2.4 完全一致
            {
                bool m = Balance.EnableWarMarket, a1 = Balance.EnableFund, a2 = Balance.EnableWarSabotage, a3 = Balance.EnableExclusive;
                var modes = new[] { "weaker", "weaker", "weaker", "weaker" };
                Balance.EnableWarMarket = true;
                var on = RunOne(4, modes, 1);
                Balance.EnableWarMarket = false;
                var off = RunOne(4, modes, 1);
                Balance.EnableWarMarket = m; Balance.EnableFund = a1; Balance.EnableWarSabotage = a2; Balance.EnableExclusive = a3;
                Ok("(16) 開關全關 = v2.4 逐位一致",
                   Math.Abs(on.EndTime - off.EndTime) < 1e-9 && on.Sold == off.Sold && on.Revenue == off.Revenue,
                   $"開 {on.EndTime:0}s/{on.Sold}件/{on.Revenue:N0}G　關 {off.EndTime:0}s/{off.Sold}件/{off.Revenue:N0}G");
                Ok("(16b) 4 人正常局仍在 480–570 秒", on.EndTime >= 480 && on.EndTime <= 570,
                   $"得到 {on.EndTime:0}s（v2.4 基準 543s）");
            }
        }

        private static UrgentResult MeasureUrgent(int players, int seeds, bool detail = false)
        {
            var r = new UrgentResult();
            for (int s = 0; s < seeds; s++)
            {
                var sim = new MatchSim(players, s + 1);
                var bots = new List<Bot>();
                for (int i = 0; i < players; i++)
                {
                    var b = new Bot(i, i == 0 ? "hunter" : "weaker");
                    // 模擬器本身是決定性的（亂數只用於炸膛與暗標抽籤，這些 Bot 不碰），
                    // 所以用「第 s 個種子讓追單型在不同的時刻第一次看徽章」來取樣時機差異，
                    // 否則 10 個種子會跑出完全一樣的數字（等於只做了 1 次實驗）。
                    if (i == 0) b.LookPhase = s * 2.0;
                    bots.Add(b);
                }
                long[] rev = new long[players];
                while (sim.Running && sim.T < 700)
                {
                    for (int i = 0; i < bots.Count; i++) bots[i].Tick(sim);
                    sim.Update(0.05);
                    foreach (var e in sim.DrainEvents())
                        if (e.Kind == "sale" && e.A >= 0 && e.A < players) rev[e.A] += e.C;
                }
                long reg = 0;
                for (int i = 1; i < players; i++) reg += rev[i];
                double regAvg = reg / (double)(players - 1);
                double ratio = regAvg <= 0 ? 0 : (rev[0] - regAvg) / regAvg * 100.0;
                if (detail)
                    Console.WriteLine($"  種子 {s + 1,2}：結束 {sim.T,5:F0}s　追單 {rev[0],8:N0}G　常規平均 {regAvg,8:N0}G　差距 {ratio,7:F1}%");
                r.ratio += ratio; r.hunter += rev[0]; r.reg += regAvg; r.seconds += sim.T;
                if (ratio >= 10.0 && ratio <= 25.0) r.pass++;
            }
            r.ratio /= seeds; r.hunter /= seeds; r.reg /= seeds; r.seconds /= seeds;
            return r;
        }

        /// <summary>
        /// v2.4 §6.2 第 8 種情境：追單型 Bot 的平均總營收必須比 3 個常規 Bot 的平均高 10%～25%。
        /// </summary>
        private static void RunUrgentScenario(string title, int players, int seeds)
        {
            Console.WriteLine("=== " + title + " ===");
            Console.WriteLine($"  （追單型的觀察→反應延遲 {Bot.HunterLag:F0} 秒；可用 --lag=<秒> 調整、--sweep 看敏感度）");
            var r = MeasureUrgent(players, seeds, true);
            string verdict = r.ratio >= 10.0 && r.ratio <= 25.0 ? "PASS" : "FAIL";
            Console.WriteLine($"  ── 平均差距 {r.ratio:F1}%（標準 10%～25%）→ {verdict}　追單 {r.hunter:N0}G　常規平均 {r.reg:N0}G　平均結束 {r.seconds:F0}s");
            Console.WriteLine($"  （10 場裡有 {r.pass} 場單場落在 10%～25%；驗收標準看的是平均值，不是單場）");
            Console.WriteLine();
        }

        private static void Trace(string title, int players, string[] modes, int seed)
        {
            var sim = new MatchSim(players, seed);
            var bots = new List<Bot>();
            for (int i = 0; i < players; i++) bots.Add(new Bot(i, modes[i]));
            Console.WriteLine("=== " + title + " ===");
            Console.WriteLine("   t     z   紅HP%  藍HP%  紅吃緊 藍吃緊  紅預算 藍預算  紅兵庫 藍兵庫  累計成交  掛單 倉庫 鍛造 現金P0 料P0");
            double next = 0; int sold = 0;
            while (sim.Running && sim.T < 700)
            {
                for (int i = 0; i < bots.Count; i++) bots[i].Tick(sim);
                sim.Update(0.05);
                foreach (var e in sim.DrainEvents()) if (e.Kind == "sale") sold++;
                if (sim.T >= next)
                {
                    next += 20;
                    int wh = 0;
                    for (int i = 0; i < sim.Players.Count; i++) wh += sim.Players[i].WarehouseTotal();
                    var p0 = sim.Players[0];
                    Console.WriteLine($"  {sim.T,5:F0} {sim.Z,5:F1} {sim.HpRatio(Faction.Red) * 100,6:F0} {sim.HpRatio(Faction.Blue) * 100,6:F0} {sim.Distress(Faction.Red),7:F2} {sim.Distress(Faction.Blue),7:F2} {sim.AiBudget[0],7:F0} {sim.AiBudget[1],7:F0} {sim.Arsenal[0].Count,7} {sim.Arsenal[1].Count,7} {sold,9} {sim.Orders.Count,5} {wh,4} {p0.Crafts.Count,4} {p0.Cash,6} {p0.Materials[0]}/{p0.Materials[1]}/{p0.Materials[2]}");
                }
            }
            Console.WriteLine($"  → 結束 {sim.T:F0}s 勝方 {(sim.WinnerFaction < 0 ? "停戰" : (sim.WinnerFaction == 0 ? "紅國" : "藍國"))}");
        }

        // ====================================================================
        //  v2.5：量「正常局面下玩家手上有多少現金」→ 決定獨家供應權的起拍時間與底價
        // ====================================================================
        private static void ProbeCash()
        {
            Console.WriteLine("=== 探針：4 人正常局，每個時間點各玩家手上的現金 ===");
            Console.WriteLine("   （Bot 會把現金全部再投入生產，所以這是「現金下限」；真人通常留得比這多）");
            var sim = new MatchSim(4, 1);
            var bots = new List<Bot>();
            for (int i = 0; i < 4; i++) bots.Add(new Bot(i, "weaker"));
            double[] marks = { 90, 150, 210, 270, 330, 390, 450, 510 };
            int next = 0;
            while (sim.Running && sim.T < 700)
            {
                for (int i = 0; i < bots.Count; i++) bots[i].Tick(sim);
                sim.Update(0.05);
                sim.DrainEvents();
                if (next < marks.Length && sim.T >= marks[next])
                {
                    var cs = new List<string>();
                    for (int i = 0; i < sim.Players.Count; i++) cs.Add(sim.Players[i].Cash.ToString("N0"));
                    Console.WriteLine($"   t={sim.T,5:F0}s　現金 {string.Join(" / ", cs)}");
                    next++;
                }
            }
            Console.WriteLine();
        }

        // ====================================================================
        //  v2.5：量「包下某國 90 秒」到底值多少錢（收入通道 vs 削弱通道）
        // ====================================================================
        private static void ProbeExclusive()
        {
            Console.WriteLine("=== 探針：包下紅國 90 秒的實際效果（階段 II，每人 12 件鐵劍、掛滿 6 張就補） ===");
            for (int withExcl = 0; withExcl <= 1; withExcl++)
            {
                var sim = new MatchSim(4, 1);
                sim.T = 180; sim.Update(0.05);          // 進入階段 II（每波預算 140）
                for (int i = 0; i < 4; i++)
                    for (int k = 0; k < 12; k++)
                        sim.Players[i].Items.Add(new Item { Id = 900000 + i * 100 + k, BlueprintId = 0, Owner = i });

                int soldRed = 0, soldRedInWindow = 0;
                long[] rev = new long[4];
                double t0 = sim.T;
                double window = Balance.ExclDuration;
                int tick = 0;
                int shown = 0;
                while (sim.Running && sim.T < t0 + 90)
                {
                    // 每 1 秒把掛單補到 6 張（模擬真人邊做邊賣）
                    if (tick++ % 20 == 0)
                        for (int i = 0; i < 4; i++)
                        {
                            int mine = 0;
                            for (int j = 0; j < sim.Orders.Count; j++) if (sim.Orders[j].Seller == i) mine++;
                            if (mine >= Balance.MaxOrders) continue;
                            for (int k = 0; k < sim.Players[i].Items.Count && mine < Balance.MaxOrders; k++)
                            {
                                var it = sim.Players[i].Items[k];
                                if (it.Owner != i || it.InArsenal || sim.IsItemBusy(it.Id)) continue;
                                if (sim.DoListOrder(i, it.Id, Faction.Red, 63) == null) mine++;
                            }
                        }
                    if (withExcl == 1 && sim.ExclOwner[0] < 0 && sim.T > t0) { sim.ExclOwner[0] = 0; sim.ExclLeft[0] = t0 + window; }
                    sim.Update(0.05);
                    foreach (var e in sim.DrainEvents())
                        if (e.Kind == "sale" && e.B == 0)
                        {
                            soldRed++; rev[e.A] += e.C;
                            if (sim.T <= t0 + window) soldRedInWindow++;
                            if (withExcl == 1 && e.A != 0 && shown < 3 && sim.T <= t0 + window)
                            {
                                Console.WriteLine($"     ⚠ 包場期間的非得標者成交：t={sim.T:0.0}s 賣家 P{e.A} 價 {e.C}G");
                                shown++;
                            }
                        }
                }
                string per = "";
                for (int i = 0; i < 4; i++) per += $" P{i}:{rev[i]:N0}G";
                Console.WriteLine($"  {(withExcl == 1 ? "有包場（P0 包下紅國）" : "無包場（四人一起賣）")}：" +
                                  $"紅國共買 {soldRed,3} 件／{rev[0] + rev[1] + rev[2] + rev[3],6:N0}G" +
                                  $"（其中包場窗口 {window:0}s 內 {soldRedInWindow,3} 件）　{per}");
            }
            Console.WriteLine("  → 收入通道 = P0 收入差；削弱通道 = 紅國總進貨件數下降（等於間接削弱該國）");
            Console.WriteLine();
        }

        // ====================================================================
        //  v2.5 §10.2 對局情境（紅線檢查）
        // ====================================================================
        private static void RunV25All()
        {
            Console.WriteLine("=== v2.5 §10.2 對局情境（紅線檢查）===");
            RunV25("① 4 人正常（沒人用戰爭市場）", new[] { "weaker", "weaker", "weaker", "weaker" }, 5, 480, 570, 0);
            RunV25("② 4 人：1 個激進干預 vs 3 個正常賣", new[] { "w:weaker", "weaker", "weaker", "weaker" }, 5, 300, 600, 1.5);
            RunV25("③ 4 人：全員只干預、不賣武器", new[] { "w:idle", "w:idle", "w:idle", "w:idle" }, 3, 480, 600, 0);
            RunV25("④ 4 人：全員會用戰爭市場（含狂搶獨家）", new[] { "w:weaker", "w:weaker", "w:weaker", "w:weaker" }, 5, 300, 600, 1.5);
            RunV25AB("⑤ 4 人全員賣假貨：開戰爭市場 vs 關戰爭市場（A/B）", new[] { "w:fake", "w:fake", "w:fake", "w:fake" }, 3);
        }

        /// <summary>
        /// A/B 對比：同一個 Bot 組合，一次開戰爭市場、一次全關。
        /// 用途：「全員賣假貨」這種本來就極端的局面，財富差距來自炸膛曝光的亂數，
        /// 用「干預者/其他」的倍率去判它會誤導（v2.5 第一次跑就踩到：ratio 1.92 卻與新系統無關）。
        /// </summary>
        private static void RunV25AB(string title, string[] modes, int seeds)
        {
            Console.WriteLine("=== " + title + " ===");
            for (int s = 0; s < seeds; s++)
            {
                double endOn = 0, endOff = 0; long revOn = 0, revOff = 0;
                for (int pass = 0; pass < 2; pass++)
                {
                    bool warOn = pass == 0;
                    Balance.EnableWarMarket = warOn;
                    var sim = new MatchSim(modes.Length, s + 1);
                    var bots = new List<Bot>();
                    for (int i = 0; i < modes.Length; i++)
                    {
                        string m = modes[i];
                        string mm = m.StartsWith("w:") ? m.Substring(2) : m;
                        bots.Add(new Bot(i, mm == "fake" ? "weaker" : mm) { Fake = (mm == "fake"), WarMarket = warOn, WarOffset = s * 1.5 });
                    }
                    long rev = 0;
                    while (sim.Running && sim.T < 700)
                    {
                        for (int i = 0; i < bots.Count; i++) bots[i].Tick(sim);
                        sim.Update(0.05);
                        foreach (var e in sim.DrainEvents()) if (e.Kind == "sale") rev += e.C;
                    }
                    if (warOn) { endOn = sim.T; revOn = rev; } else { endOff = sim.T; revOff = rev; }
                }
                Balance.EnableWarMarket = true;
                double dEnd = endOn - endOff;
                double dRev = revOff <= 0 ? 0 : (revOn - revOff) / (double)revOff * 100.0;
                Console.WriteLine($"  種子 {s + 1}: 開 → 結束 {endOn,5:F0}s／營收 {revOn,8:N0}G　　關 → 結束 {endOff,5:F0}s／營收 {revOff,8:N0}G" +
                                  $"　　時長差 {dEnd,6:F0}s、營收差 {dRev,6:F1}%");
            }
            Console.WriteLine("  （判讀：時長差應在 ±60 秒內、營收差不應超過 ±15%；超過就是新系統改變了這一局的性質）");
            Console.WriteLine();
        }

        /// <summary>紅色門檻檢查：結束時間範圍、干預者財富倍率上限、是否有人整場 0 營收。</summary>
        private static void RunV25(string title, string[] modes, int seeds, double minEnd, double maxEnd, double ratioCap)
        {
            Console.WriteLine("=== " + title + " ===");
            double sumEnd = 0; int decided = 0, fails = 0;
            for (int s = 0; s < seeds; s++)
            {
                var sim = new MatchSim(modes.Length, s + 1);
                var bots = new List<Bot>();
                for (int i = 0; i < modes.Length; i++)
                {
                    string m = modes[i];
                    bool war = m.StartsWith("w:");
                    string mm = war ? m.Substring(2) : m;
                    bots.Add(new Bot(i, mm == "fake" ? "weaker" : mm) { Fake = (mm == "fake"), WarMarket = war, WarOffset = s * 1.5 });
                }

                long[] rev = new long[modes.Length];
                long totalRev = 0;
                int nFund = 0, nWsab = 0, nExclWin = 0, nExclVoid = 0;
                while (sim.Running && sim.T < 700)
                {
                    for (int i = 0; i < bots.Count; i++) bots[i].Tick(sim);
                    sim.Update(0.05);
                    foreach (var e in sim.DrainEvents())
                    {
                        if (e.Kind == "sale" && e.A >= 0 && e.A < rev.Length) { rev[e.A] += e.C; totalRev += e.C; }
                        else if (e.Kind == "fund") nFund++;
                        else if (e.Kind == "wsab") nWsab++;
                        else if (e.Kind == "excl_win") nExclWin++;
                        else if (e.Kind == "excl_void") nExclVoid++;
                    }
                }

                long[] wealth = new long[modes.Length];
                long totalW = 0; long minRev = long.MaxValue;
                for (int i = 0; i < modes.Length; i++)
                {
                    wealth[i] = sim.WealthOf(i);
                    totalW += wealth[i];
                    if (rev[i] < minRev) minRev = rev[i];
                }

                bool endOk = sim.T >= minEnd && sim.T <= maxEnd;
                bool ratioOk = true, revOk = true;
                string extra = "";
                if (ratioCap > 0)
                {
                    double others = 0;
                    for (int i = 1; i < modes.Length; i++) others += wealth[i];
                    others = others / Math.Max(1, modes.Length - 1);
                    double r = others <= 0 ? 0 : (double)wealth[0] / others;
                    ratioOk = r <= ratioCap;
                    extra = $"　干預者/其他 = {r:0.00}（上限 {ratioCap:0.0}）{(ratioOk ? "OK" : "X")}";
                    revOk = minRev > 0;
                    extra += $"　最低單人營收 {minRev:N0}G{(revOk ? " OK" : " X（有人整場 0 營收）")}";
                }
                if (!endOk || !ratioOk || !revOk) fails++;
                sumEnd += sim.T;
                if (sim.WinnerFaction >= 0) decided++;

                var wTxt = new List<string>();
                for (int i = 0; i < wealth.Length; i++) wTxt.Add(wealth[i].ToString("N0"));
                Console.WriteLine($"  種子 {s + 1}: 結束 {sim.T,5:F0}s{(endOk ? " OK" : " X")}（{minEnd:0}–{maxEnd:0}）" +
                                  $"　勝方 {(sim.WinnerFaction < 0 ? "停戰" : (sim.WinnerFaction == 0 ? "紅" : "藍"))}" +
                                  $"　成交 {totalRev,7:N0}G　注資×{nFund} 破壞×{nWsab} 包場×{nExclWin}(流標{nExclVoid})" +
                                  $"　財富 {string.Join(" / ", wTxt)}{extra}");
            }
            Console.WriteLine($"  ── 平均結束 {sumEnd / seeds:F0}s、開打率 {decided}/{seeds}、紅線{(fails == 0 ? "全過" : "破了 " + fails + " 次")}");
            Console.WriteLine();
        }

        private static void RunScenario(string title, int players, string[] modes, int seeds)
        {
            Console.WriteLine("=== " + title + " ===");
            var list = new List<Metrics>();
            for (int s = 0; s < seeds; s++) list.Add(RunOne(players, modes, s + 1));

            double sumT = 0; long sumRev = 0; double sumSold = 0; long sumW = 0; int decided = 0;
            foreach (var m in list)
            {
                sumT += m.EndTime; sumRev += m.Revenue; sumSold += m.Sold; sumW += m.TopWealth;
                if (m.Winner >= 0) decided++;
                Console.WriteLine($"  seed: 結束 {m.EndTime,5:F0}s  勝方 {(m.Winner < 0 ? "停戰 " : (m.Winner == 0 ? "紅國" : "藍國"))}  成交 {m.Sold,4} 件  營收 {m.Revenue,8:N0}G  炸膛 {m.Backfires,3}  曝光 {m.Exposures,2}  冠軍財富 {m.TopWealth,8:N0}  平均財富 {m.AvgWealth,8:N0}  全場持券 {m.TotalBonds}");
            }
            Console.WriteLine($"  ── 平均：{sumT / seeds:F0}s　成交 {sumSold / seeds:F0} 件　營收 {sumRev / seeds:N0}G　冠軍財富 {sumW / seeds:N0}　開打率 {decided}/{seeds}");
            Console.WriteLine();
        }

        private static Metrics RunOne(int players, string[] modes, int seed)
        {
            var sim = new MatchSim(players, seed);
            var bots = new List<Bot>();
            for (int i = 0; i < players; i++)
            {
                string m = modes[i];
                var b = new Bot(i, m == "fake" ? "weaker" : m) { Fake = (m == "fake") };
                bots.Add(b);
            }

            var met = new Metrics();
            while (sim.Running && sim.T < 700)
            {
                for (int i = 0; i < bots.Count; i++) bots[i].Tick(sim);
                sim.Update(0.05);
                foreach (var e in sim.DrainEvents())
                {
                    if (e.Kind == "sale") { met.Sold++; met.Revenue += e.C; }
                    else if (e.Kind == "backfire") met.Backfires++;
                    else if (e.Kind == "exposed") met.Exposures++;
                }
            }
            met.EndTime = sim.T;
            met.Winner = sim.WinnerFaction;
            long total = 0; long best = long.MinValue; long bonds = 0;
            for (int i = 0; i < sim.Players.Count; i++)
            {
                long w = sim.WealthOf(i);
                total += w;
                if (w > best) best = w;
                bonds += sim.Players[i].Bonds[0] + sim.Players[i].Bonds[1];
            }
            met.TopWealth = best;
            met.AvgWealth = total / Math.Max(1, sim.Players.Count);
            met.TotalBonds = bonds;
            return met;
        }
    }
}
