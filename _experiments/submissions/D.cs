using System;
using System.Collections.Generic;

using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        private const double ThinkInterval = 0.45;
        private const int CashReserve = 160;
        private const bool UseCounterfeit = false;

        private double _lastThink = -999.0;
        private double _lastBondThink = -999.0;
        private readonly Dictionary<int, int> _listAttempts = new Dictionary<int, int>();

        public void Tick(MatchSim sim, int me)
        {
            if (sim == null)
            {
                return;
            }

            if (!sim.Running)
            {
                return;
            }

            if (sim.T < _lastThink)
            {
                return;
            }

            if (sim.T - _lastThink < ThinkInterval)
            {
                return;
            }

            _lastThink = sim.T;

            PlayerState p = sim.P(me);
            if (p == null)
            {
                return;
            }

            ManageOrders(sim, p, me);
            ManageBonds(sim, p, me);
            ManageWarMarket(sim, p, me);
            ManageProduction(sim, p, me);
            ManageListings(sim, p, me);
        }

        private void ManageOrders(MatchSim sim, PlayerState p, int me)
        {
            if (sim.Orders == null)
            {
                return;
            }

            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order order = sim.Orders[i];
                if (order == null || order.Seller != me)
                {
                    continue;
                }

                Blueprint bp = Blueprints.Get(order.BlueprintId);
                if (bp == null)
                {
                    continue;
                }

                Faction f = order.Target;
                bool cancel = false;

                if (p.IsBlacklisted(f, sim.T))
                {
                    cancel = true;
                }
                else if (sim.ExclActive(f))
                {
                    cancel = true;
                }
                else
                {
                    double distress = sim.Distress(f);
                    bool urgent = sim.UrgentBp[(int)f] == order.BlueprintId;
                    double ceiling = urgent
                        ? Balance.UrgentCeilingPrice(bp, distress)
                        : Balance.CeilingPrice(bp, distress);

                    if (order.Price > ceiling)
                    {
                        cancel = true;
                    }
                    else if (!urgent && sim.T - order.ListedAt > 23.0)
                    {
                        cancel = true;
                    }
                }

                if (cancel)
                {
                    DoCancelOrder(me, order.Id);
                }
            }
        }

        private void ManageProduction(MatchSim sim, PlayerState p, int me)
        {
            if (p.Crafts == null)
            {
                return;
            }

            if (p.Crafts.Count >= p.CraftSlots)
            {
                return;
            }

            Blueprint bp = ChooseBlueprint(sim, p);
            if (bp == null)
            {
                return;
            }

            BuyMaterialsFor(sim, p, me, bp);

            if (p.Materials[0] < bp.Iron ||
                p.Materials[1] < bp.Powder ||
                p.Materials[2] < bp.Mana)
            {
                return;
            }

            if (p.Crafts.Count >= p.CraftSlots)
            {
                return;
            }

            DoStartCraft(me, bp.Id, UseCounterfeit);
        }

        private Blueprint ChooseBlueprint(MatchSim sim, PlayerState p)
        {
            Blueprint best = null;
            double bestScore = -1.0;
            int phaseIndex = Balance.PhaseIndex(sim.CurPhase);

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

                if (bp.CraftTime <= 0.0)
                {
                    continue;
                }

                Faction target;
                double ceiling;
                bool urgent;
                if (!PickFaction(sim, p, bp, out target, out ceiling, out urgent))
                {
                    continue;
                }

                double materialCost = EstimateMaterialCost(sim, bp);
                double salePrice = ceiling * (urgent ? 0.94 : 0.78);
                double profit = salePrice - materialCost;

                if (profit <= 5.0)
                {
                    continue;
                }

                double score = profit / bp.CraftTime;
                if (urgent)
                {
                    score *= 1.55;
                }

                int warehouse = p.WarehouseCount(bp.Id);
                if (warehouse > 6)
                {
                    score *= 0.55;
                }
                else if (warehouse > 3)
                {
                    score *= 0.78;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = bp;
                }
            }

            return best;
        }

        private void BuyMaterialsFor(MatchSim sim, PlayerState p, int me, Blueprint bp)
        {
            int[] need = new int[3];
            need[0] = bp.Iron;
            need[1] = bp.Powder;
            need[2] = bp.Mana;

            for (int m = 0; m < 3; m++)
            {
                int missing = need[m] - p.Materials[m];
                if (missing <= 0)
                {
                    continue;
                }

                int stock = sim.MatStock[m];
                if (stock <= 0)
                {
                    continue;
                }

                if (missing > stock)
                {
                    missing = stock;
                }

                int amount = 0;
                double cost = 0.0;
                double budget = p.Cash - CashReserve;

                if (budget <= 0.0)
                {
                    continue;
                }

                for (int i = 0; i < missing; i++)
                {
                    double price = sim.MaterialPrice((Mat)m, stock - i);
                    if (cost + price > budget)
                    {
                        break;
                    }

                    cost += price;
                    amount++;
                }

                if (amount > 0)
                {
                    DoBuyMaterial(me, (Mat)m, amount, false);
                }
            }
        }

        private double EstimateMaterialCost(MatchSim sim, Blueprint bp)
        {
            double total = 0.0;
            total += EstimateOneMaterial(sim, Mat.Iron, bp.Iron);
            total += EstimateOneMaterial(sim, Mat.Gunpowder, bp.Powder);
            total += EstimateOneMaterial(sim, Mat.Mana, bp.Mana);
            return total;
        }

        private double EstimateOneMaterial(MatchSim sim, Mat mat, int amount)
        {
            if (amount <= 0)
            {
                return 0.0;
            }

            int stock = sim.MatStock[(int)mat];
            double total = 0.0;

            for (int i = 0; i < amount; i++)
            {
                int overrideStock = stock - i;
                if (overrideStock < 0)
                {
                    overrideStock = 0;
                }

                total += sim.MaterialPrice(mat, overrideStock);
            }

            return total;
        }

        private void ManageListings(MatchSim sim, PlayerState p, int me)
        {
            if (p.Items == null)
            {
                return;
            }

            int orderCount = CountMyOrders(sim, me);
            if (orderCount >= 6)
            {
                return;
            }

            List<int> itemIds = new List<int>();
            List<double> scores = new List<double>();

            for (int i = 0; i < p.Items.Count; i++)
            {
                Item item = p.Items[i];
                if (item == null)
                {
                    continue;
                }

                if (item.Owner != me || item.InArsenal)
                {
                    continue;
                }

                if (sim.IsItemBusy(item.Id))
                {
                    continue;
                }

                Blueprint bp = Blueprints.Get(item.BlueprintId);
                if (bp == null)
                {
                    continue;
                }

                Faction target;
                double ceiling;
                bool urgent;
                if (!PickFaction(sim, p, bp, out target, out ceiling, out urgent))
                {
                    continue;
                }

                int attempts = GetListAttempts(item.Id);
                double factor = urgent ? 0.94 : 0.82 - attempts * 0.04;
                if (factor < 0.55)
                {
                    factor = 0.55;
                }

                double targetPrice = ceiling * factor;
                double score = targetPrice;
                if (urgent)
                {
                    score += 1000.0;
                }

                itemIds.Add(item.Id);
                scores.Add(score);
            }

            for (int i = 0; i < itemIds.Count; i++)
            {
                for (int j = i + 1; j < itemIds.Count; j++)
                {
                    if (scores[j] > scores[i])
                    {
                        double tempScore = scores[i];
                        scores[i] = scores[j];
                        scores[j] = tempScore;

                        int tempId = itemIds[i];
                        itemIds[i] = itemIds[j];
                        itemIds[j] = tempId;
                    }
                }
            }

            for (int i = 0; i < itemIds.Count && orderCount < 6; i++)
            {
                int itemId = itemIds[i];
                Item item = FindMyItem(p, me, itemId);
                if (item == null)
                {
                    continue;
                }

                if (sim.IsItemBusy(item.Id))
                {
                    continue;
                }

                Blueprint bp = Blueprints.Get(item.BlueprintId);
                if (bp == null)
                {
                    continue;
                }

                Faction target;
                double ceiling;
                bool urgent;
                if (!PickFaction(sim, p, bp, out target, out ceiling, out urgent))
                {
                    continue;
                }

                if (p.IsBlacklisted(target, sim.T))
                {
                    continue;
                }

                int attempts = GetListAttempts(item.Id);
                double factor = urgent ? 0.94 : 0.82 - attempts * 0.04;
                if (factor < 0.55)
                {
                    factor = 0.55;
                }

                int price = (int)(ceiling * factor);
                if (price > (int)ceiling)
                {
                    price = (int)ceiling;
                }

                if (price < 1)
                {
                    price = 1;
                }

                DoListOrder(me, item.Id, target, price);
                _listAttempts[item.Id] = attempts + 1;
                orderCount++;
            }
        }

        private Item FindMyItem(PlayerState p, int me, int itemId)
        {
            for (int i = 0; i < p.Items.Count; i++)
            {
                Item item = p.Items[i];
                if (item != null && item.Id == itemId && item.Owner == me)
                {
                    return item;
                }
            }

            return null;
        }

        private int CountMyOrders(MatchSim sim, int me)
        {
            if (sim.Orders == null)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order order = sim.Orders[i];
                if (order != null && order.Seller == me)
                {
                    count++;
                }
            }

            return count;
        }

        private int GetListAttempts(int itemId)
        {
            int attempts;
            if (_listAttempts.TryGetValue(itemId, out attempts))
            {
                return attempts;
            }

            return 0;
        }

        private bool PickFaction(
            MatchSim sim,
            PlayerState p,
            Blueprint bp,
            out Faction faction,
            out double ceiling,
            out bool urgent)
        {
            faction = Faction.Red;
            ceiling = 0.0;
            urgent = false;

            bool found = false;
            double bestValue = -1.0;

            for (int i = 0; i < 2; i++)
            {
                Faction f = (Faction)i;

                if (p.IsBlacklisted(f, sim.T))
                {
                    continue;
                }

                if (sim.ExclActive(f))
                {
                    continue;
                }

                double distress = sim.Distress(f);
                bool isUrgent = sim.UrgentBp[i] == bp.Id;
                double c = isUrgent
                    ? Balance.UrgentCeilingPrice(bp, distress)
                    : Balance.CeilingPrice(bp, distress);

                if (c < 1.0)
                {
                    continue;
                }

                double value = c;
                if (isUrgent)
                {
                    value *= 1.35;
                }

                if (value > bestValue)
                {
                    bestValue = value;
                    faction = f;
                    ceiling = c;
                    urgent = isUrgent;
                    found = true;
                }
            }

            return found;
        }

        private void ManageBonds(MatchSim sim, PlayerState p, int me)
        {
            if (sim.T < 190.0)
            {
                return;
            }

            if (sim.T - _lastBondThink < 5.0)
            {
                return;
            }

            _lastBondThink = sim.T;

            double hpRed = Ratio(sim.Hp[0], sim.HpMax[0]);
            double hpBlue = Ratio(sim.Hp[1], sim.HpMax[1]);

            double z = sim.Z / 100.0;
            if (z < 0.0)
            {
                z = 0.0;
            }
            else if (z > 1.0)
            {
                z = 1.0;
            }

            double redScore = hpRed + (1.0 - z);
            double blueScore = hpBlue + z;

            Faction leader;
            Faction loser;
            double advantage;

            if (redScore >= blueScore)
            {
                leader = Faction.Red;
                loser = Faction.Blue;
                advantage = redScore - blueScore;
            }
            else
            {
                leader = Faction.Blue;
                loser = Faction.Red;
                advantage = blueScore - redScore;
            }

            if (sim.T > 545.0 && advantage > 0.35)
            {
                int losingBonds = p.Bonds[(int)loser];
                if (losingBonds > 0)
                {
                    DoSellBond(me, loser, losingBonds);
                }
            }

            if (sim.WarMarketLocked)
            {
                return;
            }

            if (sim.T < 300.0 && advantage < 0.55)
            {
                return;
            }

            if (sim.T >= 300.0 && sim.T < 480.0 && advantage < 0.25)
            {
                return;
            }

            if (sim.T >= 480.0 && advantage < 0.12)
            {
                return;
            }

            int bondPrice = sim.BondPrice(leader);
            if (bondPrice <= 0 || bondPrice >= 940)
            {
                return;
            }

            int cap = p.BondCap(leader);
            int owned = p.Bonds[(int)leader];
            int room = cap - owned;

            if (room <= 0)
            {
                return;
            }

            double spendRatio;
            if (sim.T < 360.0)
            {
                spendRatio = 0.12;
            }
            else if (sim.T < 480.0)
            {
                spendRatio = 0.25;
            }
            else
            {
                spendRatio = 0.45;
            }

            double budget = p.Cash * spendRatio;
            double availableCash = p.Cash - CashReserve;
            if (budget > availableCash)
            {
                budget = availableCash;
            }

            if (budget <= 0.0)
            {
                return;
            }

            int amount = (int)(budget / bondPrice);
            if (amount > room)
            {
                amount = room;
            }

            if (amount > 0)
            {
                DoBuyBond(me, leader, amount);
            }
        }

        private void ManageWarMarket(MatchSim sim, PlayerState p, int me)
        {
            if (sim.WarMarketLocked)
            {
                return;
            }

            // Deliberate policy: do not spend on funding, sabotage, or exclusivity.
            // The arms business already compounds cash into materials, crafts, and bonds.
            // War-market spending is reserved as a non-action unless a future version
            // can prove positive expected value from bond exposure.
        }

        private double Ratio(double value, double max)
        {
            if (max <= 0.0)
            {
                return 0.0;
            }

            double r = value / max;
            if (r < 0.0)
            {
                return 0.0;
            }

            if (r > 1.0)
            {
                return 1.0;
            }

            return r;
        }
    }
}