// ============================================================================
//  StdBot.cs — 對照組用的「標準 Bot」
//
//  ⚠️ 這份檔案是從 _harness/Program.cs 的第 10–208 行「逐字抽出」的副本
//     （指令：$lines[9..207]，沒有手工轉錄），只改了 namespace。
//     用途：八家 AI 挑戰賽的對照組（模式 weaker＝盲賣型，賣給比較吃緊的那一國）。
//     _harness 本體完全沒有被修改 —— 既有的 --selftest / --v25 / --probe 結論不受影響。
//
//  為什麼要副本而不是直接引用：_harness/Program.cs 有 Main，不能當程式庫引用；
//  而且對照組必須「凍結」，不能跟著日後的平衡調整漂移。
// ============================================================================
using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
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
}
