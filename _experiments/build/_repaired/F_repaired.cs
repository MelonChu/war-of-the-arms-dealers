using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        private double _nextThink = -100.0;
        private double _lastBondAction = -100.0;
        private double _lastFund = -100.0;
        private double _lastWarSabotage = -100.0;
        private double _lastExclusiveBid = -100.0;
        private int _fakeCrafts;

        public void Tick(MatchSim sim, int me)
        {
            if (!sim.Running || sim.T < _nextThink)
                return;
            if (me < 0 || me >= sim.Players.Count)
                return;

            PlayerState p = sim.P(me);
            if (p == null)
                return;

            _nextThink = sim.T + 0.8;

            SubmitSealedBid(sim, me, p);
            ManageOrders(sim, me, p);

            if (sim.T < 555.0)
            {
                Produce(sim, me, p);
            }

            TradeBonds(sim, me, p);
            UseWarMarket(sim, me, p);
        }

        private void Produce(MatchSim sim, int me, PlayerState p)
        {
            if (p.Crafts.Count >= p.CraftSlots)
                return;

            bool fake = ShouldUseFake(sim, p);
            Blueprint bp = ChooseBlueprint(sim, p, fake);
            if (bp == null)
                return;

            if (sim.T + bp.CraftTime > 585.0)
                return;

            BuyMaterials(sim, me, p, bp, fake);

            int iron = p.Materials[0];
            int powder = p.Materials[1];
            int mana = p.Materials[2];
            int slots = p.Crafts.Count;

            for (int slot = slots; slot < p.CraftSlots; slot++)
            {
                fake = ShouldUseFake(sim, p);
                bp = ChooseBlueprint(sim, p, fake);
                if (bp == null || sim.T + bp.CraftTime > 585.0)
                    return;

                int needIron = MaterialNeeded(bp, Mat.Iron, fake);
                int needPowder = MaterialNeeded(bp, Mat.Gunpowder, fake);
                int needMana = MaterialNeeded(bp, Mat.Mana, fake);

                if (iron < needIron || powder < needPowder || mana < needMana)
                    return;

                if (sim.DoStartCraft(me, bp.Id, fake) == null)
                {
                    iron -= needIron;
                    powder -= needPowder;
                    mana -= needMana;
                    if (fake)
                        _fakeCrafts++;
                }
                else
                {
                    return;
                }
            }
        }

        private Blueprint ChooseBlueprint(MatchSim sim, PlayerState p, bool fake)
        {
            Blueprint best = null;
            double bestScore = 0.01;
            int phase = Balance.PhaseIndex(sim.CurPhase);

            for (int i = 0; i < Blueprints.All.Length; i++)
            {
                Blueprint bp = Blueprints.All[i];
                if (!Blueprints.Unlocked(bp.Id, phase))
                    continue;
                if (sim.T + bp.CraftTime > 585.0)
                    continue;

                double ceiling = BestCeiling(sim, p, bp);
                if (ceiling <= 0.0)
                    continue;

                int materialCost = MaterialCost(sim, bp, fake);
                double salePrice = ceiling * 0.94;
                double margin = salePrice - materialCost;
                if (margin <= 0.0)
                    continue;

                double duration = bp.CraftTime;
                if (duration < 1.0)
                    duration = 1.0;
                if (fake)
                    duration *= 0.6;

                double score = margin / duration;

                if (sim.UrgentBp[0] == bp.Id || sim.UrgentBp[1] == bp.Id)
                    score *= 1.18;

                int stocked = p.WarehouseCount(bp.Id);
                score /= 1.0 + stocked * 0.45;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = bp;
                }
            }

            return best;
        }

        private bool ShouldUseFake(MatchSim sim, PlayerState p)
        {
            if (_fakeCrafts >= 1)
                return false;
            if (sim.CurPhase != Phase.Cold || sim.T < 20.0 || sim.T > 100.0)
                return false;
            if (p.Cash >= 450.0)
                return false;
            if (p.Bonds[0] != 0 || p.Bonds[1] != 0)
                return false;
            if (p.Volume[0] + p.Volume[1] >= 1500.0)
                return false;
            if (p.IsBlacklisted(Faction.Red, sim.T) ||
                p.IsBlacklisted(Faction.Blue, sim.T))
                return false;

            return true;
        }

        private void BuyMaterials(MatchSim sim, int me, PlayerState p, Blueprint bp, bool fake)
        {
            double reserve = sim.T < 150.0 ? 160.0 : 240.0;
            double cash = p.Cash;

            for (int mIndex = 0; mIndex < 3; mIndex++)
            {
                Mat m = (Mat)mIndex;
                int required = MaterialNeeded(bp, m, fake);
                if (required <= 0)
                    continue;

                int desired = required * 2 - p.Materials[mIndex];
                if (desired <= 0)
                    continue;

                int stock = sim.MatStock[mIndex];
                if (stock <= 0)
                    continue;

                int amount = desired;
                if (amount > stock)
                    amount = stock;
                if (amount > 3)
                    amount = 3;

                int affordableAmount = 0;
                int totalCost = 0;

                for (int i = 0; i < amount; i++)
                {
                    int remainingStock = stock - i;
                    if (remainingStock < 0)
                        remainingStock = 0;

                    int unitPrice = sim.MaterialPrice(m, remainingStock);
                    if (cash - totalCost - unitPrice < reserve)
                        break;

                    totalCost += unitPrice;
                    affordableAmount++;
                }

                if (affordableAmount <= 0)
                    continue;

                if (sim.DoBuyMaterial(me, m, affordableAmount, false) == null)
                    cash -= totalCost;
            }
        }

        private int MaterialNeeded(Blueprint bp, Mat m, bool fake)
        {
            int amount;
            if (m == Mat.Iron)
                amount = bp.Iron;
            else if (m == Mat.Gunpowder)
                amount = bp.Powder;
            else
                amount = bp.Mana;

            if (fake)
                amount = (amount + 1) / 2;

            return amount;
        }

        private int MaterialCost(MatchSim sim, Blueprint bp, bool fake)
        {
            int total = 0;

            for (int mIndex = 0; mIndex < 3; mIndex++)
            {
                Mat m = (Mat)mIndex;
                int needed = MaterialNeeded(bp, m, fake);
                int stock = sim.MatStock[mIndex];

                for (int i = 0; i < needed; i++)
                {
                    int remaining = stock - i;
                    if (remaining < 0)
                        remaining = 0;
                    total += sim.MaterialPrice(m, remaining);
                }
            }

            return total;
        }

        private double BestCeiling(MatchSim sim, PlayerState p, Blueprint bp)
        {
            double best = 0.0;

            for (int fIndex = 0; fIndex < 2; fIndex++)
            {
                Faction f = (Faction)fIndex;
                if (!CanSellTo(sim, p, f))
                    continue;

                double ceiling = Ceiling(sim, bp, f);
                if (ceiling > best)
                    best = ceiling;
            }

            return best;
        }

        private bool CanSellTo(MatchSim sim, PlayerState p, Faction f)
        {
            return !p.IsBlacklisted(f, sim.T) && !sim.ExclActive(f);
        }

        private double Ceiling(MatchSim sim, Blueprint bp, Faction f)
        {
            double distress = sim.Distress(f);
            if (sim.UrgentBp[(int)f] == bp.Id)
                return Balance.UrgentCeilingPrice(bp, distress);
            return Balance.CeilingPrice(bp, distress);
        }

        private int TargetPrice(MatchSim sim, Blueprint bp, Faction f, double age)
        {
            double ceiling = Ceiling(sim, bp, f);
            if (ceiling <= 0.0)
                return 0;

            bool urgent = sim.UrgentBp[(int)f] == bp.Id;
            double multiplier = urgent ? 0.99 : 0.96;

            if (age > 40.0)
                multiplier *= 0.90;
            else if (age > 20.0)
                multiplier *= 0.95;

            int price = (int)(ceiling * multiplier);
            int hardCap = (int)ceiling;

            if (price > hardCap)
                price = hardCap;
            if (price < 1)
                price = 1;

            return price;
        }

        private Faction ChooseFaction(MatchSim sim, PlayerState p, Blueprint bp)
        {
                   Faction best = Faction.Red;
        double bestScore = -1.0;

        for (int fIndex = 0; fIndex < 2; fIndex++)
        {
            Faction f = (Faction)fIndex;
            if (!CanSellTo(sim, p, f))
                continue;

            double score = Ceiling(sim, bp, f);
            if (score <= 0.0)
                continue;

            if (sim.UrgentBp[fIndex] == bp.Id)
                score *= 1.12;
            if (p.Bonds[fIndex] > 0)
                score *= 1.06;

            if (score > bestScore)
            {
                bestScore = score;
                best = f;
            }
        }

        return best;
    }

    private void ManageOrders(MatchSim sim, int me, PlayerState p)
    {
        List<Order> mine = new List<Order>();

        for (int i = 0; i < sim.Orders.Count; i++)
        {
            Order order = sim.Orders[i];
            if (order.Seller == me)
                mine.Add(order);
        }

        int orderCount = mine.Count;

        for (int i = 0; i < mine.Count; i++)
        {
            Order order = mine[i];
            Faction target = order.Target;

            if (!CanSellTo(sim, p, target))
            {
                if (sim.DoCancelOrder(me, order.Id) == null)
                    orderCount--;
                continue;
            }

            Blueprint bp = Blueprints.Get(order.BlueprintId);
            if (bp == null)
                continue;

            double age = sim.T - order.ListedAt;
            double ceiling = Ceiling(sim, bp, target);
            int desired = TargetPrice(sim, bp, target, age);

            bool aboveCeiling = order.Price > (int)ceiling;
            bool shouldReprice = desired != order.Price &&
                                 (aboveCeiling || age >= 8.0);

            if (!shouldReprice)
                continue;

            if (sim.DoCancelOrder(me, order.Id) != null)
                continue;

            orderCount--;

            if (orderCount < 6 && CanSellTo(sim, p, target))
            {
                Item item = sim.FindItem(me, order.ItemId);
                if (item != null && item.Owner == me &&
                    !item.InArsenal && !sim.IsItemBusy(item.Id))
                {
                    if (sim.DoListOrder(me, item.Id, target, desired) == null)
                        orderCount++;
                }
            }
        }

        if (orderCount >= 6)
            return;

        for (int i = 0; i < p.Items.Count && orderCount < 6; i++)
        {
            Item item = p.Items[i];
            if (item.Owner != me || item.InArsenal || sim.IsItemBusy(item.Id))
                continue;

            Blueprint bp = Blueprints.Get(item.BlueprintId);
            if (bp == null)
                continue;

            Faction target = ChooseFaction(sim, p, bp);
            if (!CanSellTo(sim, p, target))
                continue;

            int price = TargetPrice(sim, bp, target, 0.0);
            if (price <= 0)
                continue;

            if (sim.DoListOrder(me, item.Id, target, price) == null)
                orderCount++;
        }
    }

    private void SubmitSealedBid(MatchSim sim, int me, PlayerState p)
    {
        SealedBid bid = sim.Bid;
        if (bid == null || !bid.Active || bid.EndTime <= sim.T)
            return;
        if (!CanSellTo(sim, p, bid.Target))
            return;

        int quantity = bid.Quantity;
        if (quantity <= 0 || quantity > 8)
            return;

        int[] itemIds = new int[quantity];
        int found = 0;

        for (int i = 0; i < p.Items.Count && found < quantity; i++)
        {
            Item item = p.Items[i];
            if (item.Owner != me || item.InArsenal ||
                item.BlueprintId != bid.BlueprintId ||
                sim.IsItemBusy(item.Id))
                continue;

            itemIds[found] = item.Id;
            found++;
        }

        if (found != quantity)
            return;

        int totalPrice = bid.MaxBudget * 74 / 100;
        if (totalPrice < 1)
            totalPrice = 1;
        if (totalPrice > bid.MaxBudget)
            totalPrice = bid.MaxBudget;

        sim.DoSubmitSealedBid(me, bid.EventId, itemIds, totalPrice);
    }

    private void TradeBonds(MatchSim sim, int me, PlayerState p)
    {
        if (sim.T < 150.0 || sim.T > 585.0)
            return;
        if (sim.T - _lastBondAction < 2.0)
            return;

        double signal = WarSignal(sim);

        for (int fIndex = 0; fIndex < 2; fIndex++)
        {
            Faction f = (Faction)fIndex;
            double sideSignal = fIndex == 0 ? signal : -signal;

            if (p.Bonds[fIndex] > 0 && sideSignal < -0.40 && sim.T > 240.0)
            {
                int sellPrice = sim.BondSellPrice(f);
                if (sellPrice >= 180)
                {
                    int amount = p.Bonds[fIndex];
                    if (amount > 2)
                        amount = 2;

                    if (sim.DoSellBond(me, f, amount) == null)
                    {
                        _lastBondAction = sim.T;
                        return;
                    }
                }
            }
        }

        for (int fIndex = 0; fIndex < 2; fIndex++)
        {
            Faction f = (Faction)fIndex;
            double sideSignal = fIndex == 0 ? signal : -signal;
            if (sideSignal < 0.10)
                continue;

            int held = p.Bonds[fIndex];
            int cap = p.BondCap(f);
            if (held >= cap)
                continue;

            int price = sim.BondPrice(f);
            if (price < 150 || price > 850)
                continue;

            double late = (sim.T - 350.0) / 200.0;
            if (late < 0.0)
                late = 0.0;
            if (late > 1.0)
                late = 1.0;

            double probability = 0.5 + sideSignal * (0.25 + late * 0.15);
            if (probability < 0.05)
                probability = 0.05;
            if (probability > 0.97)
                probability = 0.97;

            int acceptablePrice = (int)(probability * 900.0);
            if (price > acceptablePrice)
                continue;

            double reserve;
            if (sim.T < 420.0)
                reserve = 350.0;
            else if (sim.T < 540.0)
                reserve = 150.0;
            else
                reserve = 0.0;

            int affordable = (int)((p.Cash - reserve) / price);
            int amount = cap - held;
            if (amount > affordable)
                amount = affordable;
            if (amount > 3)
                amount = 3;

            if (amount <= 0)
                continue;

            if (sim.DoBuyBond(me, f, amount) == null)
            {
                _lastBondAction = sim.T;
                return;
            }
        }
    }

    private double WarSignal(MatchSim sim)
    {
        double redMax = sim.HpMax[0];
        double blueMax = sim.HpMax[1];
        if (redMax <= 0.0)
            redMax = 1.0;
        if (blueMax <= 0.0)
            blueMax = 1.0;

        double redHp = sim.Hp[0] / redMax;
        double blueHp = sim.Hp[1] / blueMax;
        double front = (50.0 - sim.Z) / 50.0;

        return redHp - blueHp + front * 0.8;
    }

    private void UseWarMarket(MatchSim sim, int me, PlayerState p)
    {
        if (sim.WarMarketLocked || sim.T < 120.0 || sim.T >= 570.0)
            return;

        TryExclusive(sim, me, p);

        double signal = WarSignal(sim);
        Faction support = signal >= 0.0 ? Faction.Red : Faction.Blue;
        int supportIndex = (int)support;

        if (p.Bonds[supportIndex] <= 0)
            return;

        double cash = p.Cash;

        if (sim.T >= 180.0 &&
            sim.T - _lastFund >= 20.0 &&
            cash >= 900.0)
        {
            int item;
            double hpFraction = sim.Hp[supportIndex] / sim.HpMax[supportIndex];

            if (hpFraction < 0.45)
                item = 1;
            else if (signal * (supportIndex == 0 ? 1.0 : -1.0) < 0.25)
                item = 0;
            else
                item = 2;

            if (!sim.FundActive(support, item))
            {
                int cost = sim.FundCostFor(support, item);
                if (cost > 0 && cash - cost >= 500.0)
                {
                    if (sim.DoFundWar(me, support, item) == null)
                    {
                        _lastFund = sim.T;
                        cash -= cost;
                    }
                }
            }
        }

        if (sim.T >= 180.0 &&
            sim.T - _lastWarSabotage >= 35.0 &&
            p.Bonds[supportIndex] >= 2 &&
            cash >= 1800.0)
        {
            Faction opponent = support == Faction.Red ? Faction.Blue : Faction.Red;
            int item = sim.Z > 50.0 ? 0 : 2;

            if (!sim.WSabActive(opponent, item))
            {
                _lastWarSabotage = sim.T;
                sim.DoWarSabotage(me, item, opponent);
            }
        }
    }

    private void TryExclusive(MatchSim sim, int me, PlayerState p)
    {
        if (sim.T - _lastExclusiveBid < 20.0)
            return;

        for (int fIndex = 0; fIndex < 2; fIndex++)
        {
            Faction f = (Faction)fIndex;
            ExclAuction auction = sim.AuctionOf(f);

            if (auction == null || sim.ExclActive(f))
                continue;
            if (sim.MyExclBid(me, f) > 0)
                continue;
            if (p.Volume[fIndex] < 1200.0)
                continue;

            int phase = Balance.PhaseIndex(sim.CurPhase);
            int price = 300 + phase * 100;
            price += (int)(p.Volume[fIndex] / 3000.0) * 50;
            if (price > 800)
                price = 800;

            if (p.Cash < price + 1000.0)
                continue;

            _lastExclusiveBid = sim.T;
            sim.DoBidExclusive(me, f, price);
            return;
        }
    }
}}
