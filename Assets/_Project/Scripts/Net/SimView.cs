// 從伺服器權威的 MatchSim 產生「公開快照」與「私密快照」。
// 公開快照廣播給所有人；私密快照只給本人（債券、假貨、庫存都在這裡）。
using System;
using System.Collections.Generic;
using Profiteer.Sim;

namespace Profiteer.Net
{
    public static class SimView
    {
        public static SimSnapshotDto BuildPublic(MatchSim sim, List<SimEvent> events)
        {
            var d = new SimSnapshotDto();
            d.t = sim.T;
            d.phase = (int)sim.CurPhase;
            d.finished = sim.Finished;
            d.winner = sim.WinnerFaction;
            d.hpR = (float)sim.Hp[0];
            d.hpB = (float)sim.Hp[1];
            d.hpRMax = (float)sim.HpMax[0];
            d.hpBMax = (float)sim.HpMax[1];
            d.z = (float)sim.Z;
            d.op0 = sim.Outposts[0];
            d.op1 = sim.Outposts[1];
            d.op2 = sim.Outposts[2];
            d.arsenalR = sim.Arsenal[0].Count;
            d.arsenalB = sim.Arsenal[1].Count;

            d.matStock = new int[3];
            d.matMax = new int[3];
            d.matPrice = new int[3];
            for (int m = 0; m < 3; m++)
            {
                d.matStock[m] = sim.MatStock[m];
                d.matMax[m] = sim.MatMax[m];
                d.matPrice[m] = sim.MaterialPrice((Mat)m);
            }

            var orders = new List<OrderDto>();
            for (int i = 0; i < sim.Orders.Count; i++)
            {
                var o = sim.Orders[i];
                orders.Add(new OrderDto
                {
                    id = o.Id,
                    seller = o.Seller,
                    faction = (int)o.Target,
                    bp = o.BlueprintId,
                    price = o.Price,
                    age = (float)(sim.T - o.ListedAt)
                });
            }
            d.orders = orders.ToArray();

            var players = new List<PlayerPubDto>();
            for (int i = 0; i < sim.Players.Count; i++)
            {
                var p = sim.Players[i];
                var pd = new PlayerPubDto
                {
                    id = p.Id,
                    name = p.Name,
                    cash = p.Cash,
                    blR = (float)(p.BlacklistUntil[0] - sim.T),
                    blB = (float)(p.BlacklistUntil[1] - sim.T),
                    shield = (float)(p.ShieldUntil - sim.T),
                    online = p.Online,
                    surrendered = p.Surrendered,
                    bondWin = (sim.Finished && sim.WinnerFaction >= 0 && !p.Surrendered)
                        ? p.Bonds[sim.WinnerFaction] : 0
                };
                // v2.7：任務是私密資訊，對局中一律不進公開快照（和假貨旗標同一條原則）。
                // 只有結算後才一次性揭露，供結算畫面播「原來你在做這個」。
                if (sim.Finished) FillMissionReveal(sim, p, pd);
                players.Add(pd);
            }
            d.players = players.ToArray();

            d.bondR = sim.BondPrice(Faction.Red);
            d.bondB = sim.BondPrice(Faction.Blue);
            d.bondRs = sim.BondPriceShown(Faction.Red, -1);
            d.bondBs = sim.BondPriceShown(Faction.Blue, -1);
            d.buyPowR = sim.BuyPower(Faction.Red);
            d.buyPowB = sim.BuyPower(Faction.Blue);
            d.distR = (float)sim.Distress(Faction.Red);
            d.distB = (float)sim.Distress(Faction.Blue);

            d.sealedActive = sim.Bid.Active ? 1 : 0;
            d.sealedEventId = sim.Bid.EventId;
            d.sealedFaction = (int)sim.Bid.Target;
            d.sealedBp = sim.Bid.BlueprintId;
            d.sealedQty = sim.Bid.Quantity;
            d.sealedBudget = sim.Bid.MaxBudget;
            d.sealedRemain = sim.Bid.Active ? (float)(sim.Bid.EndTime - sim.T) : 0f;

            d.sprintActive = sim.T >= Balance.MatchDuration - Balance.FinalSprintWarning;
            d.ranking = sim.FinalRanking;

            // v2.4 當期急需
            d.redUrgentBp = sim.UrgentBp[0];
            d.redUrgentTag = sim.UrgentTag[0];
            d.redUrgentTimer = (float)sim.UrgentTimer[0];
            d.blueUrgentBp = sim.UrgentBp[1];
            d.blueUrgentTag = sim.UrgentTag[1];
            d.blueUrgentTimer = (float)sim.UrgentTimer[1];

            // v2.5 戰爭市場（只送「種類」與「剩餘秒數」，不送是誰做的）
            d.fundItemR = FundDisplayItem(sim, Faction.Red);
            d.fundItemB = FundDisplayItem(sim, Faction.Blue);
            d.fundLeftR = (float)Math.Max(sim.FundRemaining(Faction.Red, 0), Math.Max(sim.FundRemaining(Faction.Red, 1), sim.FundRemaining(Faction.Red, 2)));
            d.fundLeftB = (float)Math.Max(sim.FundRemaining(Faction.Blue, 0), Math.Max(sim.FundRemaining(Faction.Blue, 1), sim.FundRemaining(Faction.Blue, 2)));
            d.fundCostR = new int[3];
            d.fundCostB = new int[3];
            for (int i = 0; i < 3; i++)
            {
                d.fundCostR[i] = sim.FundCostFor(Faction.Red, i);
                d.fundCostB[i] = sim.FundCostFor(Faction.Blue, i);
            }
            d.wsabItemR = WSabDisplayItem(sim, Faction.Red);
            d.wsabItemB = WSabDisplayItem(sim, Faction.Blue);
            d.wsabLeftR = (float)Math.Max(sim.WSabRemaining(Faction.Red, 0), Math.Max(sim.WSabRemaining(Faction.Red, 1), sim.WSabRemaining(Faction.Red, 2)));
            d.wsabLeftB = (float)Math.Max(sim.WSabRemaining(Faction.Blue, 0), Math.Max(sim.WSabRemaining(Faction.Blue, 1), sim.WSabRemaining(Faction.Blue, 2)));
            d.exclOwnerR = sim.ExclOwner[0];
            d.exclOwnerB = sim.ExclOwner[1];
            d.exclLeftR = (float)sim.ExclRemaining(Faction.Red);
            d.exclLeftB = (float)sim.ExclRemaining(Faction.Blue);
            d.exclAucFaction = -1;
            d.exclAucMin = Balance.ExclBasePrice;
            d.exclAucRemain = 0f;
            d.exclAucId = 0;
            var aucR = sim.AuctionOf(Faction.Red);
            if (aucR != null) { d.exclAucFaction = 0; d.exclAucRemain = (float)Math.Max(0, aucR.EndTime - sim.T); d.exclAucId = aucR.EventId; }
            var aucB = sim.AuctionOf(Faction.Blue);
            if (aucB != null) { d.exclAucFaction = 1; d.exclAucRemain = (float)Math.Max(0, aucB.EndTime - sim.T); d.exclAucId = aucB.EventId; }

            var ev = new List<string>();
            if (events != null)
            {
                for (int i = 0; i < events.Count; i++)
                {
                    var e = events[i];
                    ev.Add(e.Kind + "|" + e.A + "|" + e.B + "|" + e.C);
                }
            }
            d.events = ev.ToArray();
            return d;
        }

        /// <summary>該國目前要顯示哪一種注資（優先序：軍餉 > 城防 > 徵兵令；-1 = 沒有）。</summary>
        private static int FundDisplayItem(MatchSim sim, Faction f)
        {
            if (sim.FundActive(f, Balance.FundItemMorale)) return Balance.FundItemMorale;
            if (sim.FundActive(f, Balance.FundItemFortify)) return Balance.FundItemFortify;
            if (sim.FundActive(f, Balance.FundItemLevy)) return Balance.FundItemLevy;
            return -1;
        }

        /// <summary>該國目前正在被哪一種破壞（-1 = 沒有）。</summary>
        private static int WSabDisplayItem(MatchSim sim, Faction f)
        {
            if (sim.WSabActive(f, Balance.WSabItemCutSupply)) return Balance.WSabItemCutSupply;
            if (sim.WSabActive(f, Balance.WSabItemBribeGuard)) return Balance.WSabItemBribeGuard;
            return -1;
        }

        /// <summary>結算後才揭露某人的三張任務卡（對局中絕不呼叫）。</summary>
        private static void FillMissionReveal(MatchSim sim, PlayerState p, PlayerPubDto pd)
        {
            var st = p.Missions;
            pd.mBonus = st.Bonus;
            pd.mDone = st.DoneCount;
            if (st.Cards == null || st.Cards.Length == 0) return;
            int n = st.Cards.Length;
            pd.mId = new int[n];
            pd.mGot = new int[n];
            pd.mTarget = new int[n];
            for (int i = 0; i < n; i++)
            {
                pd.mId[i] = st.Cards[i].Id;
                pd.mGot[i] = st.Cards[i].Done ? 1 : 0;
                pd.mTarget[i] = st.Cards[i].Target;
            }
        }

        public static PrivDto BuildPrivate(MatchSim sim, int playerId)
        {
            var p = sim.P(playerId);
            var d = new PrivDto();
            if (p == null) { d.mats = new int[3]; d.bonds = new int[2]; d.caps = new int[2]; d.vol = new int[2]; d.susp = new float[2]; d.bl = new float[2]; d.items = new ItemDto[0]; d.crafts = new CraftDto[0]; return d; }

            d.id = playerId;
            d.cash = p.Cash;
            d.mats = new int[3];
            for (int m = 0; m < 3; m++) d.mats[m] = p.Materials[m];
            d.bonds = new int[] { p.Bonds[0], p.Bonds[1] };
            d.caps = new int[] { p.BondCap(0), p.BondCap(1) };
            d.vol = new int[] { p.Volume[0], p.Volume[1] };
            d.susp = new float[] { p.Suspicion[0], p.Suspicion[1] };
            d.bl = new float[] { (float)(p.BlacklistUntil[0] - sim.T), (float)(p.BlacklistUntil[1] - sim.T) };
            d.shield = (float)System.Math.Max(0, p.ShieldUntil - sim.T);
            d.sabotageCdRemain = (float)System.Math.Max(0, p.SabotageCooldownUntil - sim.T);
            d.fundCdRemain = (float)System.Math.Max(0, p.FundCooldownUntil - sim.T);
            d.wsabCdRemain = (float)System.Math.Max(0, p.WSabCooldownUntil - sim.T);
            d.exclMyBidR = sim.MyExclBid(playerId, Faction.Red);
            d.exclMyBidB = sim.MyExclBid(playerId, Faction.Blue);

            var items = new List<ItemDto>();
            for (int i = 0; i < p.Items.Count; i++)
            {
                var it = p.Items[i];
                if (it.Owner != playerId || it.InArsenal) continue;
                int state = 0;
                if (sim.IsItemBusy(it.Id)) state = 1;
                if (sim.Bid.Active && sim.BidEntries != null)
                {
                    for (int k = 0; k < sim.BidEntries.Count; k++)
                    {
                        var e = sim.BidEntries[k];
                        for (int q = 0; q < e.ItemIds.Length; q++) if (e.ItemIds[q] == it.Id) state = 2;
                    }
                }
                items.Add(new ItemDto { id = it.Id, bp = it.BlueprintId, fake = it.Fake, state = state });
            }
            d.items = items.ToArray();

            var crafts = new List<CraftDto>();
            for (int i = 0; i < p.Crafts.Count; i++)
            {
                var c = p.Crafts[i];
                var bp = Blueprints.Get(c.BlueprintId);
                float total = bp.CraftTime * (c.Fake ? 0.6f : 1f);
                crafts.Add(new CraftDto
                {
                    bp = c.BlueprintId,
                    slot = c.Slot,
                    fake = c.Fake,
                    remain = (float)System.Math.Max(0, c.EndTime - sim.T),
                    total = total
                });
            }
            d.crafts = crafts.ToArray();
            d.slots = p.CraftSlots;

            int used = 0;
            for (int i = 0; i < sim.Orders.Count; i++) if (sim.Orders[i].Seller == playerId) used++;
            d.ordersUsed = used;

            d.spyTarget = p.SpyTarget;
            d.spyR = p.SpyBonds[0];
            d.spyB = p.SpyBonds[1];
            d.spyRemain = (float)System.Math.Max(0, p.SpyUntil - sim.T);
            d.reliefIn = (float)System.Math.Max(0, Balance.ReliefInterval - (sim.T - p.LastReliefAt));

            // v2.7 隱藏個人任務（只給本人；不進公開快照）
            var mst = p.Missions;
            d.mBonus = mst.Bonus;
            d.mDone = mst.DoneCount;
            if (mst.Cards != null && mst.Cards.Length > 0)
            {
                var ms = new MissionDto[mst.Cards.Length];
                for (int i = 0; i < mst.Cards.Length; i++)
                {
                    var c = mst.Cards[i];
                    ms[i] = new MissionDto
                    {
                        id = c.Id,
                        tier = c.Tier,
                        target = c.Target,
                        need = c.Need,
                        need2 = c.Need2,
                        cur = MissionBook.Progress(sim, p, c, null, sim.Finished),
                        done = c.Done,
                        locked = c.Locked
                    };
                }
                d.missions = ms;
            }
            else d.missions = new MissionDto[0];
            return d;
        }
    }
}
