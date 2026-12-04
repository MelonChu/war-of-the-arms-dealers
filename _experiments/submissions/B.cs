using Profiteer.Sim;
using System;
using System.Collections.Generic;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        private double lastMainT = -100.0;
        private double lastBondT = -100.0;
        private double lastWarT = -100.0;
        private double lastFundT = -100.0;
        private double lastSabT = -100.0;

        public void Tick(MatchSim sim, int me)
        {
            if (sim == null || !sim.Running)
            {
                return;
            }

            double t = sim.T;
            if (lastMainT >= 0.0 && t - lastMainT < 0.55)
            {
                return;
            }
            lastMainT = t;

            PlayerState p = sim.P(me);
            if (p == null)
            {
                return;
            }

            CancelBadOrders(sim, me, p);
            TryListItems(sim, me, p);
            ManageProduction(sim, me, p);

            if (t - lastBondT >= 6.0)
            {
                lastBondT = t;
                ManageBonds(sim, me, p);
            }

            if (t - lastWarT >= 3.0)
            {
                lastWarT = t;
                ManageWarMarket(sim, me, p);
            }
        }

        private void CancelBadOrders(MatchSim sim, int me, PlayerState p)
        {
            List<int> toCancel = new List<int>();

            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];
                if (o == null || o.Seller != me)
                {
                    continue;
                }

                Faction f = o.Target;

                if (p.IsBlacklisted(f, sim.T) || sim.ExclActive(f))
                {
                    toCancel.Add(o.Id);
                    continue;
                }

                Blueprint bp = Blueprints.Get(o.BlueprintId);
                if (bp == null)
                {
                    toCancel.Add(o.Id);
                    continue;
                }

                double ceiling = CeilingFor(sim, bp, f);

                if (o.Price <= 0 || o.Price > ceiling)
                {
                    toCancel.Add(o.Id);
                    continue;
                }

                if (sim.T - o.ListedAt > 15.0)
                {
                    toCancel.Add(o.Id);
                }
            }

            for (int i = 0; i < toCancel.Count; i++)
            {
                sim.DoCancelOrder(me, toCancel[i]);
            }
        }

        private void TryListItems(MatchSim sim, int me, PlayerState p)
        {
            int myOrders = CountMyOrders(sim, me);
            if (myOrders >= 6)
            {
                return;
            }

            double winnerScore = WinnerScore(sim);
            Faction favored = winnerScore >= 0.0 ? Faction.Red : Faction.Blue;

            for (int i = 0; i < p.Items.Count && myOrders < 6; i++)
            {
                Item item = p.Items[i];
                if (item == null)
                {
                    continue;
                }

                if (item.Owner != me || !item.InArsenal || sim.IsItemBusy(item.Id))
                {
                    continue;
                }

                Blueprint bp = Blueprints.Get(item.BlueprintId);
                if (bp == null)
                {
                    continue;
                }

                Faction bestFaction = Faction.Red;
                int bestPrice = -1;
                double bestScore = -1.0;

                for (int fi = 0; fi < 2; fi++)
                {
                    Faction f = (Faction)fi;

                    if (p.IsBlacklisted(f, sim.T) || sim.ExclActive(f))
                    {
                        continue;
                    }

                    double ceiling = CeilingFor(sim, bp, f);
                    if (ceiling <= 1.0)
                    {
                        continue;
                    }

                    bool urgent = sim.UrgentBp[fi] == bp.Id;
                    double factor = urgent ? 0.92 : 0.82;
                    int price = (int)Math.Floor(ceiling * factor);
                    int hardCap = (int)Math.Floor(ceiling);

                    if (price < 1)
                    {
                        continue;
                    }
                    if (price > hardCap)
                    {
                        price = hardCap;
                    }

                    double score = price;
                    if (f == favored)
                    {
                        score *= 1.04;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestFaction = f;
                        bestPrice = price;
                    }
                }

                if (bestPrice > 0)
                {
                    string err = sim.DoListOrder(me, item.Id, bestFaction, bestPrice);
                    if (err == null)
                    {
                        myOrders++;
                    }
                }
            }
        }

        private void ManageProduction(MatchSim sim, int me, PlayerState p)
        {
            if (p.Crafts.Count >= p.CraftSlots)
            {
                return;
            }

            int bpId = ChooseBlueprint(sim, me, p);
            if (bpId < 0)
            {
                return;
            }

            Blueprint bp = Blueprints.Get(bpId);
            if (bp == null)
            {
                return;
            }

            BuyMissingMaterials(sim, me, p, bp);

            if (p.Crafts.Count < p.CraftSlots && CanCraft(p, bp))
            {
                // 明確策略：不使用假貨。假貨造成的黑名單與信譽損失，大於材料節省。
                sim.DoStartCraft(me, bp.Id, false);
            }
        }

        private void BuyMissingMaterials(MatchSim sim, int me, PlayerState p, Blueprint bp)
        {
            int[] need = new int[3];
            need[0] = bp.Iron;
            need[1] = bp.Powder;
            need[2] = bp.Mana;

            for (int i = 0; i < 3; i++)
            {
                int missing = need[i] - p.Materials[i];
                if (missing <= 0)
                {
                    continue;
                }

                int stock = sim.MatStock[i];
                if (stock <= 0)
                {
                    continue;
                }

                int amount = Math.Min(1, Math.Min(missing, stock));
                if (amount <= 0)
                {
                    continue;
                }

                Mat m = (Mat)i;
                int price = sim.MaterialPrice(m);
                if (price <= 0)
                {
                    continue;
                }

                if (p.Cash < price + 80)
                {
                    continue;
                }

                sim.DoBuyMaterial(me, m, amount, false);
            }
        }

        private int ChooseBlueprint(MatchSim sim, int me, PlayerState p)
        {
            int phaseIndex = Balance.PhaseIndex(sim.CurPhase);
            int bestId = -1;
            double bestScore = 0.0;

            for (int i = 0; i < Blueprints.All.Length; i++)
            {
                Blueprint bp = Blueprints.All[i];
                if (bp == null)
                {
                    continue;
                }

                if (!Blueprints.Unlocked(bp.Id, phaseIndex))
                {
                    continue;
                }

                double revenue = ExpectedUnitPrice(sim, p, bp);
                if (revenue <= 0.0)
                {
                    continue;
                }

                double cost =
                    bp.Iron * sim.MaterialPrice(Mat.Iron) +
                    bp.Powder * sim.MaterialPrice(Mat.Gunpowder) +
                    bp.Mana * sim.MaterialPrice(Mat.Mana);

                double profit = revenue - cost;
                if (profit <= 0.0)
                {
                    continue;
                }

                double score = profit / Math.Max(0.5, bp.CraftTime);

                if (p.WarehouseCount(bp.Id) > 8)
                {
                    score *= 0.5;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = bp.Id;
                }
            }

            return bestId;
        }

        private double ExpectedUnitPrice(MatchSim sim, PlayerState p, Blueprint bp)
        {
            double best = 0.0;

            for (int fi = 0; fi < 2; fi++)
            {
                Faction f = (Faction)fi;

                if (p.IsBlacklisted(f, sim.T))
                {
                    continue;
                }

                double ceiling = CeilingFor(sim, bp, f);
                if (ceiling <= 0.0)
                {
                    continue;
                }

                bool urgent = sim.UrgentBp[fi] == bp.Id;
                double factor = urgent ? 0.92 : 0.82;
                double revenue = ceiling * factor;

                if (revenue > best)
                {
                    best = revenue;
                }
            }

            return best;
        }

        private double CeilingFor(MatchSim sim, Blueprint bp, Faction f)
        {
            bool urgent = sim.UrgentBp[(int)f] == bp.Id;
            double distress = sim.Distress(f);

            if (urgent)
            {
                return Balance.UrgentCeilingPrice(bp, distress);
            }

            return Balance.CeilingPrice(bp, distress);
        }

        private bool CanCraft(PlayerState p, Blueprint bp)
        {
            return
                p.Materials[0] >= bp.Iron &&
                p.Materials[1] >= bp.Powder &&
                p.Materials[2] >= bp.Mana;
        }

        private int CountMyOrders(MatchSim sim, int me)
        {
            int count = 0;

            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];
                if (o != null && o.Seller == me)
                {
                    count++;
                }
            }

            return count;
        }

        private void ManageBonds(MatchSim sim, int me, PlayerState p)
        {
            double score = WinnerScore(sim);
            double conf = Math.Abs(score);

            if (conf < 0.10)
            {
                return;
            }

            if (sim.T < 90.0 && conf < 0.30)
            {
                return;
            }

            Faction win = score >= 0.0 ? Faction.Red : Faction.Blue;
            Faction lose = win == Faction.Red ? Faction.Blue : Faction.Red;

            int loseBonds = p.Bonds[(int)lose];
            if (loseBonds > 0 && (conf > 0.16 || sim.T > 420.0))
            {
                sim.DoSellBond(me, lose, loseBonds);
            }

            int cap = (int)p.BondCap((int)win);
            int have = p.Bonds[(int)win];

            if (have >= cap)
            {
                return;
            }

            int price = sim.BondPrice(win);
            if (price <= 0)
            {
                return;
            }

            int maxPrice = conf > 0.28 ? 850 : 720;
            if (sim.T > 480.0)
            {
                maxPrice = 900;
            }

            if (price > maxPrice)
            {
                return;
            }

            int reserve = 260;
            if (p.Cash < price + reserve)
            {
                return;
            }

            int amount = Math.Min(cap - have, conf > 0.28 ? 3 : 1);
            int afford = (int)((p.Cash - reserve) / price);

            if (afford < amount)
            {
                amount = afford;
            }

            if (amount > 0)
            {
                sim.DoBuyBond(me, win, amount);
            }
        }

        private void ManageWarMarket(MatchSim sim, int me, PlayerState p)
        {
            if (sim.WarMarketLocked || sim.T >= 570.0)
            {
                return;
            }

            double score = WinnerScore(sim);
            double conf = Math.Abs(score);

            if (conf < 0.12)
            {
                return;
            }

            Faction win = score >= 0.0 ? Faction.Red : Faction.Blue;
            Faction lose = win == Faction.Red ? Faction.Blue : Faction.Red;
            double t = sim.T;

            if (t - lastFundT >= 21.0 &&
                p.Cash > 700.0 &&
                (conf > 0.20 || p.Bonds[(int)win] > 0))
            {
                int bestItem = -1;
                int bestCost = int.MaxValue;

                for (int item = 0; item < 3; item++)
                {
                    if (sim.FundActive(win, item))
                    {
                        continue;
                    }

                    int cost = sim.FundCostFor(win, item);
                    if (cost <= 0 || cost > p.Cash - 250)
                    {
                        continue;
                    }

                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        bestItem = item;
                    }
                }

                if (bestItem >= 0 && bestCost <= Math.Max(150, p.Cash / 10))
                {
                    sim.DoFundWar(me, win, bestItem);
                    lastFundT = t;
                }
            }

            if (t - lastSabT >= 36.0 && p.Cash > 900.0 && conf > 0.16)
            {
                int item = -1;

                for (int i = 0; i < 3; i++)
                {
                    if (!sim.WSabActive(lose, i))
                    {
                        item = i;
                        break;
                    }
                }

                if (item >= 0)
                {
                    sim.DoWarSabotage(me, item, lose);
                    lastSabT = t;
                }
            }

            // 包場（DoBidExclusive）資訊不足且風險高，本策略明確不參與。
            // 資金優先保留給買料、生產、債券與注資。
        }

        private double WinnerScore(MatchSim sim)
        {
            double redHpRatio = sim.Hp[0] / Math.Max(1.0, sim.HpMax[0]);
            double blueHpRatio = sim.Hp[1] / Math.Max(1.0, sim.HpMax[1]);

            // Z 越小代表紅國越接近藍國城門，紅國越有利。
            double zScore = (50.0 - sim.Z) / 50.0;

            // 藍國血量越低，紅國越有利。
            double hpScore = blueHpRatio - redHpRatio;

            int redBond = sim.BondPrice(Faction.Red);
            int blueBond = sim.BondPrice(Faction.Blue);
            double bondScore = (redBond - blueBond) / 700.0;

            return 0.55 * zScore + 0.30 * hpScore + 0.15 * bondScore;
        }
    }
}