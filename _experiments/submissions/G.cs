using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        private double lastActionTime = -1.0;

        public void Tick(MatchSim sim, int me)
        {
            if (!sim.Running) return;
            
            if (sim.T - lastActionTime < 1.0) return;
            lastActionTime = sim.T;

            PlayerState p = sim.P(me);
            if (p == null) return;

            Faction myFaction = (Faction)0; 

            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];
                if (o.Seller == me)
                {
                    if (sim.T - o.ListedAt > 20.0)
                    {
                        sim.DoCancelOrder(me, o.Id);
                    }
                }
            }

            for (int m = 0; m < 3; m++)
            {
                if (p.Materials[m] < 5 && p.Cash >= 150)
                {
                    int price = sim.MaterialPrice((Mat)m);
                    if (price <= 60)
                    {
                        sim.DoBuyMaterial(me, (Mat)m, 1, false);
                    }
                }
            }

            if (p.Crafts.Count < p.CraftSlots)
            {
                int bestBp = -1;
                double bestRatio = -1.0;
                int phaseIdx = Balance.PhaseIndex(sim.CurPhase);

                for (int i = 0; i < Blueprints.All.Length; i++)
                {
                    Blueprint bp = Blueprints.All[i];
                    if (!Blueprints.Unlocked(bp.Id, phaseIdx)) continue;

                    if (p.Materials[0] >= bp.Iron && p.Materials[1] >= bp.Gunpowder && p.Materials[2] >= bp.Mana)
                    {
                        double ratio = bp.PowerMul / (double)bp.Price;
                        if (sim.UrgentBp[0] == bp.Id || sim.UrgentBp[1] == bp.Id)
                        {
                            ratio *= 1.5;
                        }
                        if (ratio > bestRatio)
                        {
                            bestRatio = ratio;
                            bestBp = bp.Id;
                        }
                    }
                }

                if (bestBp != -1)
                {
                    bool fake = (p.Cash < 100 && sim.T < 150.0);
                    sim.DoStartCraft(me, bestBp, fake);
                }
            }

            for (int i = 0; i < p.Items.Count; i++)
            {
                Item item = p.Items[i];
                if (item.Owner == me && !item.InArsenal && !sim.IsItemBusy(item.Id))
                {
                    Blueprint bp = Blueprints.Get(item.BlueprintId);

                    double distressRed = sim.Distress(Faction.Red);
                    double distressBlue = sim.Distress(Faction.Blue);

                    bool isUrgentRed = (sim.UrgentBp[0] == item.BlueprintId);
                    bool isUrgentBlue = (sim.UrgentBp[1] == item.BlueprintId);

                    double priceRed = isUrgentRed ? Balance.UrgentCeilingPrice(bp, distressRed) : Balance.CeilingPrice(bp, distressRed);
                    double priceBlue = isUrgentBlue ? Balance.UrgentCeilingPrice(bp, distressBlue) : Balance.CeilingPrice(bp, distressBlue);

                    Faction target = Faction.Red;
                    double ceiling = priceRed;

                    bool canSellRed = !p.IsBlacklisted(Faction.Red, sim.T);
                    bool canSellBlue = !p.IsBlacklisted(Faction.Blue, sim.T);

                    if (canSellRed && canSellBlue)
                    {
                        if (priceBlue > priceRed)
                        {
                            target = Faction.Blue;
                            ceiling = priceBlue;
                        }
                    }
                    else if (canSellBlue)
                    {
                        target = Faction.Blue;
                        ceiling = priceBlue;
                    }
                    else if (!canSellRed)
                    {
                        continue;
                    }

                    if (ceiling > 0)
                    {
                        int listPrice = (int)(ceiling * 0.95);
                        if (listPrice > 0)
                        {
                            sim.DoListOrder(me, item.Id, target, listPrice);
                        }
                    }
                }
            }

            if (sim.T > 450.0 && !sim.WarMarketLocked)
            {
                Faction winner = Faction.Red;
                if (sim.Hp[0] < sim.Hp[1] || sim.Z < 50.0)
                {
                    winner = Faction.Blue;
                }

                int cap = p.BondCap(winner);
                int currentBonds = p.Bonds[(int)winner];
                int bondPrice = sim.BondPrice(winner);

                if (currentBonds < cap && p.Cash >= bondPrice)
                {
                    sim.DoBuyBond(me, winner, 1);
                }
            }
        }
    }
}