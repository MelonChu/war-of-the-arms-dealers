// ============================================================================
//  DealerAi.cs — 跑道的「煙霧測試樣本」（不參賽、不計分）
//
//  它的存在只有一個目的：證明評分跑道（Runner.cs）真的能編譯、能跑完 31 場對局、
//  能輸出 JSON。它不是八家裡的任何一家，也不會出現在成績表上。
//  （實作故意寫得很普通：掛單 → 撤單 → 生產 → 買料 → 有閒錢押債券。）
// ============================================================================
using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        private double _nextThink;

        public void Tick(MatchSim sim, int me)
        {
            if (!sim.Running) return;
            if (sim.T < _nextThink) return;
            _nextThink = sim.T + 0.4;

            PlayerState p = sim.P(me);
            if (p == null) return;
            int unlock = Balance.PhaseIndex(sim.CurPhase) + 1;

            // 3) 掛單：賣給比較吃緊的那一國，價格取願付上限（急單再加 20%）
            for (int i = 0; i < p.Items.Count; i++)
            {
                Item it = p.Items[i];
                if (it.Owner != me || it.InArsenal) continue;
                if (sim.IsItemBusy(it.Id)) continue;
                int mineCount = 0;
                for (int k = 0; k < sim.Orders.Count; k++) if (sim.Orders[k].Seller == me) mineCount++;
                if (mineCount >= Balance.MaxOrders) break;
                Faction f = sim.Distress(Faction.Red) >= sim.Distress(Faction.Blue) ? Faction.Red : Faction.Blue;
                Blueprint bp = Blueprints.Get(it.BlueprintId);
                int price = sim.UrgentBp[(int)f] == it.BlueprintId
                    ? Balance.UrgentCeilingPrice(bp, sim.Distress(f))
                    : Balance.CeilingPrice(bp, sim.Distress(f));
                if (price > 0) sim.DoListOrder(me, it.Id, f, price);
            }

            // 4) 滯銷 12 秒就撤單，下一輪重新喊價
            for (int i = sim.Orders.Count - 1; i >= 0; i--)
            {
                Order o = sim.Orders[i];
                if (o.Seller != me) continue;
                if (sim.T - o.ListedAt < 12.0) continue;
                sim.DoCancelOrder(me, o.Id);
            }

            // 2) 生產：每槽每秒金幣最高的可行藍圖
            while (p.Crafts.Count < p.CraftSlots)
            {
                int best = -1;
                double bestRate = -1;
                for (int b = 0; b < Blueprints.All.Length; b++)
                {
                    Blueprint bp = Blueprints.All[b];
                    if (!Blueprints.Unlocked(b, Balance.PhaseIndex(sim.CurPhase))) continue;
                    if (p.Materials[0] < bp.Iron || p.Materials[1] < bp.Powder || p.Materials[2] < bp.Mana) continue;
                    double rate = bp.Price / bp.CraftTime;
                    if (rate > bestRate) { bestRate = rate; best = b; }
                }
                if (best < 0) break;
                if (sim.DoStartCraft(me, best, false) != null) break;
            }

            // 1) 買料：只補最高階藍圖還缺的料，保留 150G 水位
            for (int m = 0; m < 3; m++)
            {
                int lack = NeedOf(p, unlock, (Mat)m);
                if (lack <= 0) continue;
                int price = sim.MaterialPrice((Mat)m);
                if (p.Cash - 150 < price) continue;
                int can = Math.Min(lack, (p.Cash - 150) / Math.Max(1, price));
                if (can > 0) sim.DoBuyMaterial(me, (Mat)m, can, false);
            }

            // 7) 有閒錢押自己賣得多的那一國
            if (p.Cash > 2200)
            {
                int side = p.Volume[0] >= p.Volume[1] ? 0 : 1;
                if (p.Bonds[side] + 1 <= p.BondCap(side)) sim.DoBuyBond(me, (Faction)side, 1);
            }
        }

        private static int NeedOf(PlayerState p, int unlock, Mat m)
        {
            int need = 0;
            for (int b = 0; b < Blueprints.All.Length; b++)
            {
                Blueprint bp = Blueprints.All[b];
                if (!Blueprints.Unlocked(b, unlock)) continue;
                int a = m == Mat.Iron ? bp.Iron : (m == Mat.Gunpowder ? bp.Powder : bp.Mana);
                if (a > need) need = a;
            }
            return Math.Max(0, need - p.Materials[(int)m]);
        }
    }
}
