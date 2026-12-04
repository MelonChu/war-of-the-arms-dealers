// ============================================================================
//  ProbeAi.cs — 簽名煙霧測試（不是真的 AI，不參賽、不計分）
//
//  目的：把 prompt_v1.md 的 API 表裡「每一個成員」都呼叫一次，確認簽名真的存在。
//        如果這份編不過，代表題目寫錯了 —— 那就不能讓八家去貼，否則八份都會
//        卡在我的錯字上，實驗直接作廢。
//
//  驗法：dotnet build _experiments\build\_probe\Probe.csproj  →  0 error
// ============================================================================
using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Experiment
{
    public sealed class ProbeAi : IAiDealer
    {
        private double _nextThink = 0;

        public void Tick(MatchSim sim, int me)
        {
            if (sim.T < _nextThink) return;
            _nextThink = sim.T + 1.0;
            if (!sim.Running) return;

            // ---- 玩家與局面（唯讀）----
            PlayerState p = sim.P(me);
            if (p == null) return;
            List<PlayerState> all = sim.Players;
            if (all.Count < 2) return;
            int cash = p.Cash;
            int iron = p.Materials[0];
            int gunpowder = p.Materials[1];
            int mana = p.Materials[2];
            List<Item> items = p.Items;
            List<CraftJob> crafts = p.Crafts;
            int bondR = p.Bonds[0], bondB = p.Bonds[1];
            int volR = p.Volume[0], volB = p.Volume[1];
            int slots = p.CraftSlots;
            int warehouseSword = p.WarehouseCount(0);
            int capR = p.BondCap(0);
            bool blacklistedR = p.IsBlacklisted(Faction.Red, sim.T);

            double t = sim.T;
            Phase phase = sim.CurPhase;
            double hpR = sim.Hp[0], hpMaxR = sim.HpMax[0];
            double z = sim.Z;
            List<Order> orders = sim.Orders;
            int urgentR = sim.UrgentBp[0], urgentB = sim.UrgentBp[1];
            double urgentTimerR = sim.UrgentTimer[0];
            int matStockIron = sim.MatStock[0];
            int matMaxIron = sim.MatMax[0];

            int priceNow = sim.MaterialPrice(Mat.Iron);
            int priceIf0 = sim.MaterialPrice(Mat.Iron, 0);

            bool busy = false;
            if (items.Count > 0) busy = sim.IsItemBusy(items[0].Id);
            Item found = null;
            if (items.Count > 0) found = sim.FindItem(me, items[0].Id);

            double distressR = sim.Distress(Faction.Red);
            int bondPriceR = sim.BondPrice(Faction.Red);
            int bondShownR = sim.BondPriceShown(Faction.Red, me);
            int bondSellR = sim.BondSellPrice(Faction.Red);

            // ---- 戰爭市場 ----
            bool locked = sim.WarMarketLocked;
            bool fundOn = sim.FundActive(Faction.Red, Balance.FundItemMorale);
            double fundLeft = sim.FundRemaining(Faction.Red, Balance.FundItemMorale);
            int fundCost = sim.FundCostFor(Faction.Red, Balance.FundItemMorale);
            bool wsabOn = sim.WSabActive(Faction.Red, Balance.WSabItemCutSupply);
            double wsabLeft = sim.WSabRemaining(Faction.Red, Balance.WSabItemCutSupply);
            bool exclOn = sim.ExclActive(Faction.Red);
            double exclLeft = sim.ExclRemaining(Faction.Red);
            ExclAuction auc = sim.AuctionOf(Faction.Red);
            int myBid = sim.MyExclBid(me, Faction.Red);

            // ---- 靜態資料與公式 ----
            Blueprint[] all_bp = Blueprints.All;
            Blueprint bp0 = Blueprints.Get(0);
            int phaseIndex = Balance.PhaseIndex(sim.CurPhase);
            bool unlocked = Blueprints.Unlocked(0, phaseIndex);
            int ceiling = Balance.CeilingPrice(bp0, distressR);
            int urgentCeiling = Balance.UrgentCeilingPrice(bp0, distressR);
            Phase phaseAt = Balance.PhaseAt(t);

            // ---- 指令（全部呼叫一次，確認簽名；只是煙霧測試，不看結果）----
            string e1 = sim.DoBuyMaterial(me, Mat.Iron, 1, false);
            string e2 = sim.DoStartCraft(me, 0, false);
            if (items.Count > 0) { string e3 = sim.DoListOrder(me, items[0].Id, Faction.Red, ceiling); }
            if (orders.Count > 0) { string e4 = sim.DoCancelOrder(me, orders[0].Id); }
            string e5 = sim.DoBuyBond(me, Faction.Red, 1);
            string e6 = sim.DoSellBond(me, Faction.Red, 1);
            string e7 = sim.DoSabotage(me, 2, me, Faction.Red);
            string e8 = sim.DoFundWar(me, Faction.Red, Balance.FundItemMorale);
            string e9 = sim.DoWarSabotage(me, Balance.WSabItemCutSupply, Faction.Blue);
            string e10 = sim.DoBidExclusive(me, Faction.Red, Balance.ExclBasePrice);
            SealedBid bid = sim.Bid;
            if (bid.Active && items.Count >= bid.Quantity)
            {
                int[] pick = new int[bid.Quantity];
                for (int i = 0; i < bid.Quantity; i++) pick[i] = items[i].Id;
                string e11 = sim.DoSubmitSealedBid(me, bid.EventId, pick, bid.MaxBudget);
            }

            // 讓編譯器不要抱怨未使用的區域變數（這一行沒有任何遊戲意義）
            int sink = cash + iron + gunpowder + mana + bondR + bondB + volR + volB + slots
                       + warehouseSword + capR + matStockIron + matMaxIron + priceNow + priceIf0
                       + bondPriceR + bondShownR + bondSellR + fundCost + myBid + urgentR + urgentB
                       + (int)urgentTimerR + (int)hpR + (int)hpMaxR + (int)z + phaseIndex
                       + (int)distressR + (int)fundLeft + (int)wsabLeft + (int)exclLeft
                       + (int)t + (int)phaseAt + all_bp.Length + all.Count + (int)exclLeft;
            if (sink == int.MinValue) { }
            if (busy) { } if (found != null) { } if (blacklistedR) { } if (locked) { }
            if (fundOn) { } if (wsabOn) { } if (exclOn) { } if (unlocked) { } if (auc != null) { }
            if (crafts != null) { }
            if (urgentCeiling == int.MinValue) { }
            if (e1 != null) { } if (e2 != null) { } if (e5 != null) { } if (e6 != null) { }
            if (e7 != null) { } if (e8 != null) { } if (e9 != null) { } if (e10 != null) { }
        }
    }
}
