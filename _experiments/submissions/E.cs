using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        private double _lastThink;
        private double _lastBond;
        private double _lastWar;
        private bool _bondSideChosen;
        private int _bondSide;

        public void Tick(MatchSim sim, int me)
        {
            if (sim == null || !sim.Running)
                return;

            if (sim.T - _lastThink < 1.0)
                return;

            _lastThink = sim.T;

            PlayerState p = sim.P(me);
            if (p == null)
                return;

            DecideBondSide(sim);

            ManageOrders(sim, me, p);
            BuyMaterials(sim, me, p);
            StartCrafts(sim, me, p);
            ListFinishedItems(sim, me, p);

            if (sim.T - _lastBond >= 8.0)
            {
                _lastBond = sim.T;
                ManageBonds(sim, me, p);
            }

            if (!sim.WarMarketLocked && sim.T - _lastWar >= 25.0)
            {
                _lastWar = sim.T;
                ManageWarMarket(sim, me, p);
            }
        }

        private void DecideBondSide(MatchSim sim)
        {
            if (_bondSideChosen)
                return;

            double redScore = sim.Hp[0] + sim.Z * 8.0;
            double blueScore = sim.Hp[1] + (100.0 - sim.Z) * 8.0;

            _bondSide = redScore >= blueScore ? 0 : 1;
            _bondSideChosen = true;
        }

        private void BuyMaterials(MatchSim sim, int me, PlayerState p)
        {
            int reserve = 1200;

            if (sim.T > 480.0)
                reserve = 2500;

            int cashToUse = p.Cash - reserve;
            if (cashToUse <= 0)
                return;

            int bestBp = BestBlueprint(sim);

            Blueprint bp = Blueprints.Get(bestBp);
            if (bp == null)
                return;

            EnsureMaterial(sim, me, p, Mat.Iron, bp.Iron, ref cashToUse);
            EnsureMaterial(sim, me, p, Mat.Gunpowder, bp.Powder, ref cashToUse);
            EnsureMaterial(sim, me, p, Mat.Mana, bp.Mana, ref cashToUse);
        }

        private void EnsureMaterial(
            MatchSim sim,
            int me,
            PlayerState p,
            Mat mat,
            int target,
            ref int cashToUse)
        {
            int idx = (int)mat;
            int have = p.Materials[idx];

            if (have >= target * 3)
                return;

            int need = target * 3 - have;
            if (need <= 0)
                return;

            int buy = 0;
            int stock = sim.MatStock[idx];

            while (buy < need && buy < stock)
            {
                int price = sim.MaterialPrice(mat, stock - buy);
                if (price > cashToUse)
                    break;

                cashToUse -= price;
                buy++;
            }

            if (buy > 0)
                sim.DoBuyMaterial(me, mat, buy, false);
        }

        private void StartCrafts(MatchSim sim, int me, PlayerState p)
        {
            int busy = p.Crafts.Count;
            int free = p.CraftSlots - busy;

            if (free <= 0)
                return;

            for (int i = 0; i < free; i++)
            {
                int bpId = PickCraftBlueprint(sim, p);
                Blueprint bp = Blueprints.Get(bpId);

                if (bp == null)
                    return;

                bool useFake = ShouldUseFake(sim);

                int ironNeed = useFake ? (bp.Iron + 1) / 2 : bp.Iron;
                int powderNeed = useFake ? (bp.Powder + 1) / 2 : bp.Powder;
                int manaNeed = useFake ? (bp.Mana + 1) / 2 : bp.Mana;

                if (p.Materials[0] < ironNeed ||
                    p.Materials[1] < powderNeed ||
                    p.Materials[2] < manaNeed)
                {
                    return;
                }

                sim.DoStartCraft(me, bpId, useFake);
            }
        }

        private bool ShouldUseFake(MatchSim sim)
        {
            if (sim.T > 500.0)
                return false;

            if (sim.CurPhase == Phase.Forbidden)
                return false;

            return false;
        }

        private int PickCraftBlueprint(MatchSim sim, PlayerState p)
        {
            int phase = Balance.PhaseIndex(sim.CurPhase);

            double bestScore = -1.0;
            int bestId = 0;

            for (int i = 0; i < Blueprints.All.Length; i++)
            {
                Blueprint bp = Blueprints.All[i];

                if (!Blueprints.Unlocked(bp.Id, phase))
                    continue;

                int cost =
                    EstimatedMaterialCost(sim, Mat.Iron, bp.Iron) +
                    EstimatedMaterialCost(sim, Mat.Gunpowder, bp.Powder) +
                    EstimatedMaterialCost(sim, Mat.Mana, bp.Mana);

                double score = (double)(bp.Price - cost) /
                               Math.Max(1.0, bp.CraftTime);

                if (UrgentForAnyFaction(sim, bp.Id))
                    score *= 1.35;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = bp.Id;
                }
            }

            return bestId;
        }

        private int BestBlueprint(MatchSim sim)
        {
            return PickCraftBlueprint(sim, null);
        }

        private int EstimatedMaterialCost(MatchSim sim, Mat mat, int amount)
        {
            int total = 0;
            int idx = (int)mat;
            int stock = sim.MatStock[idx];

            for (int i = 0; i < amount; i++)
            {
                int s = stock - i;
                if (s < 0)
                    s = 0;

                total += sim.MaterialPrice(mat, s);
            }

            return total;
        }

        private bool UrgentForAnyFaction(MatchSim sim, int bpId)
        {
            return sim.UrgentBp[0] == bpId || sim.UrgentBp[1] == bpId;
        }

        private void ListFinishedItems(MatchSim sim, int me, PlayerState p)
        {
            int activeOrders = CountMyOrders(sim, me);

            if (activeOrders >= 6)
                return;

            for (int i = 0; i < p.Items.Count; i++)
            {
                Item item = p.Items[i];

                if (item.Owner != me)
                    continue;

                if (item.InArsenal)
                    continue;

                if (sim.IsItemBusy(item.Id))
                    continue;

                Faction side = BestBuyer(sim, p, item.BlueprintId);

                if (p.IsBlacklisted(side, sim.T))
                {
                    side = side == Faction.Red ? Faction.Blue : Faction.Red;

                    if (p.IsBlacklisted(side, sim.T))
                        continue;
                }

                Blueprint bp = Blueprints.Get(item.BlueprintId);
                if (bp == null)
                    continue;

                double distress = sim.Distress(side);

                int ceiling =
                    (sim.UrgentBp[(int)side] == item.BlueprintId)
                    ? Balance.UrgentCeilingPrice(bp, distress)
                    : Balance.CeilingPrice(bp, distress);

                int price = ceiling;

                if (sim.UrgentBp[(int)side] == item.BlueprintId)
                    price = (int)(ceiling * 0.98);
                else
                    price = (int)(ceiling * 0.93);

                if (price <= 0)
                    continue;

                sim.DoListOrder(me, item.Id, side, price);

                activeOrders++;
                if (activeOrders >= 6)
                    return;
            }
        }

        private void ManageOrders(MatchSim sim, int me, PlayerState p)
        {
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];

                if (o.Seller != me)
                    continue;

                double age = sim.T - o.ListedAt;

                bool cancel = false;

                Blueprint bp = Blueprints.Get(o.BlueprintId);
                if (bp != null)
                {
                    int ceiling =
                        (sim.UrgentBp[(int)o.Target] == bp.Id)
                        ? Balance.UrgentCeilingPrice(bp, sim.Distress(o.Target))
                        : Balance.CeilingPrice(bp, sim.Distress(o.Target));

                    if (o.Price > ceiling)
                        cancel = true;
                }

                if (age > 40.0)
                    cancel = true;

                if (age > 20.0 &&
                    sim.UrgentBp[(int)o.Target] != o.BlueprintId)
                    cancel = true;

                if (cancel)
                    sim.DoCancelOrder(me, o.Id);
            }
        }

        private int CountMyOrders(MatchSim sim, int me)
        {
            int n = 0;

            for (int i = 0; i < sim.Orders.Count; i++)
            {
                if (sim.Orders[i].Seller == me)
                    n++;
            }

            return n;
        }

        private Faction BestBuyer(MatchSim sim, PlayerState p, int bpId)
        {
            double red = ScoreBuyer(sim, Faction.Red, bpId);
            double blue = ScoreBuyer(sim, Faction.Blue, bpId);

            return red >= blue ? Faction.Red : Faction.Blue;
        }

        private double ScoreBuyer(MatchSim sim, Faction f, int bpId)
        {
            Blueprint bp = Blueprints.Get(bpId);

            if (bp == null)
                return 0;

            int ceiling =
                (sim.UrgentBp[(int)f] == bpId)
                ? Balance.UrgentCeilingPrice(bp, sim.Distress(f))
                : Balance.CeilingPrice(bp, sim.Distress(f));

            double score = ceiling;

            if (sim.UrgentBp[(int)f] == bpId)
                score += 300.0;

            return score;
        }

        private void ManageBonds(MatchSim sim, int me, PlayerState p)
        {
            int side = PredictWinner(sim);

            Faction winner = (Faction)side;
            int price = sim.BondPrice(winner);

            int reserveCash = sim.T > 520.0 ? 500 : 1800;
            int maxBuy = (p.Cash - reserveCash) / Math.Max(1, price);

            int cap = p.BondCap(side);
            int owned = p.Bonds[side];

            int canBuy = cap - owned;

            if (maxBuy > canBuy)
                maxBuy = canBuy;

            if (maxBuy > 0 && price <= 700)
            {
                sim.DoBuyBond(me, winner, maxBuy);
            }
        }

        private int PredictWinner(MatchSim sim)
        {
            double red =
                sim.Hp[0] / Math.Max(1.0, sim.HpMax[0]) * 1000.0 +
                sim.Z * 20.0;

            double blue =
                sim.Hp[1] / Math.Max(1.0, sim.HpMax[1]) * 1000.0 +
                (100.0 - sim.Z) * 20.0;

            return red >= blue ? 0 : 1;
        }

        private void ManageWarMarket(MatchSim sim, int me, PlayerState p)
        {
            if (p.Cash < 1200)
                return;

            int winner = PredictWinner(sim);
            Faction side = (Faction)winner;

            int bestItem = 0;
            int bestCost = sim.FundCostFor(side, 0);

            for (int i = 1; i < 3; i++)
            {
                int c = sim.FundCostFor(side, i);
                if (c < bestCost)
                {
                    bestCost = c;
                    bestItem = i;
                }
            }

            if (bestCost > 0 && bestCost < p.Cash / 4)
            {
                sim.DoFundWar(me, side, bestItem);
            }
        }
    }
}