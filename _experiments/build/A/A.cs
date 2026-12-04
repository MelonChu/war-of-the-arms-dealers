using System;
using System.Collections.Generic;

namespace Profiteer.Experiment
{
    public sealed class DealerAi : IAiDealer
    {
        private double _lastDecision = -1000.0;
        private double _lastFund = -1000.0;
        private double _lastWarSab = -1000.0;
        private double _lastBondDecision = -1000.0;

        private int _preferredFaction = 0;
        private int _lastPhase = 0;

        private const double DecisionInterval = 1.0;
        private const double ReserveRatio = 0.18;
        private const double MinimumReserve = 100.0;
        private const double BondReserve = 0.20;

        private const int MaxOrders = 6;
        private const int MaxCraftBatch = 2;

        private sealed class CraftChoice
        {
            public int Id;
            public int Iron;
            public int Powder;
            public int Mana;
            public double Time;
            public double Score;
            public int Price;
            public int Target;
            public bool Fake;
        }

        public void Tick(MatchSim sim, int me)
        {
            if (sim == null || !sim.Running)
                return;

            if (sim.T - _lastDecision < DecisionInterval)
                return;

            _lastDecision = sim.T;

            if (me < 0 || me >= sim.Players.Count)
                return;

            PlayerState p = sim.P(me);

            if (p == null)
                return;

            int phaseIndex = Balance.PhaseIndex(sim.CurPhase);

            if (phaseIndex != _lastPhase)
            {
                _lastPhase = phaseIndex;
            }

            if (sim.WarMarketLocked)
            {
                ManageOrders(sim, p, me);
                ManageBonds(sim, p, me);
                return;
            }

            UpdatePreferredFaction(sim);

            ManageOrders(sim, p, me);

            ManageBonds(sim, p, me);

            ManageWarMarket(sim, p, me);

            ManageProduction(sim, p, me);

            ManageOrders(sim, p, me);
        }

        private void UpdatePreferredFaction(MatchSim sim)
        {
            double redHp = sim.Hp[0] / Math.Max(1.0, sim.HpMax[0]);
            double blueHp = sim.Hp[1] / Math.Max(1.0, sim.HpMax[1]);

            double redScore = redHp;
            double blueScore = blueHp;

            // 戰線越靠近紅國城門，代表藍國越有優勢。
            if (sim.Z > 50.0)
            {
                double pressure = (sim.Z - 50.0) / 50.0;
                blueScore += pressure * 0.35;
                redScore -= pressure * 0.15;
            }
            else if (sim.Z < 50.0)
            {
                double pressure = (50.0 - sim.Z) / 50.0;
                redScore += pressure * 0.35;
                blueScore -= pressure * 0.15;
            }

            if (redHp < 0.25)
                blueScore += 0.15;

            if (blueHp < 0.25)
                redScore += 0.15;

            _preferredFaction = redScore >= blueScore ? 0 : 1;
        }

        private double CashReserve(PlayerState p)
        {
            return Math.Max(MinimumReserve, p.Cash * ReserveRatio);
        }

        private int GetAvailableOrders(MatchSim sim, int me)
        {
            int count = 0;

            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];

                if (o != null && o.Seller == me)
                    count++;
            }

            return count;
        }

        private bool HasMaterials(PlayerState p, Blueprint bp, bool fake)
        {
            int iron = fake ? (bp.Iron + 1) / 2 : bp.Iron;
            int powder = fake ? (bp.Powder + 1) / 2 : bp.Powder;
            int mana = fake ? (bp.Mana + 1) / 2 : bp.Mana;

            return p.Materials[0] >= iron
                && p.Materials[1] >= powder
                && p.Materials[2] >= mana;
        }

        private double MaterialCost(MatchSim sim, Blueprint bp, bool fake)
        {
            int iron = fake ? (bp.Iron + 1) / 2 : bp.Iron;
            int powder = fake ? (bp.Powder + 1) / 2 : bp.Powder;
            int mana = fake ? (bp.Mana + 1) / 2 : bp.Mana;

            double cost = 0.0;

            int stockIron = sim.MatStock[0];
            int stockPowder = sim.MatStock[1];
            int stockMana = sim.MatStock[2];

            for (int i = 0; i < iron; i++)
                cost += sim.MaterialPrice(Mat.Iron, Math.Max(0, stockIron - i));

            for (int i = 0; i < powder; i++)
                cost += sim.MaterialPrice(Mat.Gunpowder, Math.Max(0, stockPowder - i));

            for (int i = 0; i < mana; i++)
                cost += sim.MaterialPrice(Mat.Mana, Math.Max(0, stockMana - i));

            return cost;
        }

        private int BestTarget(MatchSim sim, PlayerState p, Blueprint bp)
        {
            double bestScore = double.MinValue;
            int best = -1;

            for (int f = 0; f < 2; f++)
            {
                Faction faction = (Faction)f;

                if (p.IsBlacklisted(faction, sim.T))
                    continue;

                if (sim.ExclActive(faction))
                    continue;

                double distress = sim.Distress(faction);

                bool urgent = sim.UrgentBp[f] == bp.Id;

                double ceiling = urgent
                    ? Balance.UrgentCeilingPrice(bp, distress)
                    : Balance.CeilingPrice(bp, distress);

                if (ceiling < 1.0)
                    continue;

                double score = ceiling / Math.Max(1.0, bp.CraftTime);

                // 將軍火出售給需求較強的一方。
                score *= 1.0 + distress * 0.35;

                if (urgent)
                    score *= 1.35;

                if (f == _preferredFaction)
                    score *= 1.05;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = f;
                }
            }

            return best;
        }

        private int CalculateListPrice(MatchSim sim, Blueprint bp, int faction)
        {
            Faction f = (Faction)faction;

            double distress = sim.Distress(f);

            bool urgent = sim.UrgentBp[faction] == bp.Id;

            double ceiling = urgent
                ? Balance.UrgentCeilingPrice(bp, distress)
                : Balance.CeilingPrice(bp, distress);

            int price = (int)Math.Floor(ceiling);

            if (price < 1)
                return 0;

            // 保留少量價格空間，避免因浮點數或整數上限問題而滯銷。
            price = Math.Max(1, price - 1);

            return price;
        }

        private void ManageOrders(MatchSim sim, PlayerState p, int me)
        {
            int active = 0;

            for (int i = 0; i < sim.Orders.Count; i++)
            {
                Order o = sim.Orders[i];

                if (o == null || o.Seller != me)
                    continue;

                active++;

                Item item = sim.FindItem(me, o.ItemId);

                if (item == null || !item.InArsenal)
                {
                    continue;
                }

                if (item.Fake)
                {
                    // 不把假貨長期暴露在市場上。
                    if (sim.T - o.ListedAt > 8.0)
                    {
                        sim.DoCancelOrder(me, o.Id);
                        active--;
                    }

                    continue;
                }

                Blueprint bp = Blueprints.Get(item.BlueprintId);

                if (bp == null)
                    continue;

                Faction faction = o.Target;

                bool blacklisted = p.IsBlacklisted(faction, sim.T);
                bool excluded = sim.ExclActive(faction);

                double distress = sim.Distress(faction);

                bool urgent = sim.UrgentBp[(int)faction] == bp.Id;

                double ceiling = urgent
                    ? Balance.UrgentCeilingPrice(bp, distress)
                    : Balance.CeilingPrice(bp, distress);

                int desiredPrice = CalculateListPrice(sim, bp, (int)faction);

                bool stale = sim.T - o.ListedAt > 18.0;

                bool priceChanged = desiredPrice > 0
                    && desiredPrice != o.Price;

                bool noLongerUrgent = !urgent
                    && sim.T - o.ListedAt > 8.0;

                bool impossiblePrice = o.Price > ceiling;

                bool invalidTarget = blacklisted || excluded;

                bool shouldCancel = invalidTarget
                    || impossiblePrice
                    || (stale && (priceChanged || noLongerUrgent));

                if (shouldCancel)
                {
                    if (sim.DoCancelOrder(me, o.Id) == null)
                        active--;
                }
            }

            if (active >= MaxOrders)
                return;

            // 已有的貨物優先出售，不讓倉庫長期積壓。
            for (int i = 0; i < p.Items.Count && active < MaxOrders; i++)
            {
                Item item = p.Items[i];

                if (item == null || !item.InArsenal)
                    continue;

                if (item.Owner != me)
                    continue;

                if (sim.IsItemBusy(item.Id))
                    continue;

                Blueprint bp = Blueprints.Get(item.BlueprintId);

                if (bp == null)
                    continue;

                if (!Blueprints.Unlocked(bp.Id, Balance.PhaseIndex(sim.CurPhase)))
                    continue;

                int target = BestTarget(sim, p, bp);

                if (target < 0)
                    continue;

                Faction faction = (Faction)target;

                int price = CalculateListPrice(sim, bp, target);

                if (price <= 0)
                    continue;

                if (item.Fake)
                {
                    // 不出售假貨，避免黑名單及懷疑度的連鎖損失。
                    continue;
                }

                if (p.IsBlacklisted(faction, sim.T))
                    continue;

                if (sim.ExclActive(faction))
                    continue;

                if (sim.DoListOrder(me, item.Id, faction, price) == null)
                    active++;
            }
        }

        private CraftChoice EvaluateBlueprint(
            MatchSim sim,
            PlayerState p,
            Blueprint bp)
        {
            if (bp == null)
                return null;

            int phase = Balance.PhaseIndex(sim.CurPhase);

            if (!Blueprints.Unlocked(bp.Id, phase))
                return null;

            int target = BestTarget(sim, p, bp);

            if (target < 0)
                return null;

            bool fake = false;

            if (!HasMaterials(p, bp, fake))
                return null;

            int price = CalculateListPrice(sim, bp, target);

            if (price <= 0)
                return null;

            double cost = MaterialCost(sim, bp, false);

            if (cost >= price)
                return null;

            double craftTime = Math.Max(1.0, bp.CraftTime);

            double profit = price - cost;

            double score = profit / craftTime;

            // 急單提高優先度。
            if (sim.UrgentBp[target] == bp.Id)
                score *= 1.45;

            score *= 1.0 + sim.Distress((Faction)target) * 0.2;

            CraftChoice choice = new CraftChoice();

            choice.Id = bp.Id;
            choice.Iron = bp.Iron;
            choice.Powder = bp.Powder;
            choice.Mana = bp.Mana;
            choice.Time = craftTime;
            choice.Price = price;
            choice.Target = target;
            choice.Score = score;
            choice.Fake = false;

            return choice;
        }

        private CraftChoice FindBestBlueprint(MatchSim sim, PlayerState p)
        {
            CraftChoice best = null;

            for (int i = 0; i < Blueprints.All.Length; i++)
            {
                Blueprint bp = Blueprints.All[i];

                CraftChoice choice = EvaluateBlueprint(sim, p, bp);

                if (choice == null)
                    continue;

                if (best == null || choice.Score > best.Score)
                    best = choice;
            }

            return best;
        }

        private int CountCrafts(PlayerState p)
        {
            int count = 0;

            for (int i = 0; i < p.Crafts.Count; i++)
            {
                if (p.Crafts[i] != null)
                    count++;
            }

            return count;
        }

        private void ManageProduction(MatchSim sim, PlayerState p, int me)
        {
            if (p.CraftSlots <= 0)
                return;

            int crafts = CountCrafts(p);

            if (crafts >= p.CraftSlots)
                return;

            int activeOrders = GetAvailableOrders(sim, me);

            if (activeOrders >= MaxOrders)
                return;

            double reserve = CashReserve(p);

            int iterations = 0;

            while (crafts < p.CraftSlots
                && activeOrders + crafts < MaxOrders
                && iterations < MaxCraftBatch)
            {
                iterations++;

                CraftChoice choice = FindBestBlueprint(sim, p);

                if (choice == null)
                    break;

                Blueprint bp = Blueprints.Get(choice.Id);

                if (bp == null)
                    break;

                if (!HasMaterials(p, bp, false))
                {
                    BuyMaterialsFor(sim, p, bp, reserve);

                    if (!HasMaterials(p, bp, false))
                        break;
                }

                double cost = MaterialCost(sim, bp, false);

                if (p.Cash - cost < reserve)
                {
                    // 先確保現金流，不為了鍛造耗盡流動資金。
                    break;
                }

                if (sim.DoStartCraft(me, choice.Id, false) != null)
                    break;

                crafts++;
            }
        }

        private void BuyMaterialsFor(
            MatchSim sim,
            PlayerState p,
            Blueprint bp,
            double reserve)
        {
            if (bp == null)
                return;

            int[] required = new int[3];

            required[0] = bp.Iron;
            required[1] = bp.Powder;
            required[2] = bp.Mana;

            Mat[] materials = new Mat[3];

            materials[0] = Mat.Iron;
            materials[1] = Mat.Gunpowder;
            materials[2] = Mat.Mana;

            for (int m = 0; m < 3; m++)
            {
                int shortage = required[m] - p.Materials[m];

                if (shortage <= 0)
                    continue;

                int stock = sim.MatStock[m];

                if (stock <= 0)
                    continue;

                int amount = Math.Min(shortage, stock);

                if (amount <= 0)
                    continue;

                // 逐件估計邊際成本，避免大量採購時低估價格。
                double cost = 0.0;

                for (int i = 0; i < amount; i++)
                {
                    cost += sim.MaterialPrice(
                        materials[m],
                        Math.Max(0, stock - i));
                }

                if (p.Cash - cost < reserve)
                {
                    int affordable = 0;
                    double runningCost = 0.0;

                    for (int i = 0; i < amount; i++)
                    {
                        double next = sim.MaterialPrice(
                            materials[m],
                            Math.Max(0, stock - i));

                        if (p.Cash - runningCost - next < reserve)
                            break;

                        runningCost += next;
                        affordable++;
                    }

                    amount = affordable;
                }

                if (amount <= 0)
                    continue;

                sim.DoBuyMaterial(
                    0 + GetPlayerId(sim, p),
                    materials[m],
                    amount,
                    false);
            }
        }

        private int GetPlayerId(MatchSim sim, PlayerState p)
        {
            for (int i = 0; i < sim.Players.Count; i++)
            {
                if (sim.Players[i] == p)
                    return i;
            }

            return -1;
        }

        private void ManageBonds(MatchSim sim, PlayerState p, int me)
        {
            if (sim.T - _lastBondDecision < 5.0)
                return;

            _lastBondDecision = sim.T;

            if (sim.T > 570.0)
                return;

            int faction = _preferredFaction;

            Faction target = (Faction)faction;

            int price = sim.BondPrice(target);

            if (price <= 0)
                return;

            int cap = p.BondCap(faction);

            if (cap <= 0)
                return;

            int current = p.Bonds[faction];

            int available = cap - current;

            if (available <= 0)
                return;

            double redHp = sim.Hp[0] / Math.Max(1.0, sim.HpMax[0]);
            double blueHp = sim.Hp[1] / Math.Max(1.0, sim.HpMax[1]);

            double difference = Math.Abs(redHp - blueHp);

            double cash = p.Cash;

            double reserve = CashReserve(p);

            // 戰局尚未明朗時，不急於買債券。
            if (difference < 0.10 && sim.T < 420.0)
                return;

            // 避免把營運資金全部投入債券。
            double investmentRatio = sim.T > 480.0
                ? 0.35
                : 0.20;

            if (difference > 0.35)
                investmentRatio += 0.10;

            if (difference < 0.18)
                investmentRatio *= 0.5;

            double budget = Math.Max(
                0.0,
                cash - reserve);

            budget *= investmentRatio;

            int quantity = (int)(budget / price);

            if (quantity <= 0)
                return;

            quantity = Math.Min(quantity, available);

            if (quantity <= 0)
                return;

            double confidence = difference;

            // 越接近結算，越重視已經建立的戰局優勢。
            if (sim.T > 510.0 && confidence > 0.20)
            {
                quantity = Math.Min(
                    available,
                    Math.Max(quantity, (int)(budget * 1.3 / price)));
            }

            if (quantity * price > cash - reserve)
                return;

            sim.DoBuyBond(me, target, quantity);
        }

        private void ManageWarMarket(MatchSim sim, PlayerState p, int me)
        {
            if (sim.WarMarketLocked || sim.T >= 570.0)
                return;

            if (p.Cash < 2500)
                return;

            int faction = _preferredFaction;

            Faction target = (Faction)faction;

            if (p.IsBlacklisted(target, sim.T))
            {
                target = target == Faction.Red
                    ? Faction.Blue
                    : Faction.Red;
            }

            // 不在自己無法負擔時投入戰爭市場。
            if (p.Cash < CashReserve(p) + 1500.0)
                return;

            // 注資只選擇能直接改善勝方機會的軍餉。
            if (sim.T - _lastFund >= 20.0)
            {
                if (!sim.ExclActive(target)
                    && !sim.FundActive(target, 0))
                {
                    int cost = sim.FundCostFor(target, 0);

                    if (cost > 0
                        && cost <= p.Cash - CashReserve(p)
                        && cost <= 900)
                    {
                        if (sim.DoFundWar(me, target, 0) == null)
                            _lastFund = sim.T;
                    }
                }
            }

            // 破壞只在對手仍有明顯優勢時使用。
            if (sim.T - _lastWarSab >= 35.0)
            {
                Faction enemy = target == Faction.Red
                    ? Faction.Blue
                    : Faction.Red;

                if (!sim.ExclActive(enemy)
                    && !sim.WSabActive(enemy, 0))
                {
                    // 此項沒有公開的精確成本查詢，
                    // 因此只在現金充足時嘗試一次，並以本地冷卻避免重複。
                    if (p.Cash >= 5000)
                    {
                        if (sim.DoWarSabotage(me, 0, enemy) == null)
                            _lastWarSab = sim.T;
                    }
                }
            }

            // 包場拍賣需要知道標的及當前最高出價，
            // 公開 API 沒有提供完整競價資訊，因此不盲目消耗資金。
        }
    }
}